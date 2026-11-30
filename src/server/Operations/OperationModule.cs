using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Contracts;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;
using Sentinela.Server.Identity;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Operations;

internal static class OperationModule
{
    public static void MapOperations(this WebApplication app)
    {
        var asset = app.MapGroup("/api/v1/assets/{id:guid}/operations").RequireAuthorization(AssetRead)
            .AddEndpointFilter<IdentityRequestFilter>();
        asset.MapGet("", ListAsync);
        asset.MapPost("", RequestAsync).RequireAuthorization(AssetManage).RequireRateLimiting("operation-write");
        var operations = app.MapGroup("/api/v1/operations/{id:guid}").RequireAuthorization(AssetRead)
            .AddEndpointFilter<IdentityRequestFilter>();
        operations.MapGet("", DetailsAsync);
        operations.MapPost("/review", ReviewAsync).RequireAuthorization(AssetManage).RequireRateLimiting("operation-write");

        var agent = app.MapGroup("/agent/v1/operations");
        agent.MapGet("", QueueAsync);
        agent.MapPut("/{id:guid}/receipts/{receiptId:guid}", ReceiptAsync);
    }

    private static async Task<IResult> ListAsync(Guid id, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        var items = await db.Operations.AsNoTracking().Where(item => item.AssetId == id).OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id).Take(30).ToListAsync(cancellation);
        var now = clock.GetUtcNow();
        return Results.Ok(items.Select(item => View(item, now)));
    }

    private static async Task<IResult> DetailsAsync(Guid id, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        var item = await db.Operations.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellation);
        if (item is null) return Results.NotFound();
        var evidence = await db.OperationReceipts.AsNoTracking().Where(entry => entry.OperationId == id)
            .OrderBy(entry => entry.At).ThenBy(entry => entry.Id).Take(50).ToListAsync(cancellation);
        return Results.Ok(new { operation = View(item, clock.GetUtcNow()), receipts = evidence.Select(entry => new
        {
            entry.Id, entry.State, entry.At, evidence = JsonSerializer.Deserialize<OperationReceipt>(entry.Evidence)
        }) });
    }

    private static object View(DeviceOperation item, DateTimeOffset now) => new
    {
        item.Id, item.AssetId, item.InstallationId, item.RequestedBy, item.Kind, item.Source, item.Reason,
        item.Simulate, state = OperationRules.State(item, now), item.CreatedAt, item.ExpiresAt, item.VerifyBy,
        item.FinishedAt, item.Hostname, network = OperationRules.Intent(item)
    };

    private static Task<IResult> RequestAsync(Guid id, RequestOperation input, HttpContext context,
        AssetData db, AssetWriter writer, IConfiguration config)
    {
        if (input.Kind is not ("inventory" or "hostname" or "network") ||
            !AssetInputRules.ValidText(input.Reason, 350) || (input.Kind == "network") != (input.Network is not null))
            return Task.FromResult(Invalid("Informe ação, justificativa e apenas os parâmetros da ação selecionada."));
        if (!input.Simulate && input.Kind != "inventory" && !config.GetValue("Operations:AllowWindowsChanges", false))
            return Task.FromResult(Conflict("Alterações reais estão desabilitadas neste servidor. Use uma simulação."));

        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var asset = await db.Assets.FindAsync([id], cancellation);
            if (asset is null) return Results.NotFound();
            if (asset.State is "discarded" or "replaced") return Conflict("O patrimônio está encerrado.");
            var installation = await db.Installations.SingleOrDefaultAsync(item => item.AssetId == id && item.RevokedAt == null, cancellation);
            if (installation is null || !Version.TryParse(installation.Version, out var version) || version < new Version(1, 1))
                return Conflict("Atualize ou cadastre um agente com suporte a operações v1.");
            if (input.Kind == "hostname" && await OperationRules.HostnameInUseAsync(db, asset, cancellation))
                return Conflict("Outro patrimônio apresenta este hostname no inventário.");
            if (!await ReleaseExpiredAsync(db, id, now, cancellation))
                return Conflict("Existe uma operação pendente. Aguarde ou revise o resultado antes de solicitar outra.");

            Guid? reservationId = null;
            if (input.Network is { } network)
            {
                var check = await OperationRules.CheckNetworkAsync(db, asset, network, cancellation);
                if (check.Error is not null) return Conflict(check.Error);
                reservationId = check.Reservation;
            }
            var operation = Create(asset, installation.Id, actor, now, input.Kind, input.Reason!.Trim(), input.Simulate,
                "panel", input.Network, reservationId);
            db.Operations.Add(operation);
            writer.Record(context, id, actor, now, "operation.requested", null, input.Kind);
            return Results.Json(View(operation, now), statusCode: 201);
        });
    }

    public static async Task RequestEnrollmentHostnameAsync(AssetData db, AssetWriter writer, HttpContext context,
        Asset asset, AgentInstallation installation, Guid actor, DateTimeOffset now, IConfiguration config)
    {
        if (!config.GetValue("Operations:EnrollmentHostname", false) || !config.GetValue("Operations:AllowWindowsChanges", false) ||
            !Version.TryParse(installation.Version, out var version) || version < new Version(1, 1) ||
            !await ReleaseExpiredAsync(db, asset.Id, now, context.RequestAborted)) return;

        db.Operations.Add(Create(asset, installation.Id, actor, now, "hostname", "Padronização da instalação autorizada.",
            false, "enrollment", null, null));
        writer.Record(context, asset.Id, actor, now, "operation.requested", null, "hostname");
    }

    private static DeviceOperation Create(Asset asset, Guid installation, Guid actor, DateTimeOffset now, string kind,
        string reason, bool simulate, string source, NetworkIntent? network, Guid? reservationId) => new()
    {
        Id = Guid.CreateVersion7(), AssetId = asset.Id, Code = asset.Code, InstallationId = installation,
        RequestedBy = actor, Kind = kind, Source = source, Reason = reason, Simulate = simulate,
        State = "requested", Hostname = kind == "hostname" ? asset.Code : null, ReservationId = reservationId,
        NetworkJson = network is null ? null : JsonSerializer.Serialize(network), CreatedAt = now, ExpiresAt = now.AddMinutes(10)
    };

    private static async Task<bool> ReleaseExpiredAsync(AssetData db, Guid asset, DateTimeOffset now, CancellationToken cancellation)
    {
        var pending = await db.Operations.SingleOrDefaultAsync(item => item.AssetId == asset && item.FinishedAt == null, cancellation);
        if (pending is null) return true;
        if (OperationRules.State(pending, now) != "expired") return false;
        pending.State = "expired";
        pending.FinishedAt = now;
        await db.SaveChangesAsync(cancellation);
        return true;
    }

    private static Task<IResult> ReviewAsync(Guid id, ReviewOperation input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!AssetInputRules.ValidText(input.Note, 350)) return Task.FromResult(Invalid("Informe a justificativa da revisão."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var item = await db.Operations.FindAsync([id], context.RequestAborted);
            if (item is null) return Results.NotFound();
            var previous = OperationRules.State(item, now);
            if (item.FinishedAt is not null || previous is not ("requested" or "expired" or "unknown"))
                return Conflict("A operação ainda está em execução ou já foi encerrada.");
            item.State = previous == "requested" ? "cancelled" : previous;
            item.FinishedAt = now;
            writer.Record(context, item.AssetId, actor, now, "operation.reviewed", previous, input.Note!.Trim());
            return Results.NoContent();
        });
    }

    private static Task<IResult> QueueAsync(HttpContext context, IHostEnvironment host, AssetData db, TimeProvider clock) =>
        AgentModule.WithInstallationAsync(context, host, db, async (installation, cancellation) =>
        {
            var now = clock.GetUtcNow();
            var item = await db.Operations.AsNoTracking().SingleOrDefaultAsync(item => item.InstallationId == installation.Id &&
                item.State == "requested" && item.FinishedAt == null && item.ExpiresAt > now, cancellation);
            if (item is null) return Results.Ok(Array.Empty<OperationCommand>());
            return Results.Ok(new[] { new OperationCommand(item.Id, installation.Id, item.Code, item.Kind,
                item.Simulate, item.ExpiresAt, item.Hostname, OperationRules.Intent(item)) });
        });

    private static Task<IResult> ReceiptAsync(Guid id, Guid receiptId, OperationReceipt input, HttpContext context,
        IHostEnvironment host, AssetData db, AssetWriter writer, IConfiguration config, TimeProvider clock) =>
        AgentModule.WithInstallationAsync(context, host, db, async (installation, cancellation) =>
        {
            if (receiptId == Guid.Empty || input.AttemptId == Guid.Empty || !AssetInputRules.OptionalText(input.Note, 200) ||
                !AssetInputRules.OptionalText(input.Hostname, 253) || !ValidEvidence(input.Before) || !ValidEvidence(input.Observed))
                return Invalid("Recibo inválido.");
            var item = await db.Operations.SingleOrDefaultAsync(item => item.Id == id && item.InstallationId == installation.Id, cancellation);
            if (item is null) return Results.NotFound();
            var payload = JsonSerializer.Serialize(input);
            var existing = await db.OperationReceipts.FindAsync([receiptId], cancellation);
            if (existing is not null)
                return existing.OperationId == id && JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(payload),
                    JsonSerializer.Deserialize<JsonElement>(existing.Evidence))
                    ? Results.Ok(new OperationAck(existing.State, item.VerifyBy)) : Conflict("Recibo já usado com outros dados.");
            if (item.FinishedAt is not null || (item.AttemptId.HasValue && item.AttemptId != input.AttemptId))
                return Conflict("A tentativa não pode continuar.");

            var now = clock.GetUtcNow();
            if (!await PerformTransitionAsync(item, input, db, config, now, cancellation))
                return Conflict("Transição, validade ou evidência incompatível com a operação.");
            db.OperationReceipts.Add(new DeviceOperationReceipt
            {
                Id = receiptId, OperationId = id, State = item.State, Evidence = payload, At = now
            });
            writer.Record(context, item.AssetId, installation.Id, now, "operation.state", null, $"{item.Kind} · {item.State}");
            return Results.Ok(new OperationAck(item.State, item.VerifyBy));
        });

    private static async Task<bool> PerformTransitionAsync(DeviceOperation item, OperationReceipt receipt, AssetData db,
        IConfiguration config, DateTimeOffset now, CancellationToken cancellation)
    {
        if (item.State == "requested")
        {
            if (receipt.State != "executing" || now >= item.ExpiresAt) return false;
            var allowed = item.Simulate || item.Kind == "inventory" || config.GetValue("Operations:AllowWindowsChanges", false);
            var asset = await db.Assets.FindAsync([item.AssetId], cancellation);
            if (asset is null || asset.State is "discarded" or "replaced") allowed = false;
            if (allowed && item.Kind == "hostname" && asset is not null)
                allowed = !await OperationRules.HostnameInUseAsync(db, asset, cancellation);
            if (allowed && OperationRules.Intent(item) is { } intent && asset is not null)
            {
                var check = await OperationRules.CheckNetworkAsync(db, asset, intent, cancellation);
                allowed = check.Error is null && check.Reservation == item.ReservationId;
            }
            item.AttemptId = receipt.AttemptId;
            item.State = allowed ? "executing" : "rejected";
            item.StartedAt = now;
            item.VerifyBy = item.Kind == "hostname" ? now.AddHours(24) : now.AddMinutes(2);
            if (!allowed) item.FinishedAt = now;
            return true;
        }

        if (receipt.State == "awaiting-restart" && !item.Simulate && item.Kind == "hostname" && item.State == "executing" && item.VerifyBy > now)
        {
            item.State = receipt.State;
            return true;
        }
        if (receipt.State == "verifying" && item.Kind == "network" && item.State == "executing" &&
            item.VerifyBy > now && ValidDesiredNetwork(item, receipt))
        {
            item.State = receipt.State;
            return true;
        }
        if (receipt.State == "rolled-back" && item.Kind == "network" && receipt.Before is { } before && receipt.Observed is { } restored
            && OperationEvidence.Restored(before, restored))
        {
            return Finish(item, "rolled-back", now);
        }
        if (receipt.State is "rejected" or "failed" or "unknown")
            return Finish(item, receipt.State, now);
        if (receipt.State != (item.Simulate ? "simulated" : "completed")) return false;

        var valid = item.Kind switch
        {
            "hostname" => item.VerifyBy > now && string.Equals(receipt.Hostname, item.Hostname, StringComparison.OrdinalIgnoreCase),
            "network" => item.State == "verifying" && ValidDesiredNetwork(item, receipt) &&
                await MatchesVerifiedNetworkAsync(item.Id, receipt, db, cancellation),
            "inventory" => receipt.ObservationId.HasValue && await db.Observations.AnyAsync(observation =>
                observation.Id == receipt.ObservationId && observation.AssetId == item.AssetId &&
                observation.InstallationId == item.InstallationId && observation.ReceivedAt >= item.StartedAt, cancellation),
            _ => false
        };
        return valid && Finish(item, receipt.State, now);
    }

    private static async Task<bool> MatchesVerifiedNetworkAsync(Guid id, OperationReceipt final, AssetData db, CancellationToken cancellation)
    {
        var json = await db.OperationReceipts.Where(item => item.OperationId == id && item.State == "verifying")
            .Select(item => item.Evidence).SingleOrDefaultAsync(cancellation);
        var verified = json is null ? null : JsonSerializer.Deserialize<OperationReceipt>(json);
        return verified?.Before is { } before && verified.Observed is { } observed &&
            OperationEvidence.Unchanged(before, final.Before!) && OperationEvidence.Unchanged(observed, final.Observed!);
    }

    private static bool Finish(DeviceOperation item, string state, DateTimeOffset now)
    {
        item.State = state;
        item.FinishedAt = now;
        return true;
    }

    private static bool ValidDesiredNetwork(DeviceOperation item, OperationReceipt receipt)
    {
        var intent = OperationRules.Intent(item);
        if (intent is null || receipt.Before is not { } before || receipt.Observed is not { } after || !OperationEvidence.Matches(intent, after))
            return false;
        if (intent.Mode == "dns" && (before.Dhcp != after.Dhcp || before.Address != after.Address ||
            before.Prefix != after.Prefix || before.Gateway != after.Gateway || before.GatewayMetric != after.GatewayMetric)) return false;
        return intent.DnsMode != "keep" || (before.DnsAutomatic == after.DnsAutomatic &&
            (before.DnsAutomatic || before.Dns.SequenceEqual(after.Dns)));
    }

    private static bool ValidEvidence(NetworkState? state) => state is null ||
        (state.Dns is { Length: <= 8 } && state.Dns.All(item => AssetInputRules.TryAddress(item, out _)) &&
         (state.Address is null || AssetInputRules.TryAddress(state.Address, out _)) &&
         (state.Gateway is null || AssetInputRules.TryAddress(state.Gateway, out _)) &&
         state.Prefix is null or (>= 0 and <= 32));
}

internal sealed class OperationReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.Operations.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
