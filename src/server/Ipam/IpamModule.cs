using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Server.Assets;
using Sentinela.Server.Identity;
using static Sentinela.Server.Assets.AssetInputRules;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Ipam;

internal static class IpamModule
{
    public static void MapIpam(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/ipam").RequireAuthorization(AssetRead).AddEndpointFilter<IdentityRequestFilter>();
        IpamQueries.Map(api);
        api.MapPost("/incidents/{id:guid}/dismissal", DismissAsync);
        var writes = api.MapGroup("").RequireAuthorization(AssetManage).RequireRateLimiting("ipam-write");
        writes.MapPost("/contexts", CreateContextAsync);
        writes.MapPost("/contexts/{id:guid}/ranges", CreateRangeAsync);
        writes.MapPut("/contexts/{id:guid}/bindings", BindAsync);
        writes.MapPost("/contexts/{id:guid}/evidence", AddEvidenceAsync);
        writes.MapPost("/evidence/{id:guid}/withdrawal", WithdrawEvidenceAsync);
        writes.MapPost("/contexts/{id:guid}/reservations", ReserveAsync);
        writes.MapPost("/reservations/{id:guid}/release", ReleaseAsync);
        writes.MapPatch("/incidents/{id:guid}", ChangeIncidentAsync);
    }

    private static Task<IResult> CreateContextAsync(CreateContext input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidText(input.Name, 100)) return Task.FromResult(Invalid("Informe o nome do contexto de rede."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var key = input.Name!.Trim().ToUpperInvariant();
            if (await db.NetworkContexts.AnyAsync(item => item.Key == key, context.RequestAborted))
                return Conflict("Já existe um contexto com esse nome.");
            var item = new NetworkContext { Id = Guid.CreateVersion7(), Name = input.Name.Trim(), Key = key };
            db.NetworkContexts.Add(item);
            writer.Record(context, item.Id, actor, now, "ipam.context-created", null, item.Name, asset: false);
            return Results.Json(new { item.Id, item.Name }, statusCode: 201);
        });
    }

    private static Task<IResult> CreateRangeAsync(Guid id, CreateRange input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!IPNetwork.TryParse(input.Cidr, out var network) ||
            !IpamRules.TryCanonical(input.First, out var first) || !IpamRules.TryCanonical(input.Last, out var last) ||
            !ValidText(input.Category, 80) || !network.Contains(IPAddress.Parse(first)) || !network.Contains(IPAddress.Parse(last)) ||
            IpamRules.Number(IPAddress.Parse(first)) > IpamRules.Number(IPAddress.Parse(last)))
            return Task.FromResult(Invalid("Informe uma sub-rede CIDR, limites em ordem dentro dela e a categoria."));

        return writer.RunAsync(context, async (actor, now) =>
        {
            if (!await db.NetworkContexts.AnyAsync(item => item.Id == id, context.RequestAborted)) return Results.NotFound();
            var range = new NetworkRange
            {
                Id = Guid.CreateVersion7(), ContextId = id, Cidr = network.ToString(),
                First = first, Last = last, Category = input.Category!.Trim()
            };
            var current = await db.NetworkRanges.Where(item => item.ContextId == id).ToListAsync(context.RequestAborted);
            if (current.Any(item => IpamRules.Contains(item, first) || IpamRules.Contains(item, last) || IpamRules.Contains(range, item.First)))
                return Conflict("A faixa se sobrepõe a uma faixa cadastrada neste contexto.");
            db.NetworkRanges.Add(range);
            writer.Record(context, id, actor, now, "ipam.range-created", null, $"{first}–{last}", asset: false);
            return Results.Json(range, statusCode: 201);
        });
    }

    private static Task<IResult> BindAsync(Guid id, BindInterface input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidText(input.InterfaceName, 100)) return Task.FromResult(Invalid("Informe o nome exato da interface observada."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var asset = await db.Assets.Include(item => item.Current).SingleOrDefaultAsync(item => item.Id == input.AssetId, cancellation);
            if (asset is null || !await db.NetworkContexts.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
            if (asset.State is "discarded" or "replaced") return Conflict("O patrimônio está encerrado.");
            var key = input.InterfaceName!.Trim().ToUpperInvariant();
            if (asset.Current is not { } current || !System.Text.Json.JsonSerializer.Deserialize<InventoryPayload>(current.Payload)!
                    .Interfaces.Any(item => item.Name!.Trim().ToUpperInvariant() == key))
                return Conflict("A interface precisa constar no inventário atual.");
            var binding = await db.InterfaceBindings.FindAsync([asset.Id, key], cancellation);
            var previous = binding?.ContextId;
            if (binding is null) db.InterfaceBindings.Add(new InterfaceBinding { AssetId = asset.Id, InterfaceKey = key, ContextId = id });
            else binding.ContextId = id;
            await db.SaveChangesAsync(cancellation);
            await IpamProjection.SyncObservationAsync(db, current, now, cancellation);
            writer.Record(context, asset.Id, actor, now, "ipam.interface-bound", previous?.ToString(), id.ToString());
            return Results.NoContent();
        });
    }

    private static Task<IResult> AddEvidenceAsync(Guid id, AddEvidence input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!IpamRules.TryCanonical(input.Address, out var address) || input.Origin is not ("dhcp" or "inspection") ||
            input.Kind is not ("occupied" or "available" or "candidate") || !ValidText(input.Detail, 350) ||
            input.ValidMinutes is < 1 or > 1440 || (input.AssetId.HasValue && input.Kind != "occupied"))
            return Task.FromResult(Invalid("Informe endereço, fonte, evidência, justificativa e validade de até 24 horas."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var range = await FindRangeAsync(db, id, address, cancellation);
            if (range is null) return Results.NotFound();
            if (input.AssetId is { } asset && !await db.Assets.AnyAsync(item => item.Id == asset, cancellation)) return Results.NotFound();
            if (IpamRules.Special(range, address)) return Conflict("Endereço especial ou fora de uso para alocação.");
            var key = $"{input.Origin}:{input.AssetId?.ToString("N") ?? "assessment"}";
            await db.AddressEvidence.Where(item => item.ContextId == id && item.Address == address &&
                item.SourceKey == key && item.EndedAt == null).ExecuteUpdateAsync(set => set.SetProperty(item => item.EndedAt, now), cancellation);
            var evidence = new AddressEvidence { Id = Guid.CreateVersion7(), ContextId = id, Address = address,
                SourceKey = key, Origin = input.Origin, Kind = input.Kind, Detail = input.Detail!.Trim(), AssetId = input.AssetId,
                SeenAt = now, ExpiresAt = now.AddMinutes(input.ValidMinutes) };
            db.AddressEvidence.Add(evidence);
            await db.SaveChangesAsync(cancellation);
            await IpamProjection.ReconcileAsync(db, id, address, now, cancellation);
            writer.Record(context, id, actor, now, "ipam.evidence-recorded", null, $"{address} · {input.Kind}", asset: false);
            return Results.Json(new { evidence.Id }, statusCode: 201);
        });
    }

    private static Task<IResult> ReserveAsync(Guid id, ReserveAddress input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!IpamRules.TryCanonical(input.Address, out var address) || !ValidText(input.Reason, 350))
            return Task.FromResult(Invalid("Informe endereço e justificativa para a reserva."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var range = await FindRangeAsync(db, id, address, cancellation);
            if (range is null) return Results.NotFound();
            if (input.AssetId is { } asset && !await db.Assets.AnyAsync(item => item.Id == asset &&
                item.State != "discarded" && item.State != "replaced", cancellation)) return Results.NotFound();
            var evidence = await db.AddressEvidence.Where(item => item.ContextId == id && item.Address == address).ToListAsync(cancellation);
            var reserved = await db.AddressReservations.SingleOrDefaultAsync(item => item.ContextId == id &&
                item.Address == address && item.ReleasedAt == null, cancellation);
            var incident = await db.IpIncidents.SingleOrDefaultAsync(item => item.ContextId == id &&
                item.Address == address && item.ResolvedAt == null, cancellation);
            if (IpamRules.Classify(address, range, evidence, reserved, incident, now) != "available")
                return Conflict("A reserva exige disponibilidade validada e ausência de conflitos.");
            var created = new AddressReservation { Id = Guid.CreateVersion7(), ContextId = id, Address = address,
                Reason = input.Reason!.Trim(), AssetId = input.AssetId, ActorId = actor, CreatedAt = now };
            db.AddressReservations.Add(created);
            writer.Record(context, id, actor, now, "ipam.reserved", null, address, asset: false);
            return Results.Json(created, statusCode: 201);
        });
    }

    private static Task<IResult> WithdrawEvidenceAsync(Guid id, WithdrawEvidence input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidText(input.Note, 350)) return Task.FromResult(Invalid("Justifique a retirada da evidência."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var item = await db.AddressEvidence.FindAsync([id], context.RequestAborted);
            if (item is null) return Results.NotFound();
            if (item.Origin == "inventory") return Conflict("Retire a evidência corrigindo o inventário ou o vínculo da interface.");
            if (item.EndedAt is not null) return Results.NoContent();
            item.EndedAt = now;
            writer.Record(context, item.ContextId, actor, now, "ipam.evidence-withdrawn",
                item.Address, input.Note!.Trim(), asset: false);
            return Results.NoContent();
        });
    }

    private static Task<IResult> ReleaseAsync(Guid id, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, async (actor, now) =>
        {
            var reservation = await db.AddressReservations.FindAsync([id], context.RequestAborted);
            if (reservation is null) return Results.NotFound();
            if (reservation.ReleasedAt is not null) return Results.NoContent();
            if (await db.Operations.AnyAsync(item => item.ReservationId == id && item.FinishedAt == null, context.RequestAborted))
                return Conflict("A reserva está vinculada a uma operação em aberto. Revise a operação antes de liberar.");
            reservation.ReleasedAt = now;
            writer.Record(context, reservation.ContextId, actor, now, "ipam.released", reservation.Address, "released", asset: false);
            return Results.NoContent();
        });

    private static Task<IResult> ChangeIncidentAsync(Guid id, ChangeIncident input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (input.Status is not ("confirmed" or "investigating" or "resolved") || !ValidText(input.Note, 500))
            return Task.FromResult(Invalid("Informe o novo estado e uma nota de investigação."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var incident = await db.IpIncidents.FindAsync([id], cancellation);
            if (incident is null) return Results.NotFound();
            if (incident.ResolvedAt is not null) return Conflict("A ocorrência já foi encerrada.");
            if (input.Status == "resolved" && await IpamProjection.DisputedAsync(db, incident.ContextId, incident.Address, now, cancellation) is not null)
                return Conflict("Ainda existem evidências incompatíveis. Revise as fontes antes de encerrar.");
            var previous = incident.Status;
            incident.Status = input.Status;
            if (input.Status == "resolved") incident.ResolvedAt = now;
            IpamProjection.AddEvent(db, id, actor, now, input.Status, input.Note!.Trim());
            writer.Record(context, id, actor, now, "alerts.ip-status", previous, input.Status, asset: false);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> DismissAsync(Guid id, HttpContext context, AssetData db, IdentityStore identity)
    {
        var cancellation = context.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await AssetWriter.AcquireAssetLockAsync(db, cancellation);
        var user = await identity.CurrentAsync(IdentityAuthentication.SessionId(context), cancellation);
        if (user is null || !Permissions(user.Account).Contains(AssetRead)) return Results.Unauthorized();
        if (!await db.IpIncidents.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
        var dismissal = await db.IpDismissals.FindAsync([id, user.Account.Id], cancellation);
        if (dismissal is null)
        {
            db.IpDismissals.Add(new IpDismissal { IncidentId = id, UserId = user.Account.Id, At = identity.Now });
            await db.SaveChangesAsync(cancellation);
        }
        await transaction.CommitAsync(cancellation);
        return Results.NoContent();
    }

    public static async Task<NetworkRange?> FindRangeAsync(AssetData db, Guid context, string address, CancellationToken cancellation) =>
        (await db.NetworkRanges.Where(item => item.ContextId == context).ToListAsync(cancellation))
            .SingleOrDefault(item => IpamRules.Contains(item, address));
}

internal sealed record WithdrawEvidence(string? Note);

internal sealed class IpamReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.NetworkContexts.AnyAsync(cancellationToken);
        await db.IpIncidents.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
