using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Reports;

internal sealed class ReportWorker(IServiceScopeFactory scopes, TimeProvider clock, PulseStatus pulse,
    ReportExporter exporter, ReportMail mail, IConfiguration config, ILogger<ReportWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Reports:DispatchEnabled", true)) return;
        var period = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Reports:IntervalSeconds", 45), 2, 600));
        using var timer = new PeriodicTimer(period);
        do
        {
            try
            {
                for (var batch = 0; batch < 2 && await GenerateDueAsync(stoppingToken); batch++) { }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Geração mensal temporariamente indisponível ({ErrorType}).", error.GetType().Name);
            }

            try
            {
                for (var batch = 0; batch < 8; batch++)
                {
                    var work = await ClaimAsync(stoppingToken);
                    if (work is null) break;
                    var outcome = work.Files.Count == 0
                        ? new MailOutcome("failed", null, "Formatos do relatório indisponíveis.")
                        : await mail.SendAsync(work, stoppingToken);
                    await FinishAsync(work, outcome, stoppingToken);
                }
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogWarning("Processamento postal temporariamente indisponível ({ErrorType}).", error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<bool> GenerateDueAsync(CancellationToken cancellation)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AssetData>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await AssetWriter.AcquireAssetLockAsync(db, cancellation);
        var schedule = await db.ReportSchedules.FindAsync([1], cancellation);
        var now = clock.GetUtcNow();
        if (schedule is not { Enabled: true, Primary: not null, NextMonth: { } month }
            || ReportRules.Due(month, schedule.Day, schedule.Time) > now) return false;

        if (!await db.ReportSnapshots.AnyAsync(item => item.ScheduledMonth == month, cancellation))
        {
            var previous = ReportRules.Month(month.AddMonths(-1));
            var report = await ReportModule.PersistAsync(db, pulse, exporter, Guid.CreateVersion7(), previous,
                schedule.Template, schedule.Sections, schedule.Formats, null, month, now, cancellation);
            ReportModule.AddDeliveries(db, report.Id, schedule, now, "Agendamento mensal", automatic: true);
            Record(db, report.Id, now, "reports.monthly-generated", $"{previous.Start:yyyy-MM}");
        }
        schedule.NextMonth = month.AddMonths(1);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return true;
    }

    private async Task<DeliveryPacket?> ClaimAsync(CancellationToken cancellation)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AssetData>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await AssetWriter.AcquireAssetLockAsync(db, cancellation);
        var now = clock.GetUtcNow();
        var stale = now.AddMinutes(-10);
        var abandoned = await db.ReportDeliveries.Where(item => item.State == "processing" && item.LastResultAt < stale)
            .Take(40).ToListAsync(cancellation);
        foreach (var delivery in abandoned)
        {
            var attempt = await db.ReportAttempts.FindAsync([delivery.ActiveAttemptId], cancellation);
            if (attempt is { State: "processing" })
            {
                attempt.State = "unknown";
                attempt.FinishedAt = now;
                attempt.Detail = "Execução interrompida. Confirme a tentativa anterior antes de reenviar.";
            }
            delivery.State = "unknown";
            delivery.LastResultAt = now;
            Record(db, delivery.Id, now, "reports.delivery-unknown", "Interrupção durante o envio");
        }

        var item = await db.ReportDeliveries.Where(candidate => candidate.State == "pending")
            .OrderBy(candidate => candidate.RequestedAt).ThenBy(candidate => candidate.Id).FirstOrDefaultAsync(cancellation);
        if (item is null)
        {
            await db.SaveChangesAsync(cancellation);
            await transaction.CommitAsync(cancellation);
            return null;
        }

        var attemptId = Guid.CreateVersion7();
        item.State = "processing";
        item.ActiveAttemptId = attemptId;
        item.LastResultAt = now;
        item.AttemptCount++;
        db.ReportAttempts.Add(new ReportAttempt { Id = attemptId, DeliveryId = item.Id, Number = item.AttemptCount,
            StartedAt = now, State = "processing", RequestNote = item.RequestNote });
        var report = await db.ReportSnapshots.AsNoTracking().Where(candidate => candidate.Id == item.ReportId)
            .Select(candidate => new { candidate.Start, candidate.End, candidate.Formats }).SingleAsync(cancellation);
        var attachments = await db.ReportFiles.AsNoTracking().Where(file => file.ReportId == item.ReportId)
            .OrderBy(file => file.Format).ToListAsync(cancellation);
        if (!attachments.Select(file => file.Format).SequenceEqual(report.Formats.Order())) attachments.Clear();
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return new DeliveryPacket(attemptId, item.Id, item.Recipient, report.Start, report.End, attachments);
    }

    private async Task FinishAsync(DeliveryPacket work, MailOutcome outcome, CancellationToken cancellation)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AssetData>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        await AssetWriter.AcquireAssetLockAsync(db, cancellation);
        var delivery = await db.ReportDeliveries.FindAsync([work.DeliveryId], cancellation);
        var attempt = await db.ReportAttempts.FindAsync([work.AttemptId], cancellation);
        if (delivery is not { State: "processing" } || delivery.ActiveAttemptId != work.AttemptId || attempt is not { State: "processing" })
            return;
        var now = clock.GetUtcNow();
        delivery.State = outcome.State;
        delivery.LastResultAt = now;
        attempt.State = outcome.State;
        attempt.ProviderMessageId = outcome.MessageId;
        attempt.FinishedAt = now;
        attempt.Detail = outcome.Detail;
        Record(db, delivery.Id, now, "reports.delivery-result", outcome.State);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
    }

    private static void Record(AssetData db, Guid id, DateTimeOffset now, string action, string result) =>
        db.Audit.Add(new AssetAudit
        {
            Id = Guid.CreateVersion7(), SubjectId = id, ActorId = Guid.Empty, OccurredAt = now,
            Action = action, After = result, CorrelationId = $"reports-{id:N}"
        });
}
