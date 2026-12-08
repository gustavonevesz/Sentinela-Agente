using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sentinela.Contracts;
using Sentinela.Server.Agents;
using Sentinela.Server.Ipam;
using static Sentinela.Server.Assets.AssetInputRules;

namespace Sentinela.Server.Assets;

internal static class AssetCommands
{
    private static IResult Invalid(string message) => Results.BadRequest(new { message });
    private static IResult Conflict(string message) => Results.Conflict(new { message });

    public static Task<IResult> CreateSectorAsync(SectorInput input, HttpContext context, AssetData db, AssetWriter writer) =>
        SaveSectorAsync(null, input, context, db, writer);

    public static Task<IResult> UpdateSectorAsync(Guid id, SectorInput input, HttpContext context, AssetData db, AssetWriter writer) =>
        SaveSectorAsync(id, input, context, db, writer);

    public static Task<IResult> DeleteSectorAsync(Guid id, Guid expectedVersion, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var sector = await db.Sectors.FindAsync([id], cancellation);
            if (sector is null) return Results.NotFound();
            if (sector.Version != expectedVersion) return Stale();

            if (await db.Assignments.AnyAsync(item => item.SectorId == id, cancellation) ||
                await db.Enrollments.AnyAsync(item => item.SectorId == id, cancellation) ||
                await db.CalendarDays.AnyAsync(item => item.SectorId == id, cancellation) ||
                await db.EnergyPolicies.AnyAsync(item => item.Scope == "sector" && item.Target == id, cancellation))
            {
                return Conflict("O setor tem vínculos ou histórico. Desmarque Setor ativo e salve para desativá-lo.");
            }

            db.Sectors.Remove(sector);
            writer.Record(context, id, actor, now, "sector.deleted", SectorLabel(sector), "Excluído", asset: false);
            return Results.NoContent();
        });

    private static Task<IResult> SaveSectorAsync(Guid? id, SectorInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidText(input.Name, 120) || !OptionalText(input.Floor, 40) || !ValidColor(input.Color)
            || (id.HasValue && (input.ExpectedVersion is null || input.Active is null)))
        {
            return Task.FromResult(Invalid("Informe um nome, andar opcional e cor hexadecimal. Alterações exigem a versão atual."));
        }
        var cancellation = context.RequestAborted;
        return writer.RunAsync(context, async (actor, now) =>
        {
            var name = input.Name!.Trim();
            var floor = input.Floor?.Trim() ?? "";
            var normalizedName = name.ToUpperInvariant();
            var normalizedFloor = floor.ToUpperInvariant();
            var color = input.Color!.ToUpperInvariant();
            if (await db.Sectors.AnyAsync(sector => sector.NormalizedName == normalizedName &&
                sector.NormalizedFloor == normalizedFloor && sector.Id != id, cancellation))
            {
                return Conflict("Já existe um setor com esse nome e andar.");
            }

            if (id is null)
            {
                var created = new Sector
                {
                    Id = Guid.CreateVersion7(), Name = name, NormalizedName = normalizedName, Floor = floor,
                    NormalizedFloor = normalizedFloor, Color = color, Active = true, Version = Guid.CreateVersion7()
                };
                db.Sectors.Add(created);
                writer.Record(context, created.Id, actor, now, "sector.created", null, SectorLabel(created), asset: false);
                return Results.Created($"/api/v1/sectors/{created.Id}", AssetQueries.SectorView(created));
            }

            var current = await db.Sectors.FindAsync([id.Value], cancellation);
            if (current is null) return Results.NotFound();
            if (current.Version != input.ExpectedVersion) return Stale();

            var previous = SectorLabel(current);
            current.Name = name;
            current.NormalizedName = normalizedName;
            current.Floor = floor;
            current.NormalizedFloor = normalizedFloor;
            current.Color = color;
            current.Active = input.Active!.Value;
            current.Version = Guid.CreateVersion7();
            writer.Record(context, current.Id, actor, now, "sector.updated", previous, SectorLabel(current), asset: false);
            return Results.Ok(AssetQueries.SectorView(current));
        });
    }

    public static Task<IResult> CreateAssetAsync(AssetInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidCode(input.Code) || input.SectorId == Guid.Empty)
        {
            return Task.FromResult(Invalid("Informe o patrimônio no formato PC seguido de seis dígitos e selecione um setor."));
        }
        var cancellation = context.RequestAborted;
        return writer.RunAsync(context, async (actor, now) =>
        {
            if (await db.Assets.AnyAsync(asset => asset.Code == input.Code, cancellation)) return Conflict("Patrimônio já cadastrado.");
            var sector = await db.Sectors.FindAsync([input.SectorId], cancellation);
            if (sector is not { Active: true }) return Conflict("Selecione um setor ativo.");

            var asset = new Asset { Id = Guid.CreateVersion7(), Code = input.Code!, State = "active", Version = Guid.CreateVersion7() };
            db.Assets.Add(asset);
            AddAssignment(db, asset.Id, sector.Id, now);
            writer.Record(context, asset.Id, actor, now, "asset.created", null, SectorLabel(sector));
            return Results.Created($"/api/v1/assets/{asset.Id}", AssetQueries.AssetView(asset));
        });
    }

    public static Task<IResult> TransferAsync(Guid id, TransferInput input, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var asset = await db.Assets.FindAsync([id], cancellation);
            if (asset is null) return Results.NotFound();
            if (asset.Version != input.ExpectedVersion) return Stale();
            if (asset.State is "replaced" or "discarded") return Conflict("O patrimônio está encerrado.");

            var sector = await db.Sectors.FindAsync([input.SectorId], cancellation);
            if (sector is not { Active: true }) return Conflict("Selecione um setor ativo.");
            var link = await db.Assignments.SingleAsync(item => item.AssetId == id && item.EndedAt == null, cancellation);
            if (link.SectorId == sector.Id) return Conflict("O patrimônio já está no setor selecionado.");
            var oldSector = await db.Sectors.FindAsync([link.SectorId], cancellation);
            link.EndedAt = now;
            await db.SaveChangesAsync(cancellation);
            AddAssignment(db, id, sector.Id, now);
            asset.Version = Guid.CreateVersion7();
            writer.Record(context, id, actor, now, "asset.transferred", SectorLabel(oldSector!), SectorLabel(sector));
            return Results.Ok(AssetQueries.AssetView(asset));
        });

    public static Task<IResult> ChangeStateAsync(Guid id, StateInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (input.State is null || (input.State == "replaced") != input.SuccessorId.HasValue || input.SuccessorId == id)
        {
            return Task.FromResult(Invalid("Informe o estado e, para substituição, um patrimônio sucessor distinto."));
        }
        var cancellation = context.RequestAborted;
        return writer.RunAsync(context, async (actor, now) =>
        {
            var asset = await db.Assets.FindAsync([id], cancellation);
            if (asset is null) return Results.NotFound();
            if (asset.Version != input.ExpectedVersion) return Stale();
            if (!CanTransition(asset.State, input.State)) return Conflict("Transição de ciclo de vida indisponível.");
            string? successorCode = null;
            if (input.SuccessorId is { } successorId)
            {
                var successor = await db.Assets.FindAsync([successorId], cancellation);
                if (successor is null || successor.State is "replaced" or "discarded"
                    || await db.Assets.AnyAsync(item => item.SuccessorId == successorId, cancellation))
                {
                    return Conflict("O sucessor precisa existir, estar em uso ou estoque e ainda não substituir outro patrimônio.");
                }
                successorCode = successor.Code;
            }
            var previous = asset.State;
            asset.State = input.State;
            asset.SuccessorId = input.SuccessorId;
            asset.Version = Guid.CreateVersion7();
            if (asset.State is "replaced" or "discarded")
                await AgentModule.RevokeAssetAsync(db, id, now, cancellation);
            writer.Record(context, id, actor, now, "asset.state", previous,
                successorCode is null ? asset.State : $"{asset.State} · {successorCode}");
            return Results.Ok(AssetQueries.AssetView(asset));
        });
    }

    public static Task<IResult> ObserveAsync(Guid id, InventoryInput input, HttpContext context, AssetData db, AssetWriter writer) =>
        writer.RunAsync(context, (actor, now) => RecordObservationAsync(id, input, context, db, writer, actor, now));

    public static async Task<IResult> RecordObservationAsync(Guid id, InventoryInput input, HttpContext context,
        AssetData db, AssetWriter writer, Guid actor, DateTimeOffset now, Guid? installationId = null)
    {
        if (!ValidObservation(input, now)) return Invalid("Confira hostname, data, interfaces e endereços observados.");
        var cancellation = context.RequestAborted;
        var asset = await db.Assets.Include(item => item.Current).SingleOrDefaultAsync(item => item.Id == id, cancellation);
        if (asset is null) return Results.NotFound();

        var interfaces = input.Interfaces!.Select(item => Normalize(item!)).ToArray();
        var payload = JsonSerializer.Serialize(new InventoryPayload(input.Model?.Trim(), input.Manufacturer?.Trim(),
            input.Serial?.Trim(), input.HardwareUuid, input.OperatingSystem?.Trim(), input.User?.Trim(), interfaces));
        var addresses = interfaces.SelectMany(item => item.Addresses!).Select(value => IPAddress.Parse(value!)).Distinct().ToArray();
        var observed = input.ObservedAt.ToUniversalTime();
        observed = observed.AddTicks(-(observed.Ticks % 10));
        var hostname = input.Hostname!.Trim().ToUpperInvariant();
        var previous = await db.Observations.FindAsync([input.Id], cancellation);
        if (previous is not null)
        {
            var same = previous.AssetId == id && previous.InstallationId == installationId
                && previous.ObservedAt == observed && previous.Hostname == hostname
                && JsonElement.DeepEquals(JsonSerializer.SerializeToElement(JsonSerializer.Deserialize<InventoryPayload>(previous.Payload)),
                    JsonSerializer.Deserialize<JsonElement>(payload));
            return same ? Results.Ok(new { previous.Id }) : Conflict("Identificador de observação já usado com outros dados.");
        }
        if (asset.State is "replaced" or "discarded") return Conflict("O patrimônio está encerrado.");

        var observation = new Observation
        {
            Id = input.Id, AssetId = id, Hostname = hostname, PrimaryAddress = addresses.FirstOrDefault(),
            ObservedAt = observed, ReceivedAt = now, Payload = payload, ActorId = actor, InstallationId = installationId
        };
        db.Observations.Add(observation);
        db.Addresses.AddRange(addresses.Select(address => new ObservedAddress { ObservationId = input.Id, Address = address.ToString() }));
        if (asset.Current is null || observed > asset.Current.ObservedAt)
        {
            asset.Current = observation;
            await IpamProjection.SyncObservationAsync(db, observation, now, cancellation);
        }
        writer.Record(context, id, actor, now, "inventory.observed", null, observation.Id.ToString());
        return Results.Created($"/api/v1/assets/{id}/observations/{input.Id}", new { input.Id });
    }

    private static InterfaceInput Normalize(InterfaceInput item) => item with
    {
        Name = item.Name!.Trim(), Mac = item.Mac?.ToUpperInvariant(),
        Addresses = item.Addresses!.Select(value => IPAddress.Parse(value!).ToString()).ToArray(),
        Dns = item.Dns!.Select(value => IPAddress.Parse(value!).ToString()).ToArray(),
        Gateway = item.Gateway is null ? null : IPAddress.Parse(item.Gateway).ToString()
    };

    private static IResult Stale() => Conflict("O registro mudou. Recarregue antes de tentar novamente.");

    private static string SectorLabel(Sector sector) =>
        JsonSerializer.Serialize(new { sector.Id, sector.Name, sector.Floor, sector.Color, sector.Active });

    private static void AddAssignment(AssetData db, Guid assetId, Guid sectorId, DateTimeOffset now) =>
        db.Assignments.Add(new SectorAssignment
        {
            Id = Guid.CreateVersion7(), AssetId = assetId, SectorId = sectorId, StartedAt = now
        });
}
