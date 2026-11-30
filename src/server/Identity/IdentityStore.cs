using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Identity;

internal sealed class IdentityStore(
    IdentityDbContext db, IPasswordHasher<Account> hasher, IdentityPasswordFallback fallback, TimeProvider clock)
{
    public DateTimeOffset Now
    {
        get
        {
            var now = clock.GetUtcNow();
            return new DateTimeOffset(now.Ticks - now.Ticks % 10, TimeSpan.Zero);
        }
    }

    // Serialize mutations of this small directory, including bootstrap and the last-admin invariant.
    public async Task<T> WriteAsync<T>(Func<Task<T>> operation, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(193635, 2)", cancellation);
        var result = await operation();
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return result;
    }

    public Task<CurrentIdentity?> CurrentAsync(string token, CancellationToken cancellation)
    {
        var hash = HashToken(token);
        return CurrentIdentities(db.Sessions.AsNoTracking().Where(session => session.TokenHash == hash))
            .SingleOrDefaultAsync(cancellation);
    }

    public Task<CurrentIdentity?> CurrentAsync(Guid sessionId, CancellationToken cancellation) =>
        CurrentIdentities(db.Sessions.Where(session => session.Id == sessionId))
            .SingleOrDefaultAsync(cancellation);

    private IQueryable<CurrentIdentity> CurrentIdentities(IQueryable<IdentitySession> sessions)
    {
        var now = Now;
        return from session in sessions
               join account in db.Accounts on session.AccountId equals account.Id
               where session.RevokedAt == null && session.ExpiresAt > now && account.Active
               select new CurrentIdentity(account, session);
    }

    public Task<Account?> ByLoginAsync(string login, CancellationToken cancellation)
    {
        var normalized = Normalize(login);
        return db.Accounts.SingleOrDefaultAsync(account => account.NormalizedLogin == normalized, cancellation);
    }

    public bool VerifyPassword(Account? account, string password)
    {
        var candidate = account is { Active: true } ? account : fallback.Account;
        var result = hasher.VerifyHashedPassword(candidate, candidate.PasswordHash, password);
        return candidate == account && result != PasswordVerificationResult.Failed;
    }

    public Account AddAccount(string login, string name, string email, string role, string password, bool temporary)
    {
        var now = Now;
        var account = new Account
        {
            Id = Guid.CreateVersion7(), Login = login, NormalizedLogin = Normalize(login), Name = name.Trim(),
            Email = email.Trim(), NormalizedEmail = Normalize(email), Role = role, PasswordHash = "",
            CreatedAt = now, UpdatedAt = now, Active = true, MustChangePassword = temporary
        };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.Add(account);
        return account;
    }

    public (string Token, DateTimeOffset ExpiresAt) AddSession(Account account)
    {
        var token = NewToken();
        var now = Now;
        var expires = now.AddHours(8);
        db.Sessions.Add(new IdentitySession
        {
            Id = Guid.CreateVersion7(), AccountId = account.Id, TokenHash = HashToken(token),
            CreatedAt = now, ExpiresAt = expires
        });
        account.LastSignedInAt = now;
        return (token, expires);
    }

    public async Task ChangePasswordAsync(Account account, string newPassword, CancellationToken cancellation)
    {
        account.PasswordHash = hasher.HashPassword(account, newPassword);
        account.MustChangePassword = false;
        account.UpdatedAt = Now;
        await RevokeSessionsAsync(account.Id, cancellation);
        await InvalidateChallengesAsync(account.Id, null, cancellation);
    }

    public Task<int> RevokeSessionsAsync(Guid accountId, CancellationToken cancellation)
    {
        var now = Now;
        return db.Sessions.Where(session => session.AccountId == accountId && session.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(session => session.RevokedAt, now), cancellation);
    }

    public async Task<Delivery> NewChallengeAsync(Guid accountId, string kind, string destination, CancellationToken cancellation)
    {
        await InvalidateChallengesAsync(accountId, kind, cancellation);
        var token = NewToken();
        db.Challenges.Add(new IdentityChallenge
        {
            Id = Guid.CreateVersion7(), AccountId = accountId, Kind = kind, Destination = destination,
            TokenHash = HashToken(token), ExpiresAt = Now.AddMinutes(20)
        });
        return new Delivery(kind, destination, token);
    }

    public Task<int> InvalidateChallengesAsync(Guid accountId, string? kind, CancellationToken cancellation)
    {
        var now = Now;
        return db.Challenges.Where(challenge => challenge.AccountId == accountId && challenge.ConsumedAt == null
                                              && (kind == null || challenge.Kind == kind))
            .ExecuteUpdateAsync(set => set.SetProperty(challenge => challenge.ConsumedAt, now), cancellation);
    }

    public Task<IdentityChallenge?> ReadChallengeAsync(string kind, string token, CancellationToken cancellation)
    {
        var now = Now;
        var hash = HashToken(token);
        return db.Challenges.SingleOrDefaultAsync(challenge =>
            challenge.Kind == kind && challenge.TokenHash == hash && challenge.ConsumedAt == null
            && challenge.ExpiresAt > now, cancellation);
    }

    public Task<bool> HasPendingRecoveryAsync(Guid accountId, CancellationToken cancellation)
    {
        var now = Now;
        return db.Challenges.AnyAsync(challenge => challenge.AccountId == accountId &&
            challenge.Kind == Recovery && challenge.ExpiresAt > now, cancellation);
    }

    public void Audit(string action, string correlationId, Guid? actor = null, Guid? subject = null,
        bool succeeded = true, string? previousRole = null, string? newRole = null,
        bool? previousActive = null, bool? newActive = null) =>
        db.Audit.Add(new IdentityAudit
        {
            Id = Guid.CreateVersion7(), ActorId = actor, SubjectId = subject, Action = action,
            CorrelationId = correlationId, Succeeded = succeeded, OccurredAt = Now,
            PreviousRole = previousRole, NewRole = newRole, PreviousActive = previousActive, NewActive = newActive
        });
}

internal sealed class IdentityPasswordFallback(IPasswordHasher<Account> hasher)
{
    public Account Account { get; } = Create(hasher);

    private static Account Create(IPasswordHasher<Account> hasher)
    {
        var account = new Account
        {
            Login = "", NormalizedLogin = "", Email = "", NormalizedEmail = "", Name = "",
            Role = Member, PasswordHash = ""
        };
        account.PasswordHash = hasher.HashPassword(account, NewToken());
        return account;
    }
}
