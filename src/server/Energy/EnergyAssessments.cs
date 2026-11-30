using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Assets;
using static Sentinela.Server.Identity.IdentityModule;

namespace Sentinela.Server.Energy;

internal static class EnergyAssessments
{
    public static Task<IResult> RunAsync(RunInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (input.Id == Guid.Empty || !EnergyRules.ValidDate(input.Date) || !EnergyRules.Mode(input.Mode) ||
            (input.Mode == "evaluation" && input.AssumeRunningAndClear))
            return Task.FromResult(Invalid("Informe data e modalidade. Premissas hipotéticas são exclusivas da simulação."));

        return writer.RunAsync(context, async (actor, now) =>
        {
            var cancellation = context.RequestAborted;
            var previous = await db.EnergyRuns.FindAsync([input.Id], cancellation);
            if (previous is not null)
            {
                return previous.ActorId == actor && previous.Date == input.Date && previous.Mode == input.Mode &&
                    previous.AssumeRunningAndClear == input.AssumeRunningAndClear
                    ? Results.Ok(previous) : Conflict("Identificador já usado em outra avaliação.");
            }

            var run = new EnergyRun { Id = input.Id, Date = input.Date, Mode = input.Mode!,
                AssumeRunningAndClear = input.AssumeRunningAndClear, CreatedAt = now, ActorId = actor };
            var policies = await db.EnergyPolicies.AsNoTracking().ToDictionaryAsync(item => new { item.Scope, item.Target }, cancellation);
            var profiles = await db.EnergyProfiles.AsNoTracking().ToDictionaryAsync(item => item.AssetId, cancellation);
            var categories = await db.EnergyCategories.AsNoTracking().ToDictionaryAsync(item => item.Id, cancellation);
            var closures = await db.CalendarDays.AsNoTracking().Where(item => item.Date == input.Date && item.Closed)
                .ToDictionaryAsync(item => item.ScopeKey, cancellation);
            var exceptions = await db.EnergyExceptions.AsNoTracking().Where(item => item.Date == input.Date && item.Kind != "none")
                .ToDictionaryAsync(item => item.AssetId, cancellation);
            var assets = await (from asset in db.Assets.AsNoTracking()
                                join link in db.Assignments on asset.Id equals link.AssetId
                                join sector in db.Sectors on link.SectorId equals sector.Id
                                where link.EndedAt == null
                                select new Candidate(asset.Id, asset.Code, asset.State, sector.Id, sector.Name,
                                    sector.Floor, sector.Active)).ToListAsync(cancellation);
            var contacts = await (from installation in db.Installations.AsNoTracking()
                                  join heartbeat in db.Pulses on installation.Id equals heartbeat.InstallationId
                                  where installation.RevokedAt == null
                                  select new { installation.AssetId, heartbeat.LastSeenAt })
                .ToDictionaryAsync(item => item.AssetId, item => item.LastSeenAt, cancellation);
            db.EnergyRuns.Add(run);
            foreach (var asset in assets)
            {
                var policy = policies.GetValueOrDefault(new { Scope = "asset", Target = asset.Id })
                    ?? policies.GetValueOrDefault(new { Scope = "sector", Target = asset.SectorId })
                    ?? policies.GetValueOrDefault(new { Scope = "global", Target = Guid.Empty });
                var profile = profiles.GetValueOrDefault(asset.Id);
                var category = profile?.CategoryId is { } categoryId ? categories.GetValueOrDefault(categoryId) : null;
                var closure = closures.GetValueOrDefault(Guid.Empty) ?? closures.GetValueOrDefault(asset.SectorId);
                var contact = contacts.TryGetValue(asset.Id, out var timestamp) ? timestamp : (DateTimeOffset?)null;
                db.EnergyDecisions.Add(Decide(run, asset, profile, category, policy, closure,
                    exceptions.GetValueOrDefault(asset.Id), contact));
            }
            writer.Record(context, run.Id, actor, now, "energy.run", null, $"{run.Mode} · {run.Date:yyyy-MM-dd}", asset: false);
            return Results.Json(run, statusCode: 201);
        });
    }

    private static EnergyDecision Decide(EnergyRun run, Candidate asset, EnergyProfile? profile, EnergyCategory? category,
        EnergyPolicy? policy, CalendarDay? closure, EnergyException? exception, DateTimeOffset? lastSeen)
    {
        var classification = profile?.Classification ?? "unclassified";
        var baseline = profile?.Baseline ?? "unknown";
        var scheduled = policy is null ? null : EnergyRules.Utc(run.Date, policy.Cutoff);
        var verdict = Evaluate(run, asset, classification, baseline, policy, scheduled, closure, exception, lastSeen);
        var minutes = verdict.Status == "planned" && baseline == "would-stay-on" ? policy?.BaselineMinutes ?? 0 : 0;
        var kwh = decimal.Round((category?.Watts ?? 0m) * minutes / 60m / 1000m, 8);
        return new EnergyDecision
        {
            RunId = run.Id, AssetId = asset.Id, Code = asset.Code,
            Sector = asset.Floor.Length == 0 ? asset.Sector : $"{asset.Sector} · {asset.Floor}",
            Classification = classification, Baseline = baseline,
            Status = verdict.Status, Reason = verdict.Reason,
            PolicyId = policy?.Id, PolicyVersion = policy?.Version, Scope = policy?.Scope,
            ScheduledAt = scheduled, NoticeAt = scheduled?.AddMinutes(-(policy?.NoticeMinutes ?? 0)),
            DeferredUntil = verdict.Status == "deferred" ? scheduled?.AddMinutes(exception!.DelayMinutes!.Value) : null,
            LastSeenAt = lastSeen, Watts = category?.Watts, Tariff = policy?.Tariff, AvoidedMinutes = minutes,
            EnergyKwh = kwh, Savings = decimal.Round(kwh * (policy?.Tariff ?? 0m), 8)
        };
    }

    private static (string Status, string Reason) Evaluate(EnergyRun run, Candidate asset, string classification, string baseline,
        EnergyPolicy? policy, DateTimeOffset? scheduled, CalendarDay? closure, EnergyException? exception, DateTimeOffset? lastSeen)
    {
        if (classification != "standard") return ("excluded", $"classification:{classification}");
        if (asset.State != "active" || !asset.SectorActive) return ("excluded", "inactive-or-maintenance");
        if (policy is null) return ("blocked", "policy-absent");
        if (!policy.Enabled) return ("blocked", "policy-disabled");
        if (run.Mode == "evaluation" && policy.Mode != "evaluation") return ("blocked", "evaluation-disabled");
        if (closure is not null) return ("blocked", $"calendar:{closure.Reason}");
        if ((policy.Days & (1 << (int)run.Date.DayOfWeek)) == 0) return ("blocked", "day-not-scheduled");
        if (scheduled is null) return ("blocked", "local-time-unavailable");
        if (exception is { Kind: "defer" }) return ("deferred", $"defer:{exception.Reason}");
        if (exception is not null) return ("blocked", $"{exception.Kind}:{exception.Reason}");
        if (baseline == "normally-off") return ("blocked", "normally-off");
        if (run.Mode == "simulation")
            return !run.AssumeRunningAndClear ? ("unknown", "scenario-unavailable")
                : ("planned", baseline == "would-stay-on" ? "simulated-eligible" : "baseline-unavailable");

        if (run.CreatedAt < scheduled || run.CreatedAt > scheduled.Value.AddMinutes(5))
            return ("unknown", "outside-evaluation-window");
        if (!lastSeen.HasValue || lastSeen < scheduled.Value.AddMinutes(-5) || lastSeen > run.CreatedAt)
            return ("unknown", "no-recent-contact");
        return ("unknown", "workload-unverified");
    }

    public static async Task<IResult> ListAsync(int? page, AssetData db, CancellationToken cancellation)
    {
        if ((page ?? 1) is < 1 or > 10_000) return Invalid("Página inválida.");
        var runs = await db.EnergyRuns.AsNoTracking().OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Skip(((page ?? 1) - 1) * 20).Take(21).ToListAsync(cancellation);
        return Results.Ok(new { items = runs.Take(20), hasNext = runs.Count > 20 });
    }

    public static async Task<IResult> DetailAsync(Guid id, int? page, AssetData db, CancellationToken cancellation)
    {
        if ((page ?? 1) is < 1 or > 10_000) return Invalid("Página inválida.");
        var run = await db.EnergyRuns.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellation);
        if (run is null) return Results.NotFound();
        var decisions = db.EnergyDecisions.AsNoTracking().Where(item => item.RunId == id);
        var groups = await decisions.GroupBy(item => item.Status).Select(items => new
        {
            Status = items.Key, Count = items.Count(), Minutes = items.Sum(item => item.AvoidedMinutes),
            Kwh = items.Sum(item => item.EnergyKwh), Savings = items.Sum(item => item.Savings)
        }).ToDictionaryAsync(item => item.Status, cancellation);
        var items = await decisions.OrderBy(item => item.Code).ThenBy(item => item.AssetId)
            .Skip(((page ?? 1) - 1) * 40).Take(41).ToListAsync(cancellation);
        var excluded = groups.GetValueOrDefault("excluded")?.Count ?? 0;
        return Results.Ok(new
        {
            run, timezone = EnergyRules.Zone,
            summary = new
            {
                eligible = groups.Values.Sum(item => item.Count) - excluded,
                excluded, scheduled = groups.GetValueOrDefault("planned")?.Count ?? 0, executed = 0,
                blocked = groups.GetValueOrDefault("blocked")?.Count ?? 0,
                deferred = groups.GetValueOrDefault("deferred")?.Count ?? 0,
                unknown = groups.GetValueOrDefault("unknown")?.Count ?? 0,
                estimatedHours = decimal.Round(groups.Values.Sum(item => (decimal)item.Minutes) / 60m, 2),
                estimatedKwh = decimal.Round(groups.Values.Sum(item => item.Kwh), 4),
                estimatedSavings = decimal.Round(groups.Values.Sum(item => item.Savings), 2), currency = "BRL"
            },
            items = items.Take(40), hasNext = items.Count > 40
        });
    }

    private sealed record Candidate(Guid Id, string Code, string State, Guid SectorId, string Sector,
        string Floor, bool SectorActive);
}
