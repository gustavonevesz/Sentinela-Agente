using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Server.Assets;
using Sentinela.Server.Identity;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;
using static Sentinela.Server.Assets.AssetInputRules;

namespace Sentinela.Server.Energy;

internal static class EnergyModule
{
    public static void MapEnergy(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/energy").RequireAuthorization(AssetRead).AddEndpointFilter<IdentityRequestFilter>();
        api.MapGet("/configuration", ConfigurationAsync);
        api.MapGet("/profiles/{id:guid}", ProfileAsync);
        api.MapGet("/runs", EnergyAssessments.ListAsync);
        api.MapGet("/runs/{id:guid}", EnergyAssessments.DetailAsync);
        var writes = api.MapGroup("").RequireAuthorization(AssetManage).RequireRateLimiting("energy-write");
        writes.MapPut("/categories", CategoryAsync);
        writes.MapPut("/profiles/{id:guid}", SaveProfileAsync);
        writes.MapPut("/policies", PolicyAsync);
        writes.MapPut("/calendar", CalendarAsync);
        writes.MapPut("/exceptions", ExceptionAsync);
        writes.MapPost("/runs", EnergyAssessments.RunAsync);
    }

    private static async Task<IResult> ConfigurationAsync(DateOnly? date, AssetData db,
        TimeProvider clock, CancellationToken cancellation)
    {
        var selected = date ?? EnergyRules.Today(clock.GetUtcNow());
        if (!EnergyRules.ValidDate(selected)) return Invalid("Data inválida.");
        return Results.Ok(new
        {
            timezone = EnergyRules.Zone,
            defaultCutoff = "22:00",
            date = selected,
            policies = await db.EnergyPolicies.AsNoTracking().OrderBy(item => item.Scope).ThenBy(item => item.Target).ToListAsync(cancellation),
            categories = await db.EnergyCategories.AsNoTracking().OrderBy(item => item.Key).ToListAsync(cancellation),
            calendar = await db.CalendarDays.AsNoTracking().Where(item => item.Date == selected).ToListAsync(cancellation),
            exceptions = await db.EnergyExceptions.AsNoTracking().Where(item => item.Date == selected)
                .OrderBy(item => item.AssetId).ToListAsync(cancellation)
        });
    }

    private static async Task<IResult> ProfileAsync(Guid id, AssetData db, CancellationToken cancellation)
    {
        if (!await db.Assets.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
        var profile = await db.EnergyProfiles.FindAsync([id], cancellation);
        return Results.Ok(profile is null ? new { classification = "unclassified", baseline = "unknown" } : (object)profile);
    }

    private static Task<IResult> CategoryAsync(CategoryInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!ValidText(input.Name, 100) || input.Watts is < 0.01m or > 10_000m)
            return Task.FromResult(Invalid("Informe o nome e a potência estimada em watts."));
        var name = input.Name!.Trim();
        var key = name.ToUpperInvariant();
        var watts = decimal.Round(input.Watts, 2);
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (await db.EnergyCategories.AnyAsync(item => item.Key == key && item.Id != input.Id, cancellation))
                return Conflict("Já existe uma categoria com esse nome.");
            var current = input.Id is { } id ? await db.EnergyCategories.FindAsync([id], cancellation) : null;
            if (input.Id is not null && current is null) return Results.NotFound();
            if (!VersionMatches(current?.Version, input.ExpectedVersion)) return Stale();
            var before = current is null ? null : $"{current.Name} · {current.Watts} W";
            if (current is null)
            {
                current = new EnergyCategory { Id = Guid.CreateVersion7(), Name = name, Key = key };
                db.EnergyCategories.Add(current);
            }
            current.Name = name;
            current.Key = key;
            current.Watts = watts;
            current.Version = Guid.CreateVersion7();
            writer.Record(context, current.Id, actor, now, "energy.category", before, $"{name} · {watts} W", asset: false);
            return Results.Ok(current);
        });
    }

    private static Task<IResult> SaveProfileAsync(Guid id, ProfileInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (input.Classification is not ("standard" or "critical" or "medical" or "server" or "essential" or "unclassified") ||
            input.Baseline is not ("would-stay-on" or "normally-off" or "unknown") || !ValidText(input.Note, 350) ||
            (input.Classification == "standard") != input.CategoryId.HasValue)
            return Task.FromResult(Invalid("Informe a classificação, a premissa de funcionamento e a justificativa. Equipamentos comuns exigem categoria."));

        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (!await db.Assets.AnyAsync(item => item.Id == id, cancellation)) return Results.NotFound();
            if (input.CategoryId is { } category && !await db.EnergyCategories.AnyAsync(item => item.Id == category, cancellation))
                return Conflict("Categoria indisponível.");
            var current = await db.EnergyProfiles.FindAsync([id], cancellation);
            if (!VersionMatches(current?.Version, input.ExpectedVersion)) return Stale();
            var before = current is null ? null : $"{current.Classification} · {current.Baseline}";
            if (current is null)
            {
                current = new EnergyProfile { AssetId = id, Classification = input.Classification!, Baseline = input.Baseline!, Note = "" };
                db.EnergyProfiles.Add(current);
            }
            current.Classification = input.Classification!;
            current.CategoryId = input.CategoryId;
            current.Baseline = input.Baseline!;
            current.Note = input.Note!.Trim();
            current.Version = Guid.CreateVersion7();
            writer.Record(context, id, actor, now, "energy.profile", before,
                $"{current.Classification} · {current.Baseline} · {current.Note}");
            return Results.Ok(current);
        });
    }

    private static Task<IResult> PolicyAsync(PolicyInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (input.Scope is not ("global" or "sector" or "asset") ||
            (input.Scope == "global" ? input.Target is not null : input.Target is null || input.Target == Guid.Empty) ||
            !EnergyRules.Mode(input.Mode) || input.Cutoff is null || input.Cutoff.Value.Second != 0 ||
            input.Days is not { Length: >= 1 and <= 7 } || input.Days.Any(day => day is < 0 or > 6) ||
            input.NoticeMinutes is < 5 or > 120 || input.BaselineMinutes is < 0 or > 1440 || input.Tariff is < 0 or > 1000)
            return Task.FromResult(Invalid("Confira escopo, horário, dias, aviso, duração de referência e tarifa."));

        var target = input.Target ?? Guid.Empty;
        var days = input.Days.Aggregate(0, (mask, day) => mask | (1 << day));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (input.Scope == "asset" && !await db.Assets.AnyAsync(item => item.Id == target, cancellation) ||
                input.Scope == "sector" && !await db.Sectors.AnyAsync(item => item.Id == target, cancellation)) return Results.NotFound();
            var current = await db.EnergyPolicies.SingleOrDefaultAsync(item => item.Scope == input.Scope &&
                item.Target == target, cancellation);
            if (!VersionMatches(current?.Version, input.ExpectedVersion)) return Stale();
            var before = current is null ? null : PolicyLabel(current);
            if (current is null)
            {
                current = new EnergyPolicy { Id = Guid.CreateVersion7(), Scope = input.Scope!, Target = target, Mode = input.Mode! };
                db.EnergyPolicies.Add(current);
            }
            current.Mode = input.Mode!;
            current.Enabled = input.Enabled;
            current.Cutoff = new TimeOnly(input.Cutoff!.Value.Hour, input.Cutoff.Value.Minute);
            current.Days = days;
            current.NoticeMinutes = input.NoticeMinutes;
            current.BaselineMinutes = input.BaselineMinutes;
            current.Tariff = decimal.Round(input.Tariff, 4);
            current.Version = Guid.CreateVersion7();
            writer.Record(context, current.Id, actor, now, "energy.policy", before, PolicyLabel(current), asset: false);
            return Results.Ok(current);
        });
    }

    private static Task<IResult> CalendarAsync(CalendarInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!EnergyRules.ValidDate(input.Date) || !ValidText(input.Reason, 350) || input.SectorId == Guid.Empty)
            return Task.FromResult(Invalid("Informe a data e o motivo do calendário."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (input.SectorId is { } sector && !await db.Sectors.AnyAsync(item => item.Id == sector, cancellation)) return Results.NotFound();
            var key = input.SectorId ?? Guid.Empty;
            var current = await db.CalendarDays.FindAsync([input.Date, key], cancellation);
            if (!VersionMatches(current?.Version, input.ExpectedVersion)) return Stale();
            var before = current is null ? null : $"{current.Closed} · {current.Reason}";
            if (current is null)
            {
                current = new CalendarDay { Date = input.Date, ScopeKey = key, SectorId = input.SectorId, Reason = "" };
                db.CalendarDays.Add(current);
            }
            current.Closed = input.Closed;
            current.Reason = input.Reason!.Trim();
            current.Version = Guid.CreateVersion7();
            writer.Record(context, key, actor, now, "calendar.energy", before,
                $"{input.Date:yyyy-MM-dd} · {current.Closed} · {current.Reason}", asset: false);
            return Results.Ok(current);
        });
    }

    private static Task<IResult> ExceptionAsync(ExceptionInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!EnergyRules.ValidDate(input.Date) || !ValidText(input.Reason, 350) ||
            input.Kind is not ("exclude" or "defer" or "essential-work" or "unsaved-work" or "none") ||
            (input.Kind == "defer" ? input.DelayMinutes is not (>= 5 and <= 720) : input.DelayMinutes is not null))
            return Task.FromResult(Invalid("Informe data, exceção e motivo. Adiamento exige de 5 a 720 minutos."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            if (!await db.Assets.AnyAsync(item => item.Id == input.AssetId, cancellation)) return Results.NotFound();
            var current = await db.EnergyExceptions.FindAsync([input.AssetId, input.Date], cancellation);
            if (!VersionMatches(current?.Version, input.ExpectedVersion)) return Stale();
            var before = current is null ? null : $"{current.Kind} · {current.Reason}";
            if (current is null)
            {
                current = new EnergyException { AssetId = input.AssetId, Date = input.Date, Kind = input.Kind!, Reason = "" };
                db.EnergyExceptions.Add(current);
            }
            current.Kind = input.Kind!;
            current.DelayMinutes = input.DelayMinutes;
            current.Reason = input.Reason!.Trim();
            current.Version = Guid.CreateVersion7();
            writer.Record(context, input.AssetId, actor, now, "energy.exception", before,
                $"{input.Date:yyyy-MM-dd} · {current.Kind} · {current.Reason}");
            return Results.Ok(current);
        });
    }

    private static bool VersionMatches(Guid? current, Guid? expected) => current == expected;
    private static IResult Stale() => Conflict("A configuração mudou. Atualize a página antes de salvar.");

    private static string PolicyLabel(EnergyPolicy policy) =>
        $"{policy.Scope} · {policy.Mode} · {policy.Enabled} · {policy.Cutoff:HH:mm} · dias {policy.Days} · aviso {policy.NoticeMinutes} · referência {policy.BaselineMinutes} · tarifa {policy.Tariff}";
}

internal sealed class EnergyReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.EnergyPolicies.AnyAsync(cancellationToken);
        await db.CalendarDays.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
