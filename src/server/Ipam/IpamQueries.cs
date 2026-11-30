using System.Data;
using System.Net;
using System.Numerics;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Ipam;

internal static class IpamQueries
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/contexts", ContextsAsync);
        api.MapGet("/contexts/{id:guid}/ranges", RangesAsync);
        api.MapGet("/contexts/{id:guid}/bindings", BindingsAsync);
        api.MapGet("/ranges/{id:guid}/map", MapAsync);
        api.MapGet("/ranges/{id:guid}/suggestions", SuggestionsAsync);
        api.MapGet("/contexts/{id:guid}/sector-map", SectorMapAsync);
        api.MapGet("/contexts/{id:guid}/address", AddressAsync);
        api.MapGet("/incidents", IncidentsAsync);
        api.MapGet("/incidents/{id:guid}", IncidentAsync);
        api.MapGet("/notifications", NotificationsAsync);
    }

    private static async Task<IResult> ContextsAsync(AssetData db, CancellationToken cancellation) =>
        Results.Ok(await db.NetworkContexts.AsNoTracking().OrderBy(item => item.Key)
            .Select(item => new { item.Id, item.Name }).ToListAsync(cancellation));

    private static async Task<IResult> RangesAsync(Guid id, AssetData db, CancellationToken cancellation) =>
        Results.Ok(await db.NetworkRanges.AsNoTracking().Where(item => item.ContextId == id)
            .OrderBy(item => item.Category).ThenBy(item => item.Cidr).ThenBy(item => item.Id).ToListAsync(cancellation));

    private static async Task<IResult> BindingsAsync(Guid id, AssetData db, CancellationToken cancellation) =>
        Results.Ok(await (from binding in db.InterfaceBindings
                          join asset in db.Assets on binding.AssetId equals asset.Id
                          where binding.ContextId == id
                          orderby asset.Code, binding.InterfaceKey
                          select new { binding.AssetId, asset.Code, interfaceName = binding.InterfaceKey })
            .ToListAsync(cancellation));

    private static async Task<IResult> MapAsync(Guid id, string? cursor, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        if (!ValidCursor(cursor, out var offset)) return Results.BadRequest(new { message = "Página de endereços inválida." });
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var range = await db.NetworkRanges.FindAsync([id], cancellation);
        if (range is null) return Results.NotFound();
        var first = IPAddress.Parse(range.First);
        var end = IpamRules.Number(IPAddress.Parse(range.Last));
        var start = IpamRules.Number(first) + offset;
        var cells = new List<(NetworkRange Range, string Address)>();
        for (var ip = start; ip <= end && cells.Count < IpamRules.PageSize; ip++)
            cells.Add((range, IpamRules.Address(ip, first.GetAddressBytes().Length).ToString()));

        var data = await LoadCellsAsync(db, range.ContextId, cells, clock.GetUtcNow(), cancellation);
        await read.CommitAsync(cancellation);
        var next = start + cells.Count;
        return Results.Ok(new { items = data, next = next <= end ? (offset + cells.Count).ToString() : null });
    }

    private static async Task<IResult> SectorMapAsync(Guid id, Guid sectorId, int? page, AssetData db, TimeProvider clock,
        CancellationToken cancellation)
    {
        if (!ValidPage(page)) return InvalidPage();
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        if (!await db.NetworkContexts.AnyAsync(item => item.Id == id, cancellation) ||
            !await db.Sectors.AnyAsync(item => item.Id == sectorId, cancellation)) return Results.NotFound();
        var addresses = await (from evidence in db.AddressEvidence
                               join link in db.Assignments on evidence.AssetId equals (Guid?)link.AssetId
                               where evidence.ContextId == id && evidence.Kind == "occupied" && evidence.EndedAt == null
                                   && link.SectorId == sectorId && link.EndedAt == null
                               select evidence.NumericAddress).Distinct().OrderBy(address => address)
            .Skip(((page ?? 1) - 1) * IpamRules.PageSize).Take(IpamRules.PageSize + 1).ToListAsync(cancellation);
        var ranges = await db.NetworkRanges.AsNoTracking().Where(item => item.ContextId == id).ToListAsync(cancellation);
        var cells = addresses.Take(IpamRules.PageSize).Select(address => address.ToString()).Select(address =>
            (Range: ranges.Single(item => IpamRules.Contains(item, address)), Address: address)).ToList();
        var content = await LoadCellsAsync(db, id, cells, clock.GetUtcNow(), cancellation);
        await read.CommitAsync(cancellation);
        return Results.Ok(new { items = content, hasNext = addresses.Count > IpamRules.PageSize });
    }

    private static async Task<IResult> SuggestionsAsync(Guid id, int? page, AssetData db, TimeProvider clock,
        CancellationToken cancellation)
    {
        if (!ValidPage(page)) return InvalidPage();
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var range = await db.NetworkRanges.FindAsync([id], cancellation);
        if (range is null) return Results.NotFound();
        var now = clock.GetUtcNow();
        var addresses = await db.AddressEvidence.FromSqlInterpolated($"""
            SELECT * FROM ipam.address_evidence
            WHERE "ContextId" = {range.ContextId} AND "NumericAddress" >= {IPAddress.Parse(range.First)}
                AND "NumericAddress" <= {IPAddress.Parse(range.Last)}
            """).Where(item => item.Kind == "available" && item.EndedAt == null && item.ExpiresAt > now)
            .Select(item => item.NumericAddress).Distinct().OrderBy(item => item)
            .Skip(((page ?? 1) - 1) * IpamRules.PageSize).Take(IpamRules.PageSize + 1).ToListAsync(cancellation);
        var cells = addresses.Take(IpamRules.PageSize).Select(item => (range, item.ToString())).ToList();
        var results = await LoadCellsAsync(db, range.ContextId, cells, now, cancellation);
        await read.CommitAsync(cancellation);
        return Results.Ok(new { items = results.Where(item => item.Status == "available"), hasNext = addresses.Count > IpamRules.PageSize });
    }

    private static async Task<IResult> AddressAsync(Guid id, string? address, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        if (!IpamRules.TryCanonical(address, out var canonical)) return Results.BadRequest(new { message = "Endereço inválido." });
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var range = await IpamModule.FindRangeAsync(db, id, canonical, cancellation);
        if (range is null) return Results.NotFound();

        var history = await db.AddressEvidence.AsNoTracking().Where(item => item.ContextId == id && item.Address == canonical)
            .OrderByDescending(item => item.SeenAt).ThenBy(item => item.Id).Take(50)
            .Select(item => new { item.Id, item.Origin, item.Kind, item.Detail, item.AssetId, item.SeenAt, item.ExpiresAt, item.EndedAt })
            .ToListAsync(cancellation);
        var reservations = await db.AddressReservations.AsNoTracking().Where(item => item.ContextId == id && item.Address == canonical)
            .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(30).ToListAsync(cancellation);
        var cells = await LoadCellsAsync(db, id, [(range, canonical)], clock.GetUtcNow(), cancellation);
        await read.CommitAsync(cancellation);
        return Results.Ok(new { cell = cells[0], evidence = history, reservations });
    }

    private static async Task<IResult> IncidentsAsync(Guid? contextId, string? status, int? page, AssetData db, TimeProvider clock,
        CancellationToken cancellation)
    {
        if (!ValidPage(page) || status is not (null or "open" or "suspected" or "confirmed" or "investigating" or "resolved"))
            return InvalidPage();
        var query = db.IpIncidents.AsNoTracking().Where(item => contextId == null || item.ContextId == contextId);
        if (status == "open") query = query.Where(item => item.ResolvedAt == null);
        else if (status is not null) query = query.Where(item => item.Status == status);
        var items = await query.OrderByDescending(item => item.OpenedAt).ThenBy(item => item.Id)
            .Skip(((page ?? 1) - 1) * 30).Take(31).ToListAsync(cancellation);
        return Results.Ok(new { items = await ViewsAsync(db, items.Take(30).ToList(), clock.GetUtcNow(), cancellation), hasNext = items.Count > 30 });
    }

    private static async Task<IResult> IncidentAsync(Guid id, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        var incident = await db.IpIncidents.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellation);
        if (incident is null) return Results.NotFound();
        var events = await db.IpIncidentEvents.AsNoTracking().Where(item => item.IncidentId == id)
            .OrderByDescending(item => item.At).ThenByDescending(item => item.Id).Take(50).ToListAsync(cancellation);
        return Results.Ok(new { incident = (await ViewsAsync(db, [incident], clock.GetUtcNow(), cancellation))[0], events });
    }

    private static async Task<IResult> NotificationsAsync(HttpContext context, AssetData db, TimeProvider clock, CancellationToken cancellation)
    {
        var user = Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var items = await db.IpIncidents.AsNoTracking().Where(item => item.ResolvedAt == null &&
                !db.IpDismissals.Any(dismissal => dismissal.IncidentId == item.Id && dismissal.UserId == user))
            .OrderByDescending(item => item.OpenedAt).ThenBy(item => item.Id).Take(10).ToListAsync(cancellation);
        return Results.Ok(await ViewsAsync(db, items, clock.GetUtcNow(), cancellation));
    }

    private static async Task<List<object>> ViewsAsync(AssetData db, List<IpIncident> rows, DateTimeOffset now, CancellationToken cancellation)
    {
        var ids = rows.SelectMany(item => item.Participants).Distinct().ToArray();
        var assets = await db.Assets.AsNoTracking().Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Code, cancellation);
        var contexts = rows.Select(item => item.ContextId).Distinct().ToArray();
        var names = await db.NetworkContexts.AsNoTracking().Where(item => contexts.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Name, cancellation);
        return rows.Select(item => (object)new
        {
            item.Id, item.ContextId, context = names[item.ContextId], item.Address, item.Status,
            item.OpenedAt, item.LastEvidenceAt, item.ResolvedAt, durationSeconds = ((item.ResolvedAt ?? now) - item.OpenedAt).TotalSeconds,
            participants = item.Participants.Select(id => new { id, code = assets.GetValueOrDefault(id) }).OrderBy(asset => asset.code)
        }).ToList();
    }

    private static async Task<List<IpCell>> LoadCellsAsync(AssetData db, Guid contextId, List<(NetworkRange Range, string Address)> cells,
        DateTimeOffset now, CancellationToken cancellation)
    {
        if (cells.Count == 0) return [];
        var addresses = cells.Select(item => item.Address).ToArray();
        var evidence = (await db.AddressEvidence.AsNoTracking().Where(item => item.ContextId == contextId && addresses.Contains(item.Address))
            .ToListAsync(cancellation)).ToLookup(item => item.Address);
        var reservations = await db.AddressReservations.AsNoTracking().Where(item => item.ContextId == contextId &&
            addresses.Contains(item.Address) && item.ReleasedAt == null).ToDictionaryAsync(item => item.Address, cancellation);
        var conflicts = await db.IpIncidents.AsNoTracking().Where(item => item.ContextId == contextId &&
            addresses.Contains(item.Address) && item.ResolvedAt == null).ToDictionaryAsync(item => item.Address, cancellation);

        return cells.Select(item =>
        {
            var reserved = reservations.GetValueOrDefault(item.Address);
            var conflict = conflicts.GetValueOrDefault(item.Address);
            var status = IpamRules.Classify(item.Address, item.Range, evidence[item.Address], reserved, conflict, now);
            return new IpCell(item.Address, item.Range.Cidr, item.Range.Category, status, reserved?.Id, conflict?.Id);
        }).ToList();
    }

    private static bool ValidCursor(string? cursor, out BigInteger offset)
    {
        offset = BigInteger.Zero;
        return cursor is null || (cursor.Length <= 39 && BigInteger.TryParse(cursor, out offset) && offset.Sign >= 0);
    }

    private static bool ValidPage(int? page) => (page ?? 1) is >= 1 and <= 10_000;
    private static IResult InvalidPage() => Results.BadRequest(new { message = "Página ou estado de filtro inválido." });
}

internal sealed record IpCell(string Address, string Cidr, string Category, string Status, Guid? ReservationId, Guid? IncidentId);
