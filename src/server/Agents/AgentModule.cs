using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Contracts;
using Sentinela.Server.Assets;
using Sentinela.Server.Identity;
using Sentinela.Server.Operations;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Agents;

internal sealed record IssueEnrollment(string? ConfirmCode, bool ReplaceExisting, bool AllowHardwareMismatch);
internal sealed record AgentCredential(Guid InstallationId, string Secret);

internal static class AgentModule
{
    public static void MapAgentModule(this WebApplication app)
    {
        var admin = app.MapGroup("/api/v1/assets/{id:guid}/agent").RequireAuthorization(AssetManage)
            .AddEndpointFilter<IdentityRequestFilter>().RequireRateLimiting("asset-write");
        admin.MapPost("/enrollments", IssueAsync);
        admin.MapPost("/revocation", RevokeAsync);

        app.MapGet("/api/v1/agent/download/windows-x64", DownloadWindowsAgent)
            .RequireAuthorization(AssetManage).AddEndpointFilter<IdentityRequestFilter>();

        var agent = app.MapGroup("/agent/v1").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(256 * 1024));
        agent.MapPost("/enrollments", EnrollAsync).RequireRateLimiting("agent-enrollment");
        agent.MapPost("/pulse", ReceivePulseAsync);
        agent.MapPost("/inventory-observations", ReceiveInventoryAsync);
    }

    private static IResult DownloadWindowsAgent(IConfiguration configuration)
    {
        var package = configuration["Agent:WindowsX64Package"];
        if (string.IsNullOrWhiteSpace(package) || !Path.IsPathFullyQualified(package) || !File.Exists(package))
            return Results.NotFound(new { message = "Pacote do agente ainda indisponível neste servidor." });

        return Results.File(package, "application/zip", "Sentinela-Agente-Windows-x64.zip", enableRangeProcessing: true);
    }

    private static Task<IResult> IssueAsync(Guid id, IssueEnrollment input, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var asset = await db.Assets.FindAsync([id], cancellation);
            if (asset is null) return Results.NotFound();
            if (asset.Code != input.ConfirmCode) return IdentityModule.Invalid("Confirme o código conferido na etiqueta.");
            if (asset.State is "replaced" or "discarded") return IdentityModule.Conflict("O patrimônio está encerrado.");

            var sector = await CurrentSectorAsync(db, id, cancellation);
            if (sector is not { Active: true }) return IdentityModule.Conflict("O setor atual precisa estar ativo.");
            var previous = await db.Installations.Where(item => item.AssetId == id).OrderByDescending(item => item.EnrolledAt)
                .FirstOrDefaultAsync(cancellation);
            if (previous is not null && (!input.ReplaceExisting || (previous.RevokedAt is null && asset.State != "awaiting-reactivation")))
                return IdentityModule.Conflict("Revogue a instalação anterior ou coloque o patrimônio em Aguardando reativação e confirme a substituição.");

            await CancelGrantsAsync(db, id, now, cancellation);
            var token = NewToken();
            var expiresAt = now.AddMinutes(15);
            db.Enrollments.Add(new EnrollmentGrant
            {
                Id = Guid.CreateVersion7(), AssetId = id, SectorId = sector.Id, ActorId = actor, TokenHash = HashToken(token),
                ExpiresAt = expiresAt, ReplaceExisting = input.ReplaceExisting, AllowHardwareMismatch = input.AllowHardwareMismatch
            });
            writer.Record(context, id, actor, now, "agent.enrollment-issued", null, "Autorização emitida");
            return Results.Ok(new { ticket = token, expiresAt });
        });

    private static Task<IResult> RevokeAsync(Guid id, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (!await db.Assets.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
            var revoked = await RevokeAssetAsync(db, id, now, cancellation);
            if (revoked > 0) writer.Record(context, id, actor, now, "agent.revoked", null, "Instalação revogada");
            return Results.NoContent();
        });

    public static async Task<int> RevokeAssetAsync(AssetData db, Guid assetId, DateTimeOffset now, CancellationToken cancellation)
    {
        await CancelGrantsAsync(db, assetId, now, cancellation);
        return await db.Installations.Where(item => item.AssetId == assetId && item.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.RevokedAt, now), cancellation);
    }

    private static async Task<IResult> EnrollAsync(AgentEnrollment input, HttpContext context, IHostEnvironment host,
        AssetData db, AssetWriter writer, PulseStatus pulse, IConfiguration config)
    {
        var credential = ReadCredential(context, host);
        if (credential is null || input.InstallationId != credential.InstallationId || !ValidToken(input.Ticket) ||
            !ValidVersion(input.Version) || !AssetInputRules.ValidCode(input.Code) ||
            !AssetInputRules.OptionalText(input.Hardware?.Serial, 150) || input.Hardware?.Uuid == Guid.Empty)
            return Results.Unauthorized();

        return await WriteAsync(db, context, async cancellation =>
        {
            var hash = HashToken(input.Ticket!);
            var grant = await db.Enrollments.SingleOrDefaultAsync(item => item.TokenHash == hash, cancellation);
            if (grant is null || grant.CancelledAt is not null) return Results.Unauthorized();
            if (grant.InstallationId is not null)
            {
                var installation = await AuthenticateAsync(db, credential, cancellation);
                return installation?.Id == grant.InstallationId ? Results.NoContent() : Results.Unauthorized();
            }

            var now = pulse.Now;
            if (grant.ExpiresAt <= now) return Results.Unauthorized();
            var asset = await db.Assets.FindAsync([grant.AssetId], cancellation);
            var sector = await CurrentSectorAsync(db, grant.AssetId, cancellation);
            if (asset is null || asset.Code != input.Code || asset.State is "replaced" or "discarded" ||
                sector is not { Active: true } || sector.Id != grant.SectorId)
                return IdentityModule.Conflict("O patrimônio ou o setor mudou. Solicite uma nova autorização.");
            if (await db.Installations.AnyAsync(item => item.Id == credential.InstallationId, cancellation))
                return IdentityModule.Conflict("Identificador de instalação indisponível.");

            var previous = await db.Installations.Where(item => item.AssetId == asset.Id).OrderByDescending(item => item.EnrolledAt)
                .FirstOrDefaultAsync(cancellation);
            if (previous is not null && (!grant.ReplaceExisting ||
                (previous.RevokedAt is null && asset.State != "awaiting-reactivation")))
                return IdentityModule.Conflict("Já existe uma instalação. Revise a reativação.");
            if (previous is not null && !grant.AllowHardwareMismatch && HardwareChanged(previous, input.Hardware))
                return IdentityModule.Conflict("Identificadores de hardware precisam de revisão de TI.");

            if (previous is { RevokedAt: null })
            {
                previous.RevokedAt = now;
                await db.SaveChangesAsync(cancellation);
            }
            var added = new AgentInstallation
            {
                Id = credential.InstallationId, AssetId = asset.Id, SecretHash = HashToken(credential.Secret),
                Version = input.Version!, Serial = input.Hardware?.Serial?.Trim(), HardwareUuid = input.Hardware?.Uuid,
                EnrolledAt = now
            };
            db.Installations.Add(added);
            grant.InstallationId = added.Id;
            if (asset.State == "awaiting-reactivation")
            {
                asset.State = "active";
                asset.Version = Guid.CreateVersion7();
            }
            writer.Record(context, asset.Id, grant.ActorId, now, previous is null ? "agent.enrolled" : "agent.reactivated",
                previous?.Id.ToString(), added.Id.ToString());
            await OperationModule.RequestEnrollmentHostnameAsync(db, writer, context, asset, added, grant.ActorId, now, config);
            return Results.NoContent();
        });
    }

    private static Task<IResult> ReceivePulseAsync(AgentPulse input, HttpContext context, IHostEnvironment host,
        AssetData db, AssetWriter writer, PulseStatus pulse) =>
        WithInstallationAsync(context, host, db, async (installation, cancellation) =>
        {
            if (input.Sequence <= 0 || input.Sequence >= long.MaxValue || !ValidVersion(input.Version))
                return IdentityModule.Invalid("Heartbeat inválido.");
            var now = pulse.Now;
            var row = await db.Pulses.FindAsync([installation.Id], cancellation);
            var asset = await db.Assets.FindAsync([installation.AssetId], cancellation);
            var sector = await CurrentSectorAsync(db, installation.AssetId, cancellation);
            var fresh = row is null || input.Sequence > row.Sequence;
            var resumed = row is null || row.LastSeenAt < pulse.Cutoff;
            if (row is null)
            {
                row = new PulseState { InstallationId = installation.Id };
                db.Pulses.Add(row);
            }
            if (fresh)
            {
                row.Sequence = input.Sequence;
                row.LastSeenAt = now;
                row.RequestInventory = row.RequestInventory || resumed;
                installation.Version = input.Version!;
                if (resumed) writer.Record(context, installation.AssetId, installation.Id, now, "agent.pulse-resumed",
                    null, "Comunicação observada");
            }

            var requestInventory = row.RequestInventory || row.LastInventoryAt is null ||
                row.LastInventoryAt <= now.AddSeconds(-pulse.InventorySeconds);
            var sectorLabel = sector!.Floor.Length == 0 ? sector.Name : $"{sector.Name} · {sector.Floor}";
            return Results.Ok(new PulseReceipt(row.Sequence, pulse.HeartbeatSeconds, pulse.InventorySeconds,
                requestInventory, asset!.Code, sectorLabel));
        });

    private static Task<IResult> ReceiveInventoryAsync(InventoryInput input, HttpContext context, IHostEnvironment host,
        AssetData db, AssetWriter writer, PulseStatus pulse) =>
        WithInstallationAsync(context, host, db, async (installation, cancellation) =>
        {
            var now = pulse.Now;
            var row = await db.Pulses.FindAsync([installation.Id], cancellation);
            if (row is null) return IdentityModule.Conflict("Envie um heartbeat antes do inventário.");
            var result = await AssetCommands.RecordObservationAsync(installation.AssetId, input, context, db,
                writer, installation.Id, now, installation.Id);
            if (result is IStatusCodeHttpResult { StatusCode: 201 })
            {
                row.LastInventoryAt = now;
                row.RequestInventory = false;
            }
            return result;
        });

    internal static async Task<IResult> WithInstallationAsync(HttpContext context, IHostEnvironment host, AssetData db,
        Func<AgentInstallation, CancellationToken, Task<IResult>> operation)
    {
        var credential = ReadCredential(context, host);
        if (credential is null) return Results.Unauthorized();
        return await WriteAsync(db, context, async cancellation =>
        {
            var installation = await AuthenticateAsync(db, credential, cancellation);
            return installation is null ? Results.Unauthorized() : await operation(installation, cancellation);
        });
    }

    private static async Task<IResult> WriteAsync(AssetData db, HttpContext context, Func<CancellationToken, Task<IResult>> operation)
    {
        var cancellation = context.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await AssetWriter.AcquireAssetLockAsync(db, cancellation);
        var result = await operation(cancellation);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return result;
    }

    private static Task<int> CancelGrantsAsync(AssetData db, Guid id, DateTimeOffset now, CancellationToken cancellation) =>
        db.Enrollments.Where(item => item.AssetId == id && item.InstallationId == null && item.CancelledAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.CancelledAt, now), cancellation);

    private static Task<Sector?> CurrentSectorAsync(AssetData db, Guid id, CancellationToken cancellation) =>
        (from assignment in db.Assignments
         join sector in db.Sectors on assignment.SectorId equals sector.Id
         where assignment.AssetId == id && assignment.EndedAt == null
         select sector).SingleOrDefaultAsync(cancellation);

    private static AgentCredential? ReadCredential(HttpContext context, IHostEnvironment host)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!IdentityAuthentication.AcceptTransport(context.Request, host) ||
            !Guid.TryParse(context.Request.Headers[AgentProtocol.InstallationHeader], out var id) || id == Guid.Empty ||
            !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || !ValidToken(authorization[7..]))
            return null;
        context.Response.Headers.CacheControl = "no-store";
        return new AgentCredential(id, authorization[7..]);
    }

    private static async Task<AgentInstallation?> AuthenticateAsync(AssetData db, AgentCredential credential, CancellationToken cancellation)
    {
        var installation = await db.Installations.SingleOrDefaultAsync(item => item.Id == credential.InstallationId &&
            item.RevokedAt == null, cancellation);
        return installation is not null && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(installation.SecretHash),
            Convert.FromHexString(HashToken(credential.Secret))) ? installation : null;
    }

    private static bool ValidVersion(string? version) => version is { Length: <= 32 } && Version.TryParse(version, out _);

    private static bool HardwareChanged(AgentInstallation previous, HardwareIdentity? identity) =>
        (previous.HardwareUuid is not null && previous.HardwareUuid != identity?.Uuid) ||
        (previous.Serial is not null && !string.Equals(previous.Serial, identity?.Serial?.Trim(), StringComparison.OrdinalIgnoreCase));
}

internal sealed class AgentReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.Installations.AnyAsync(cancellationToken);
        await db.Pulses.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
