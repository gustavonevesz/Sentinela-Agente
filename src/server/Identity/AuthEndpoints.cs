using Microsoft.EntityFrameworkCore;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Identity;

internal static class AuthEndpoints
{
    public static void Map(RouteGroupBuilder routes)
    {
        routes.MapPost("/sign-in", SignInAsync).RequireRateLimiting("identity-sign-in");
        routes.MapPost("/sign-out", SignOutAsync).RequireAuthorization();
        routes.MapPost("/recovery-requests", RequestRecovery).RequireRateLimiting("identity-recovery");
        routes.MapPost("/recovery-completions", CompleteRecoveryAsync).RequireRateLimiting("identity-recovery");
    }

    private static async Task<IResult> SignInAsync(SignInInput input, HttpContext context, IdentityStore store)
    {
        if (!ValidLogin(input.Login) || !PasswordInput(input.Password))
        {
            return Results.Unauthorized();
        }
        var cancellation = context.RequestAborted;
        return await store.WriteAsync<IResult>(async () =>
        {
            var account = await store.ByLoginAsync(input.Login!, cancellation);
            var success = store.VerifyPassword(account, input.Password!);
            store.Audit("sign-in", context.TraceIdentifier, subject: account?.Id, succeeded: success);
            if (!success)
            {
                return Results.Unauthorized();
            }
            var session = store.AddSession(account!);
            return new SessionResult(session.Token, session.ExpiresAt, AccountView.From(account!));
        }, cancellation);
    }

    private static async Task<IResult> SignOutAsync(HttpContext context, IdentityStore store)
    {
        var cancellation = context.RequestAborted;
        await store.WriteAsync(async () =>
        {
            var identity = await store.CurrentAsync(IdentityAuthentication.SessionId(context), cancellation);
            if (identity is not null)
            {
                identity.Session.RevokedAt = store.Now;
                store.Audit("sign-out", context.TraceIdentifier, identity.Account.Id, identity.Account.Id);
            }
            return true;
        }, cancellation);
        IdentityAuthentication.ClearCookie(context);
        return Results.NoContent();
    }

    private static IResult RequestRecovery(RecoveryRequest input, HttpContext context, IdentityRecoveryQueue queue)
    {
        if (ValidLogin(input.Login) && !queue.TryEnqueue(new QueuedRecovery(input.Login!, context.TraceIdentifier)))
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
        return Results.Accepted(value: new { message = "Se a conta estiver apta, um código será enviado ao e-mail verificado." });
    }

    private static async Task<IResult> CompleteRecoveryAsync(RecoveryCompletion input, HttpContext context,
        IdentityDbContext db, IdentityStore store, IdentityDelivery delivery, IHostApplicationLifetime host)
    {
        if (!ValidToken(input.Token) || !ValidPassword(input.NewPassword))
        {
            return IdentityModule.Invalid("Informe um código válido e uma senha de 14 a 128 caracteres.");
        }
        var cancellation = context.RequestAborted;
        var email = await store.WriteAsync<string?>(async () =>
        {
            var challenge = await store.ReadChallengeAsync(Recovery, input.Token!, cancellation);
            var account = challenge is null ? null
                : await db.Accounts.SingleOrDefaultAsync(account => account.Id == challenge.AccountId, cancellation);
            var success = account is { Active: true, EmailVerifiedAt: not null } && account.Email == challenge?.Destination;
            store.Audit("recovery.completed", context.TraceIdentifier, subject: account?.Id, succeeded: success);
            if (!success)
            {
                return null;
            }
            await store.ChangePasswordAsync(account!, input.NewPassword!, cancellation);
            return account!.Email;
        }, cancellation);

        if (email is null)
        {
            return IdentityModule.Invalid("Código inválido, utilizado ou expirado.");
        }
        IdentityAuthentication.ClearCookie(context);
        await delivery.SendAsync(new Delivery("security-notice", email, ""), host.ApplicationStopping);
        return Results.NoContent();
    }

    private sealed class SessionResult(string token, DateTimeOffset expiresAt, AccountView account) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            IdentityAuthentication.SetCookie(context, token, expiresAt);
            return Results.Ok(account).ExecuteAsync(context);
        }
    }
}
