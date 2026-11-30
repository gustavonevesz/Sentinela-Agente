using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Ipam;

internal static class IpamProjection
{
    public static async Task SyncObservationAsync(AssetData db, Observation observation, DateTimeOffset now, CancellationToken cancellation)
    {
        var bindings = await db.InterfaceBindings.Where(item => item.AssetId == observation.AssetId).ToListAsync(cancellation);
        var existing = await db.AddressEvidence.Where(item => item.AssetId == observation.AssetId &&
            item.Origin == "inventory" && item.EndedAt == null).ToListAsync(cancellation);
        if (bindings.Count == 0 && existing.Count == 0) return;

        var contexts = bindings.Select(item => item.ContextId).Distinct().ToArray();
        var ranges = await db.NetworkRanges.Where(item => contexts.Contains(item.ContextId)).ToListAsync(cancellation);
        var payload = JsonSerializer.Deserialize<InventoryPayload>(observation.Payload)!;
        var desired = new HashSet<(Guid Context, string Address, string Source)>();
        foreach (var item in payload.Interfaces)
        {
            var key = item.Name!.Trim().ToUpperInvariant();
            var binding = bindings.SingleOrDefault(entry => entry.InterfaceKey == key);
            if (binding is null) continue;
            foreach (var address in item.Addresses!)
            {
                if (ranges.Any(range => range.ContextId == binding.ContextId && IpamRules.Contains(range, address!)))
                    desired.Add((binding.ContextId, address!, $"inventory:{observation.AssetId:N}:{key}"));
            }
        }

        var changed = new HashSet<(Guid Context, string Address)>();
        foreach (var item in existing)
        {
            if (desired.Remove((item.ContextId, item.Address, item.SourceKey)))
            {
                item.SeenAt = observation.ObservedAt;
                item.ExpiresAt = observation.ObservedAt.AddHours(24);
            }
            else item.EndedAt = now;
            changed.Add((item.ContextId, item.Address));
        }
        foreach (var item in desired)
        {
            db.AddressEvidence.Add(new AddressEvidence
            {
                Id = Guid.CreateVersion7(), ContextId = item.Context, Address = item.Address, SourceKey = item.Source,
                Origin = "inventory", Kind = "occupied", AssetId = observation.AssetId,
                Detail = "Interface vinculada ao contexto", SeenAt = observation.ObservedAt,
                ExpiresAt = observation.ObservedAt.AddHours(24)
            });
            changed.Add((item.Context, item.Address));
        }
        await db.SaveChangesAsync(cancellation);
        foreach (var item in changed)
            await ReconcileAsync(db, item.Context, item.Address, now, cancellation);
    }

    public static async Task<Guid[]?> DisputedAsync(AssetData db, Guid contextId, string address,
        DateTimeOffset now, CancellationToken cancellation)
    {
        var occupants = await db.AddressEvidence.Where(item => item.ContextId == contextId && item.Address == address &&
            item.EndedAt == null && item.ExpiresAt > now && item.Kind == "occupied")
            .Select(item => item.AssetId).Distinct().ToListAsync(cancellation);
        var assets = occupants.OfType<Guid>().Distinct().ToList();
        var reservation = await db.AddressReservations.SingleOrDefaultAsync(item => item.ContextId == contextId &&
            item.Address == address && item.ReleasedAt == null, cancellation);
        var reservationMismatch = reservation is not null && occupants.Any(item => item is null || item != reservation.AssetId);
        if (assets.Count < 2 && !reservationMismatch) return null;
        if (reservation?.AssetId is { } reserved && !assets.Contains(reserved)) assets.Add(reserved);
        return assets.Order().ToArray();
    }

    public static async Task ReconcileAsync(AssetData db, Guid contextId, string address, DateTimeOffset now, CancellationToken cancellation)
    {
        var participants = await DisputedAsync(db, contextId, address, now, cancellation);
        if (participants is null) return;
        var current = await db.IpIncidents.SingleOrDefaultAsync(item => item.ContextId == contextId &&
            item.Address == address && item.ResolvedAt == null, cancellation);
        if (current is null)
        {
            current = new IpIncident
            {
                Id = Guid.CreateVersion7(), ContextId = contextId, Address = address, Status = "suspected",
                OpenedAt = now, LastEvidenceAt = now, Participants = participants
            };
            db.IpIncidents.Add(current);
            AddEvent(db, current.Id, null, now, "suspected", "Evidências incompatíveis no mesmo contexto.");
            return;
        }

        var all = current.Participants.Union(participants).Order().ToArray();
        if (all.SequenceEqual(current.Participants)) return;
        current.Participants = all;
        current.LastEvidenceAt = now;
        AddEvent(db, current.Id, null, now, current.Status, "Novo patrimônio incluído pelas evidências.");
    }

    public static void AddEvent(AssetData db, Guid incidentId, Guid? actor, DateTimeOffset now, string status, string note) =>
        db.IpIncidentEvents.Add(new IpIncidentEvent { Id = Guid.CreateVersion7(), IncidentId = incidentId, ActorId = actor,
            Status = status, At = now, Note = note });
}
