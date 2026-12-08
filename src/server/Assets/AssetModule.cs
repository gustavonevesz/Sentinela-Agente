using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Server.Identity;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Assets;

internal static class AssetModule
{
    public static void AddAssetModule(this WebApplicationBuilder builder, string? connectionString)
    {
        builder.Services.AddDbContext<AssetData>(options =>
            options.UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(17, 0)
                .MigrationsHistoryTable("__AssetMigrationsHistory")));
        builder.Services.AddScoped<AssetWriter>();
        builder.Services.AddRateLimiter(options =>
            options.AddPolicy("asset-write", context => IdentityModule.PerClient(context, 60)));
        builder.Services.AddAuthorization(options =>
        {
            AddPolicy(options, AssetRead);
            AddPolicy(options, AssetManage);
        });
    }

    private static void AddPolicy(AuthorizationOptions options, string permission) =>
        options.AddPolicy(permission, policy => policy.AddAuthenticationSchemes(IdentityAuthentication.SchemeName)
            .RequireClaim(IdentityAuthentication.PermissionClaim, permission));

    public static void MapAssetModule(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").RequireAuthorization(AssetRead).AddEndpointFilter<IdentityRequestFilter>();
        AssetQueries.Map(api);
        var writes = api.MapGroup("").RequireAuthorization(AssetManage).RequireRateLimiting("asset-write");
        writes.MapPost("/sectors", AssetCommands.CreateSectorAsync);
        writes.MapPatch("/sectors/{id:guid}", AssetCommands.UpdateSectorAsync);
        writes.MapDelete("/sectors/{id:guid}", AssetCommands.DeleteSectorAsync);
        writes.MapPost("/assets", AssetCommands.CreateAssetAsync);
        writes.MapPost("/assets/{id:guid}/transfers", AssetCommands.TransferAsync);
        writes.MapPost("/assets/{id:guid}/state", AssetCommands.ChangeStateAsync);
        writes.MapPost("/assets/{id:guid}/observations", AssetCommands.ObserveAsync);
    }
}

internal sealed class AssetReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.Assets.AnyAsync(cancellationToken);
        await db.Observations.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}

internal sealed class AssetWriter(AssetData db, IdentityStore identity)
{
    public async Task<IResult> RunAsync(HttpContext context, Func<Guid, DateTimeOffset, Task<IResult>> operation)
    {
        var cancellation = context.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        // Coordinate with Identity before checking the author's current permissions.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock_shared(193635, 2)", cancellation);
        await AcquireAssetLockAsync(db, cancellation);
        var current = await identity.CurrentAsync(IdentityAuthentication.SessionId(context), cancellation);
        if (current is null || !Permissions(current.Account).Contains(AssetManage))
        {
            return Results.StatusCode(403);
        }

        var result = await operation(current.Account.Id, identity.Now);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return result;
    }

    public static Task<int> AcquireAssetLockAsync(AssetData database, CancellationToken cancellation) =>
        database.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(193635, 3)", cancellation);

    public void Record(HttpContext context, Guid subject, Guid actor, DateTimeOffset now,
        string action, string? before, string after, bool asset = true)
    {
        db.Audit.Add(new AssetAudit
        {
            Id = Guid.CreateVersion7(), SubjectId = subject, ActorId = actor, Action = action,
            Before = before, After = after, OccurredAt = now, CorrelationId = context.TraceIdentifier
        });
        if (asset)
        {
            db.History.Add(new AssetEvent
            {
                Id = Guid.CreateVersion7(), AssetId = subject, ActorId = actor, Action = action,
                Before = before, After = after, OccurredAt = now
            });
        }
    }
}
