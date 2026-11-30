using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;
using Sentinela.Server.Energy;
using Sentinela.Server.Identity;
using static Sentinela.Server.Identity.IdentityModule;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Reports;

internal static class ReportModule
{
    public static void MapReports(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1/reports").RequireAuthorization(AssetRead).AddEndpointFilter<IdentityRequestFilter>();
        api.MapPost("/preview", PreviewAsync).RequireRateLimiting("report-work");
        api.MapGet("/runs", ListAsync);
        api.MapPost("/runs", GenerateAsync).RequireAuthorization(AssetManage).RequireRateLimiting("report-work");
        api.MapGet("/runs/{id:guid}", DetailsAsync);
        api.MapGet("/runs/{id:guid}/files/{format}", ExportAsync);

        var admin = api.MapGroup("").RequireAuthorization(AssetManage);
        admin.MapGet("/schedule", ScheduleAsync);
        admin.MapPut("/schedule", SaveScheduleAsync).RequireRateLimiting("report-work");
        admin.MapPost("/runs/{id:guid}/deliveries", QueueAsync).RequireRateLimiting("report-work");
        admin.MapGet("/deliveries", DeliveriesAsync);
        admin.MapGet("/deliveries/{id:guid}", DeliveryAsync);
        admin.MapPost("/deliveries/{id:guid}/resend", ResendAsync).RequireRateLimiting("report-work");
        admin.MapPost("/deliveries/{id:guid}/confirmation", ConfirmAsync).RequireRateLimiting("report-work");
    }

    private static bool TryFilter(ReportFilter? filter, out ReportPeriod? period)
    {
        period = filter is null ? null : ReportRules.Period(filter);
        return period is not null && ReportRules.Template(filter!.Template) && ReportRules.Content(filter.Sections);
    }

    private static async Task<IResult> PreviewAsync(ReportFilter filter, AssetData db, PulseStatus pulse,
        TimeProvider clock, CancellationToken cancellation)
    {
        if (!TryFilter(filter, out var period)) return Invalid("Confira período, modelo e conteúdo.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellation);
        var document = await ReportBuilder.BuildAsync(db, pulse, period!, filter.Template!, filter.Sections!, clock.GetUtcNow(), cancellation);
        await transaction.CommitAsync(cancellation);
        return Results.Ok(document);
    }

    private static Task<IResult> GenerateAsync(GenerateReport input, HttpContext context, AssetData db, AssetWriter writer,
        PulseStatus pulse, ReportExporter exporter)
    {
        if (input.Id == Guid.Empty || !TryFilter(input.Filter, out var period) || !ReportRules.Formats(input.Formats))
            return Task.FromResult(Invalid("Confira período, modelo, conteúdo e formatos."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var sections = CanonicalSections(input.Filter!.Sections!);
            var formats = input.Formats!.Order().ToArray();
            var previous = await db.ReportSnapshots.FindAsync([input.Id], context.RequestAborted);
            if (previous is not null)
            {
                return previous.RequestedBy == actor && previous.Start == period!.Start && previous.End == period.End &&
                    previous.Template == input.Filter.Template && previous.Formats.SequenceEqual(formats) && previous.Sections.SequenceEqual(sections)
                    ? Results.Ok(Info(previous)) : Conflict("Identificador já usado em outro relatório.");
            }
            var report = await PersistAsync(db, pulse, exporter, input.Id, period!, input.Filter.Template!,
                sections, formats, actor, null, now, context.RequestAborted);
            writer.Record(context, report.Id, actor, now, "reports.generated", null, report.Template, asset: false);
            return Results.Json(Info(report), statusCode: 201);
        });
    }

    public static async Task<ReportSnapshot> PersistAsync(AssetData db, PulseStatus pulse, ReportExporter exporter, Guid id,
        ReportPeriod period, string template, string[] sections, string[] formats, Guid? actor, DateOnly? dueMonth,
        DateTimeOffset now, CancellationToken cancellation)
    {
        var document = await ReportBuilder.BuildAsync(db, pulse, period, template, sections, now, cancellation);
        var report = new ReportSnapshot
        {
            Id = id, RequestedBy = actor, Start = period.Start, End = period.End, ScheduledMonth = dueMonth, CreatedAt = now,
            Template = template, Sections = sections, Formats = formats, Document = JsonSerializer.Serialize(document)
        };
        db.ReportSnapshots.Add(report);
        foreach (var format in formats)
            db.ReportFiles.Add(new ReportFile { ReportId = id, Format = format, Bytes = exporter.Render(document, format) });
        return report;
    }

    private static async Task<IResult> ListAsync(int? page, AssetData db, CancellationToken cancellation)
    {
        if (!ValidPage(page)) return Invalid("Página inválida.");
        var rows = await db.ReportSnapshots.AsNoTracking().OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Skip(20 * ((page ?? 1) - 1)).Take(21).Select(item => new
            { item.Id, item.Start, item.End, item.ScheduledMonth, item.CreatedAt, item.Template, item.Formats }).ToListAsync(cancellation);
        return Results.Ok(new { items = rows.Take(20).Select(item => new
            { item.Id, item.Start, through = item.End.AddDays(-1), item.ScheduledMonth, item.CreatedAt, item.Template, item.Formats }),
            hasNext = rows.Count > 20 });
    }

    private static async Task<IResult> DetailsAsync(Guid id, AssetData db, CancellationToken cancellation)
    {
        var report = await db.ReportSnapshots.FindAsync([id], cancellation);
        return report is null ? Results.NotFound() : Results.Ok(new
        {
            report = Info(report), document = JsonSerializer.Deserialize<ReportDocument>(report.Document)
        });
    }

    private static async Task<IResult> ExportAsync(Guid id, string format, AssetData db, HttpContext context, CancellationToken cancellation)
    {
        if (format is not ("pdf" or "xlsx")) return Results.NotFound();
        var bytes = await db.ReportFiles.AsNoTracking().Where(item => item.ReportId == id && item.Format == format)
            .Select(item => item.Bytes).SingleOrDefaultAsync(cancellation);
        if (bytes is null) return Results.NotFound();
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(bytes, ContentType(format), Filename(id, format));
    }

    public static string ContentType(string format) => format == "pdf" ? "application/pdf" :
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public static string Filename(Guid id, string format) => $"sentinela-{id:N}.{format}";

    private static async Task<IResult> ScheduleAsync(AssetData db, CancellationToken cancellation) =>
        Results.Ok(await db.ReportSchedules.FindAsync([1], cancellation) ?? DefaultSchedule());

    private static Task<IResult> SaveScheduleAsync(ScheduleInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        var primary = string.IsNullOrWhiteSpace(input.Primary) ? null : input.Primary.Trim();
        var additional = input.Additional ?? [];
        if (input.Day is < 1 or > 31 || input.Time is null || input.Time.Value.Second != 0 ||
            !ReportRules.Template(input.Template) || !ReportRules.Content(input.Sections) || !ReportRules.Formats(input.Formats) ||
            additional.Length > 20 || additional.Any(item => !ValidEmail(item)) ||
            (primary is not null && !ValidEmail(primary)) || (primary is null && (input.Enabled || additional.Length > 0)))
            return Task.FromResult(Invalid("Confira destinatários, conteúdo, formatos e horário mensal."));

        var recipients = additional.Select(item => item.Trim()).ToArray();
        if (recipients.Distinct(StringComparer.OrdinalIgnoreCase).Count() != recipients.Length ||
            recipients.Any(item => string.Equals(item, primary, StringComparison.OrdinalIgnoreCase)))
            return Task.FromResult(Invalid("Remova endereços duplicados da lista de destinatários."));

        return writer.RunAsync(context, async (actor, now) =>
        {
            var current = await db.ReportSchedules.FindAsync([1], context.RequestAborted);
            var previous = current?.Enabled ?? false;
            if ((current?.Version ?? Guid.Empty) != (input.ExpectedVersion ?? Guid.Empty))
                return Conflict("A agenda mudou. Recarregue a configuração.");
            if (current is null)
            {
                current = DefaultSchedule();
                db.ReportSchedules.Add(current);
            }
            current.Enabled = input.Enabled;
            current.Day = input.Day;
            current.Time = new TimeOnly(input.Time!.Value.Hour, input.Time.Value.Minute);
            current.Primary = primary;
            current.Additional = recipients;
            current.Template = input.Template!;
            current.Sections = CanonicalSections(input.Sections!);
            current.Formats = input.Formats!.Order().ToArray();
            current.Version = Guid.CreateVersion7();
            if (!current.Enabled)
            {
                current.NextMonth = null;
                await db.ReportDeliveries.Where(delivery => delivery.State == "pending" && delivery.Automatic)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.State, "cancelled")
                        .SetProperty(item => item.LastResultAt, now), context.RequestAborted);
            }
            else if (!previous || current.NextMonth is null)
            {
                var month = ReportRules.MonthStart(ReportRules.LocalDate(now));
                current.NextMonth = ReportRules.Due(month, current.Day, current.Time) >= now ? month : month.AddMonths(1);
            }
            writer.Record(context, Guid.Empty, actor, now, "reports.schedule", previous.ToString(), current.Enabled.ToString(), asset: false);
            return Results.Ok(current);
        });
    }

    private static Task<IResult> QueueAsync(Guid id, DeliveryInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!AssetInputRules.ValidText(input.Note, 350)) return Task.FromResult(Invalid("Informe o motivo do envio."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var report = await db.ReportSnapshots.FindAsync([id], context.RequestAborted);
            if (report is null) return Results.NotFound();
            var configuration = await db.ReportSchedules.FindAsync([1], context.RequestAborted);
            if (configuration?.Primary is null) return Conflict("Configure o destinatário principal.");
            if (await db.ReportDeliveries.AnyAsync(item => item.ReportId == id, context.RequestAborted))
                return Results.Accepted();
            AddDeliveries(db, id, configuration, now, input.Note!.Trim());
            writer.Record(context, id, actor, now, "reports.delivery-queued", null, "Envio manual autorizado", asset: false);
            return Results.Accepted();
        });
    }

    public static void AddDeliveries(AssetData db, Guid reportId, ReportSchedule schedule, DateTimeOffset now, string note, bool automatic = false)
    {
        foreach (var (address, main) in new[] { (schedule.Primary!, true) }.Concat(schedule.Additional.Select(item => (item, false))))
            db.ReportDeliveries.Add(new ReportDelivery
            {
                Id = Guid.CreateVersion7(), ReportId = reportId, Recipient = address, NormalizedRecipient = Normalize(address),
                Primary = main, Automatic = automatic, State = "pending", RequestedAt = now, RequestNote = note
            });
    }

    private static async Task<IResult> DeliveriesAsync(int? page, AssetData db, CancellationToken cancellation)
    {
        if (!ValidPage(page)) return Invalid("Página inválida.");
        var results = await (from delivery in db.ReportDeliveries.AsNoTracking()
                             join report in db.ReportSnapshots on delivery.ReportId equals report.Id
                             orderby delivery.RequestedAt descending, delivery.Id
                             select new
                             {
                                 delivery.Id, delivery.ReportId, delivery.Recipient, delivery.Primary, delivery.State,
                                 delivery.AttemptCount, delivery.RequestedAt, delivery.LastResultAt, report.Start, report.End
                             }).Skip(20 * ((page ?? 1) - 1)).Take(21).ToListAsync(cancellation);
        return Results.Ok(new { items = results.Take(20).Select(item => new
        {
            item.Id, item.ReportId, item.Recipient, item.Primary, item.State, item.AttemptCount, item.RequestedAt,
            item.LastResultAt, item.Start, through = item.End.AddDays(-1)
        }), hasNext = results.Count > 20 });
    }

    private static async Task<IResult> DeliveryAsync(Guid id, AssetData db, CancellationToken cancellation)
    {
        var delivery = await db.ReportDeliveries.FindAsync([id], cancellation);
        if (delivery is null) return Results.NotFound();
        var attempts = await db.ReportAttempts.AsNoTracking().Where(item => item.DeliveryId == id)
            .OrderByDescending(item => item.Number).Take(30).ToListAsync(cancellation);
        return Results.Ok(new { delivery, attempts });
    }

    private static Task<IResult> ResendAsync(Guid id, DeliveryInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!AssetInputRules.ValidText(input.Note, 350)) return Task.FromResult(Invalid("Justifique a nova tentativa."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var delivery = await db.ReportDeliveries.FindAsync([id], context.RequestAborted);
            if (delivery is null) return Results.NotFound();
            if (delivery.State is "pending" or "processing" or "cancelled") return Conflict("Envio ainda pendente ou cancelado.");
            if (delivery.State is "unknown" or "accepted" or "delivered" && !input.ConfirmAmbiguous)
                return Conflict("Verifique a tentativa anterior e autorize expressamente o risco de duplicidade.");
            var previous = delivery.State;
            delivery.State = "pending";
            delivery.Automatic = false;
            delivery.RequestNote = input.Note!.Trim();
            delivery.RequestedAt = now;
            delivery.ActiveAttemptId = null;
            writer.Record(context, id, actor, now, "reports.resend", previous, delivery.RequestNote, asset: false);
            return Results.Accepted();
        });
    }

    private static Task<IResult> ConfirmAsync(Guid id, DeliveryEvidenceInput input, HttpContext context, AssetData db, AssetWriter writer)
    {
        if (!AssetInputRules.ValidText(input.Evidence, 350)) return Task.FromResult(Invalid("Informe a evidência de entrega do provedor."));
        return writer.RunAsync(context, async (actor, now) =>
        {
            var delivery = await db.ReportDeliveries.FindAsync([id], context.RequestAborted);
            if (delivery is null) return Results.NotFound();
            if (delivery.State != "accepted" || delivery.ActiveAttemptId is null)
                return Conflict("A entrega precisa ter aceite anterior do provedor.");
            var attempt = await db.ReportAttempts.FindAsync([delivery.ActiveAttemptId.Value], context.RequestAborted);
            if (attempt is not { State: "accepted" }) return Conflict("Tentativa de aceite indisponível.");
            attempt.State = "delivered";
            attempt.DeliveredAt = now;
            attempt.DeliveryEvidence = input.Evidence!.Trim();
            delivery.State = "delivered";
            delivery.LastResultAt = now;
            writer.Record(context, id, actor, now, "reports.delivery-confirmed", "accepted", attempt.DeliveryEvidence, asset: false);
            return Results.NoContent();
        });
    }

    private static ReportSchedule DefaultSchedule() => new()
    {
        Id = 1, Day = 5, Time = new TimeOnly(8, 0), Template = "executive",
        Additional = [], Sections = ReportRules.DefaultSections, Formats = ["pdf"]
    };
    private static string[] CanonicalSections(string[] sections) => ReportRules.Sections.Where(sections.Contains).ToArray();
    private static bool ValidPage(int? page) => (page ?? 1) is >= 1 and <= 10_000;
    private static object Info(ReportSnapshot item) => new
    {
        item.Id, item.Start, through = item.End.AddDays(-1), item.ScheduledMonth, item.CreatedAt, item.Template, item.Formats
    };
}

internal sealed class ReportReadiness(AssetData db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        await db.ReportSnapshots.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
