using Microsoft.EntityFrameworkCore;
using static Sentinela.Server.Identity.IdentityAuthentication;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Identity;

internal static class ProfileEndpoints
{
    public static void Map(RouteGroupBuilder routes)
    {
        routes.MapGet("", GetAsync);
        routes.MapPatch("", RenameAsync);
        routes.MapGet("/sessions", SessionsAsync);
        routes.MapDelete("/sessions/{id:guid}", RevokeAsync);
        routes.MapPost("/password", ChangePasswordAsync).RequireRateLimiting("identity-sensitive");
        routes.MapPost("/contacts/{kind}/requests", RequestContactAsync).RequireRateLimiting("identity-sensitive");
        routes.MapPost("/contacts/{kind}/confirmations", ConfirmContactAsync).RequireRateLimiting("identity-sensitive");
    }

    private static async Task<IResult> GetAsync(HttpContext context, IdentityStore store,
        IdentityDelivery delivery)
    {
        var current = await store.CurrentAsync(SessionId(context), context.RequestAborted);
        if (current is null)
        {
            return Results.Unauthorized();
        }
        return Results.Ok(new
        {
            account = AccountView.From(current.Account),
            emailDeliveryAvailable = delivery.Available(Email),
            phoneDeliveryAvailable = delivery.Available(Phone)
        });
    }

    private static Task<IResult> RenameAsync(NameChange input, HttpContext context, IdentityStore store) =>
        !ValidName(input.Name) ? Task.FromResult(Invalid("Informe um nome de até 150 caracteres."))
        : store.WriteAsync<IResult>(async () =>
        {
            var current = await store.CurrentAsync(SessionId(context), context.RequestAborted);
            if (current is null)
            {
                return Results.Unauthorized();
            }
            if (current.Account.MustChangePassword)
            {
                return Results.StatusCode(403);
            }
            current.Account.Name = input.Name!.Trim();
            current.Account.UpdatedAt = store.Now;
            store.Audit("profile.renamed", context.TraceIdentifier, current.Account.Id, current.Account.Id);
            return Results.NoContent();
        }, context.RequestAborted);

    private static async Task<IResult> SessionsAsync(HttpContext context, IdentityDbContext db, IdentityStore store)
    {
        var id = SessionId(context);
        var cancellation = context.RequestAborted;
        var current = await store.CurrentAsync(id, cancellation);
        if (current is null)
        {
            return Results.Unauthorized();
        }
        var now = store.Now;
        var sessions = await db.Sessions.Where(session => session.AccountId == current.Account.Id &&
                session.RevokedAt == null && session.ExpiresAt > now)
            .OrderByDescending(session => session.CreatedAt).ThenBy(session => session.Id)
            .Select(session => new SessionView(session.Id, session.CreatedAt, session.ExpiresAt, session.Id == id))
            .ToListAsync(cancellation);
        return Results.Ok(sessions);
    }

    private static async Task<IResult> RevokeAsync(Guid id, HttpContext context, IdentityStore store, IdentityDbContext db)
    {
        var currentId = SessionId(context);
        var cancellation = context.RequestAborted;
        var result = await store.WriteAsync<IResult>(async () =>
        {
            var current = await store.CurrentAsync(currentId, cancellation);
            if (current is null)
            {
                return Results.Unauthorized();
            }
            var session = await db.Sessions.SingleOrDefaultAsync(
                session => session.Id == id && session.AccountId == current.Account.Id, cancellation);
            if (session is null)
            {
                return Results.NotFound();
            }
            if (session.RevokedAt is null)
            {
                session.RevokedAt = store.Now;
                store.Audit("session.revoked", context.TraceIdentifier, current.Account.Id, current.Account.Id);
            }
            return Results.NoContent();
        }, cancellation);
        if (id == currentId)
        {
            ClearCookie(context);
        }
        return result;
    }

    private static async Task<IResult> ChangePasswordAsync(PasswordChange input, HttpContext context,
        IdentityStore store, IdentityDelivery delivery, IHostApplicationLifetime host)
    {
        if (!PasswordInput(input.CurrentPassword) || !ValidPassword(input.NewPassword)
            || input.CurrentPassword == input.NewPassword)
        {
            return Invalid("Informe a senha atual e uma nova senha diferente, de 14 a 128 caracteres.");
        }
        var cancellation = context.RequestAborted;
        var (result, notice) = await store.WriteAsync<(IResult, Delivery?)>(async () =>
        {
            var current = await store.CurrentAsync(SessionId(context), cancellation);
            if (current is null)
            {
                return (Results.Unauthorized(), null);
            }
            var account = current.Account;
            var verified = store.VerifyPassword(account, input.CurrentPassword!);
            store.Audit("password.changed", context.TraceIdentifier, account.Id, account.Id, succeeded: verified);
            if (!verified)
            {
                return (Invalid("Senha atual incorreta."), null);
            }
            await store.ChangePasswordAsync(account, input.NewPassword!, cancellation);
            return (Results.NoContent(), SecurityNotice(account));
        }, cancellation);

        if (result is Microsoft.AspNetCore.Http.HttpResults.NoContent)
        {
            ClearCookie(context);
        }
        if (notice is not null)
        {
            await delivery.SendAsync(notice, host.ApplicationStopping);
        }
        return result;
    }

    private static async Task<IResult> RequestContactAsync(string kind, ContactRequest input, HttpContext context,
        IdentityStore store, IdentityDelivery delivery, IHostApplicationLifetime host)
    {
        if (kind is not (Email or Phone))
        {
            return Results.NotFound();
        }
        if (!(kind == Email ? ValidEmail(input.Value) : ValidPhone(input.Value)) || !PasswordInput(input.CurrentPassword))
        {
            return Invalid("Informe um contato válido e a senha atual.");
        }
        if (!delivery.Available(kind))
        {
            return Results.Json(new { message = "Canal de validação indisponível." }, statusCode: 503);
        }
        var cancellation = context.RequestAborted;
        var (result, message) = await store.WriteAsync<(IResult, Delivery?)>(async () =>
        {
            var current = await store.CurrentAsync(SessionId(context), cancellation);
            if (current is null)
            {
                return (Results.Unauthorized(), null);
            }
            var account = current.Account;
            if (account.MustChangePassword)
            {
                return (Results.StatusCode(403), null);
            }
            var verified = store.VerifyPassword(account, input.CurrentPassword!);
            store.Audit($"contact.{kind}.requested", context.TraceIdentifier, account.Id, account.Id, succeeded: verified);
            if (!verified)
            {
                return (Invalid("Senha atual incorreta."), null);
            }
            var challengeDelivery = await store.NewChallengeAsync(account.Id, kind, input.Value!.Trim(), cancellation);
            return (Results.Accepted(), challengeDelivery);
        }, cancellation);

        if (message is not null)
        {
            await delivery.SendAsync(message, host.ApplicationStopping);
        }
        return result;
    }

    private static async Task<IResult> ConfirmContactAsync(string kind, ContactConfirmation input, HttpContext context,
        IdentityStore store, IdentityDbContext db, IdentityDelivery delivery, IHostApplicationLifetime host)
    {
        if (kind is not (Email or Phone))
        {
            return Results.NotFound();
        }
        if (!ValidToken(input.Token) || !PasswordInput(input.CurrentPassword))
        {
            return Invalid("Informe o código e a senha atual.");
        }
        var cancellation = context.RequestAborted;
        var (result, notice) = await store.WriteAsync<(IResult, Delivery?)>(async () =>
        {
            var current = await store.CurrentAsync(SessionId(context), cancellation);
            if (current is null)
            {
                return (Results.Unauthorized(), null);
            }
            var account = current.Account;
            if (account.MustChangePassword)
            {
                return (Results.StatusCode(403), null);
            }
            var verified = store.VerifyPassword(account, input.CurrentPassword!);
            var challenge = verified ? await store.ReadChallengeAsync(kind, input.Token!, cancellation) : null;
            var success = challenge is not null && challenge.AccountId == account.Id;
            if (!success)
            {
                store.Audit($"contact.{kind}.confirmed", context.TraceIdentifier, account.Id, account.Id, succeeded: false);
                return (Invalid("Senha ou código inválido, utilizado ou expirado."), null);
            }
            var previousContactNotice = SecurityNotice(account);
            if (kind == Email)
            {
                var normalized = Normalize(challenge!.Destination);
                if (await db.Accounts.AnyAsync(other => other.Id != account.Id && other.NormalizedEmail == normalized, cancellation))
                {
                    store.Audit("contact.email.confirmed", context.TraceIdentifier, account.Id, account.Id, succeeded: false);
                    return (Conflict("O contato não está disponível."), null);
                }
                account.Email = challenge.Destination;
                account.NormalizedEmail = normalized;
                account.EmailVerifiedAt = store.Now;
                await store.InvalidateChallengesAsync(account.Id, Recovery, cancellation);
            }
            else
            {
                account.Phone = challenge!.Destination;
            }
            account.UpdatedAt = store.Now;
            challenge.ConsumedAt = store.Now;
            store.Audit($"contact.{kind}.confirmed", context.TraceIdentifier, account.Id, account.Id);
            return (Results.NoContent(), previousContactNotice);
        }, cancellation);

        if (notice is not null)
        {
            await delivery.SendAsync(notice, host.ApplicationStopping);
        }
        return result;
    }

    private static Delivery? SecurityNotice(Account account) =>
        account.EmailVerifiedAt is null ? null : new Delivery("security-notice", account.Email, "");
}
