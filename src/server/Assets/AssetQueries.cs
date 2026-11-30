using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Agents;
using static Sentinela.Server.Assets.AssetInputRules;

namespace Sentinela.Server.Assets;

internal static class AssetQueries
{
    public static void Map(RouteGroupBuilder routes)
    {
        routes.MapGet("/sectors", ListSectorsAsync);
        routes.MapGet("/sectors/{id:guid}", GetSectorAsync);
        routes.MapGet("/assets", ListAssetsAsync);
        routes.MapGet("/assets/{id:guid}", GetAssetAsync);
        routes.MapGet("/assets/{id:guid}/history", HistoryAsync);
        routes.MapGet("/assets/{id:guid}/observations", ObservationsAsync);
        routes.MapGet("/assets/{id:guid}/observations/{observationId:guid}", GetObservationAsync);
    }

    public static object SectorView(Sector sector) => new
    {
        sector.Id, sector.Name, floor = sector.Floor.Length == 0 ? null : sector.Floor, sector.Color, sector.Active, sector.Version
    };

    public static object AssetView(Asset asset) => new
    {
        asset.Id, asset.Code, asset.State, asset.SuccessorId, asset.Version
    };

    private static async Task<IResult> ListSectorsAsync(AssetData db, CancellationToken cancellation)
    {
        var sectors = await db.Sectors.AsNoTracking().OrderBy(sector => sector.NormalizedName)
            .ThenBy(sector => sector.NormalizedFloor).ToListAsync(cancellation);
        return Results.Ok(sectors.Select(SectorView));
    }

    private static async Task<IResult> GetSectorAsync(Guid id, AssetData db, CancellationToken cancellation)
    {
        var sector = await db.Sectors.FindAsync([id], cancellation);
        return sector is null ? Results.NotFound() : Results.Ok(SectorView(sector));
    }

    private static async Task<IResult> ListAssetsAsync(Guid? sectorId, string? query, string? sort, int? page,
        AssetData db, PulseStatus pulse, CancellationToken cancellation)
    {
        if ((page ?? 1) is < 1 or > 10_000 || query?.Length > 120 || sort is not (null or "code" or "ip" or "hostname"))
        {
            return Results.BadRequest(new { message = "Filtro ou paginação inválidos." });
        }

        const int pageSize = 30;
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var records = from asset in db.Assets.AsNoTracking()
                      join link in db.Assignments on asset.Id equals link.AssetId
                      join sector in db.Sectors on link.SectorId equals sector.Id
                      where link.EndedAt == null && (sectorId == null || sector.Id == sectorId)
                      select new { asset, sector };

        if (!string.IsNullOrWhiteSpace(query))
        {
            var text = query.Trim();
            var escaped = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            if (TryAddress(text, out var address))
            {
                var canonical = address!.ToString();
                records = records.Where(row => db.Addresses.Any(entry => entry.ObservationId == row.asset.CurrentObservationId
                    && entry.Address == canonical));
            }
            else
            {
                records = records.Where(row => EF.Functions.ILike(row.asset.Code, escaped, "\\")
                    || (row.asset.Current != null && EF.Functions.ILike(row.asset.Current.Hostname, escaped, "\\")));
            }
        }

        var totals = await records.GroupBy(_ => 1).Select(group => new
        {
            total = group.Count(),
            active = group.Count(row => row.asset.State == "active"),
            observed = group.Count(row => row.asset.CurrentObservationId != null)
        }).SingleOrDefaultAsync(cancellation);

        records = sort switch
        {
            "ip" => records.OrderBy(row => row.asset.Current!.PrimaryAddress == null)
                .ThenBy(row => row.asset.Current!.PrimaryAddress).ThenBy(row => row.asset.Code),
            "hostname" => records.OrderBy(row => row.asset.Current == null)
                .ThenBy(row => row.asset.Current!.Hostname).ThenBy(row => row.asset.Code),
            _ => records.OrderBy(row => row.asset.Code)
        };
        var rows = await records.Skip(((page ?? 1) - 1) * pageSize).Take(pageSize + 1).Select(row => new
        {
            row.asset.Id, row.asset.Code, row.asset.State, SectorId = row.sector.Id, Sector = row.sector.Name,
            Floor = row.sector.Floor, Hostname = row.asset.Current != null ? row.asset.Current.Hostname : null,
            Address = row.asset.Current != null ? row.asset.Current.PrimaryAddress : null,
            ObservedAt = row.asset.Current != null ? row.asset.Current.ObservedAt : (DateTimeOffset?)null,
            InstallationId = db.Installations.Where(item => item.AssetId == row.asset.Id && item.RevokedAt == null)
                .Select(item => (Guid?)item.Id).FirstOrDefault(),
            LastSeenAt = (from item in db.Installations
                          join heartbeat in db.Pulses on item.Id equals heartbeat.InstallationId
                          where item.AssetId == row.asset.Id && item.RevokedAt == null
                          select (DateTimeOffset?)heartbeat.LastSeenAt).FirstOrDefault()
        }).ToListAsync(cancellation);
        var coverage = await pulse.HasCoverageAsync(db, cancellation);
        await read.CommitAsync(cancellation);

        return Results.Ok(new
        {
            items = rows.Take(pageSize).Select(row => new AssetListRow(row.Id, row.Code, row.State, row.SectorId,
                row.Floor.Length == 0 ? row.Sector : $"{row.Sector} · {row.Floor}", row.Hostname, row.Address?.ToString(), row.ObservedAt,
                pulse.Describe(row.InstallationId, row.LastSeenAt, coverage), row.LastSeenAt)),
            total = totals?.total ?? 0, active = totals?.active ?? 0, observed = totals?.observed ?? 0,
            hasNext = rows.Count > pageSize
        });
    }

    private static async Task<IResult> GetAssetAsync(Guid id, AssetData db, PulseStatus pulse, CancellationToken cancellation)
    {
        await using var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var asset = await db.Assets.AsNoTracking().Include(item => item.Current).SingleOrDefaultAsync(item => item.Id == id, cancellation);
        if (asset is null) return Results.NotFound();
        var sector = await (from link in db.Assignments
                            join item in db.Sectors on link.SectorId equals item.Id
                            where link.AssetId == id && link.EndedAt == null
                            select item).SingleAsync(cancellation);
        var successor = asset.SuccessorId is { } successorId
            ? await db.Assets.Where(item => item.Id == successorId).Select(item => item.Code).SingleAsync(cancellation) : null;
        var active = await pulse.ForAssetAsync(db, id, cancellation);
        var coverage = await pulse.HasCoverageAsync(db, cancellation);
        await read.CommitAsync(cancellation);
        return Results.Ok(new
        {
            asset = AssetView(asset), sector = SectorView(sector), successor, expectedHostname = asset.Code,
            hostnameMismatch = asset.Current is not null && asset.Current.Hostname != asset.Code,
            communication = pulse.Describe(active?.Id, active?.LastSeenAt, coverage),
            agent = active,
            nextStates = new[] { "active", "maintenance", "awaiting-format", "awaiting-reactivation", "stock", "replaced", "discarded" }
                .Where(next => CanTransition(asset.State, next)),
            inventory = asset.Current is null ? null : ObservationView(asset.Current)
        });
    }

    private static Task<IResult> HistoryAsync(Guid id, int? page, AssetData db, CancellationToken cancellation) =>
        PageAsync(id, page, db, db.History.AsNoTracking().Where(item => item.AssetId == id)
            .OrderByDescending(item => item.OccurredAt).ThenByDescending(item => item.Id), cancellation);

    private static Task<IResult> ObservationsAsync(Guid id, int? page, AssetData db, CancellationToken cancellation) =>
        PageAsync(id, page, db, db.Observations.AsNoTracking().Where(item => item.AssetId == id)
            .OrderByDescending(item => item.ObservedAt).ThenByDescending(item => item.Id)
            .Select(item => new { item.Id, item.Hostname, item.ObservedAt, item.ReceivedAt }), cancellation);

    private static async Task<IResult> PageAsync<T>(Guid id, int? page, AssetData db, IQueryable<T> query, CancellationToken cancellation)
    {
        const int pageSize = 25;
        var number = page ?? 1;
        if (number is < 1 or > 10_000) return Results.BadRequest(new { message = "Página inválida." });
        if (!await db.Assets.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
        var rows = await query.Skip((number - 1) * pageSize).Take(pageSize + 1).ToListAsync(cancellation);
        return Results.Ok(new { items = rows.Take(pageSize), hasNext = rows.Count > pageSize });
    }

    private static async Task<IResult> GetObservationAsync(Guid id, Guid observationId, AssetData db, CancellationToken cancellation)
    {
        var observation = await db.Observations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == observationId && item.AssetId == id, cancellation);
        return observation is null ? Results.NotFound() : Results.Ok(ObservationView(observation));
    }

    private static object ObservationView(Observation observation) => new
    {
        observation.Id, observation.Hostname, observation.ObservedAt, observation.ReceivedAt,
        primaryAddress = observation.PrimaryAddress?.ToString(),
        source = observation.InstallationId is null ? "manual" : "agent",
        observation.InstallationId,
        data = JsonSerializer.Deserialize<InventoryPayload>(observation.Payload)
    };
}
