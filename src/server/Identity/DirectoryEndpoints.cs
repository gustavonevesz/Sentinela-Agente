using Microsoft.EntityFrameworkCore;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Identity;

internal static class DirectoryEndpoints
{
    public static void Map(RouteGroupBuilder routes)
    {
        routes.MapGet("", ListAsync);
        routes.MapPost("", CreateAsync).RequireRateLimiting("identity-directory");
        routes.MapPatch("/{id:guid}", UpdateAsync).RequireRateLimiting("identity-directory");
        routes.MapPost("/{id:guid}/session-revocations", RevokeAsync).RequireRateLimiting("identity-directory");
    }

    private static async Task<IResult> ListAsync(int? page, HttpContext context, IdentityDbContext db)
    {
        const int pageSize = 50;
        var currentPage = page ?? 1;
        if (currentPage is < 1 or > 10_000)
        {
            return Invalid("Página inválida.");
        }
        var accounts = await db.Accounts.AsNoTracking().OrderBy(account => account.NormalizedLogin)
            .Skip((currentPage - 1) * pageSize).Take(pageSize + 1).ToListAsync(context.RequestAborted);
        return Results.Ok(new
        {
            accounts = accounts.Take(pageSize).Select(AccountView.From),
            hasNext = accounts.Count > pageSize
        });
    }

    private static Task<IResult> CreateAsync(CreateAccount input, HttpContext context,
        IdentityDbContext db, IdentityStore store)
    {
        if (!ValidLogin(input.Login) || !ValidName(input.Name) || !ValidEmail(input.Email)
            || !ValidRole(input.Role) || !ValidPassword(input.TemporaryPassword))
        {
            return Task.FromResult(Invalid("Confira login, nome, e-mail, papel e senha temporária (14 a 128 caracteres)."));
        }
        var cancellation = context.RequestAborted;
        return store.WriteAsync<IResult>(async () =>
        {
            var current = await AdministratorAsync(context, store);
            if (current is null)
            {
                return Results.StatusCode(403);
            }
            var login = Normalize(input.Login!);
            var email = Normalize(input.Email!);
            if (await db.Accounts.AnyAsync(account => account.NormalizedLogin == login || account.NormalizedEmail == email, cancellation))
            {
                return Conflict("Login ou e-mail já cadastrado.");
            }
            var account = store.AddAccount(input.Login!, input.Name!, input.Email!, input.Role!, input.TemporaryPassword!, temporary: true);
            store.Audit("account.created", context.TraceIdentifier, current.Account.Id, account.Id,
                newRole: account.Role, newActive: account.Active);
            return Results.Json(AccountView.From(account), statusCode: 201);
        }, cancellation);
    }

    private static Task<IResult> UpdateAsync(Guid id, UpdateAccount input, HttpContext context,
        IdentityDbContext db, IdentityStore store)
    {
        if (!ValidName(input.Name) || !ValidRole(input.Role) || input.Active is null || input.ExpectedUpdatedAt is null)
        {
            return Task.FromResult(Invalid("Informe nome, papel, estado e versão da conta."));
        }
        var cancellation = context.RequestAborted;
        return store.WriteAsync<IResult>(async () =>
        {
            var current = await AdministratorAsync(context, store);
            if (current is null)
            {
                return Results.StatusCode(403);
            }
            var account = await db.Accounts.SingleOrDefaultAsync(account => account.Id == id, cancellation);
            if (account is null)
            {
                return Results.NotFound();
            }
            if (account.UpdatedAt != input.ExpectedUpdatedAt)
            {
                return Conflict("A conta mudou. Recarregue o cadastro antes de salvar.");
            }
            var roleChanged = account.Role != input.Role;
            var stateChanged = account.Active != input.Active;
            if (account.Id == current.Account.Id && (roleChanged || stateChanged))
            {
                return Conflict("Solicite a outro administrador a alteração do seu próprio acesso.");
            }
            var oldRole = account.Role;
            var oldActive = account.Active;
            account.Name = input.Name!.Trim();
            account.Role = input.Role!;
            account.Active = input.Active.Value;
            account.UpdatedAt = store.Now;
            if (roleChanged || stateChanged)
            {
                await store.RevokeSessionsAsync(account.Id, cancellation);
                await store.InvalidateChallengesAsync(account.Id, null, cancellation);
            }
            store.Audit("account.updated", context.TraceIdentifier, current.Account.Id, account.Id,
                previousRole: oldRole, newRole: account.Role, previousActive: oldActive, newActive: account.Active);
            return Results.Ok(AccountView.From(account));
        }, cancellation);
    }

    private static Task<IResult> RevokeAsync(Guid id, HttpContext context, IdentityDbContext db, IdentityStore store)
    {
        var cancellation = context.RequestAborted;
        return store.WriteAsync<IResult>(async () =>
        {
            var current = await AdministratorAsync(context, store);
            if (current is null)
            {
                return Results.StatusCode(403);
            }
            if (!await db.Accounts.AnyAsync(account => account.Id == id, cancellation))
            {
                return Results.NotFound();
            }
            await store.RevokeSessionsAsync(id, cancellation);
            store.Audit("account.sessions-revoked", context.TraceIdentifier, current.Account.Id, id);
            return Results.NoContent();
        }, cancellation);
    }

    private static async Task<CurrentIdentity?> AdministratorAsync(HttpContext context, IdentityStore store)
    {
        var current = await store.CurrentAsync(IdentityAuthentication.SessionId(context), context.RequestAborted);
        return current is { Account.Role: Administrator, Account.MustChangePassword: false } ? current : null;
    }
}
