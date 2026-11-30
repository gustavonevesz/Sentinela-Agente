using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sentinela.Contracts;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;
using Sentinela.Server.Energy;
using Sentinela.Server.Operations;

namespace Sentinela.Server.Reports;

internal static class ReportBuilder
{
    public static async Task<ReportDocument> BuildAsync(AssetData db, PulseStatus pulse, ReportPeriod period,
        string template, string[] sections, DateTimeOffset now, CancellationToken cancellation)
    {
        var since = period.From;
        var until = period.Until;
        var limit = template == "executive" ? 30 : ReportRules.MaxRows;
        var blocks = new List<ReportBlock>();
        var snapshot = sections.Any(item => item is "summary" or "inventory" or "availability")
            ? await AssetsAsync(db, pulse, cancellation) : [];
        var incidentPeriod = db.IpIncidents.AsNoTracking().Where(item => item.OpenedAt >= since && item.OpenedAt < until);
        var events = db.History.AsNoTracking().Where(item => item.OccurredAt >= since && item.OccurredAt < until);
        var verified = db.Operations.AsNoTracking().Where(item => !item.Simulate && item.State == "completed"
            && item.FinishedAt >= since && item.FinishedAt < until);

        foreach (var section in ReportRules.Sections.Where(sections.Contains))
        {
            switch (section)
            {
                case "summary":
                    var opened = await incidentPeriod.CountAsync(cancellation);
                    var resolved = await incidentPeriod.CountAsync(item => item.ResolvedAt < until, cancellation);
                    var pending = await db.IpIncidents.CountAsync(item => item.OpenedAt < until &&
                        (item.ResolvedAt == null || item.ResolvedAt >= until), cancellation);
                    int? resolutionMinutes = resolved == 0 ? null : (int)Math.Round(await incidentPeriod
                        .Where(item => item.ResolvedAt < until)
                        .AverageAsync(item => (item.ResolvedAt!.Value - item.OpenedAt).TotalMinutes, cancellation));
                    blocks.Add(new(section, "Resumo executivo", ["Indicador", "Valor", "Base"],
                    [
                        ["Patrimônios cadastrados", N(snapshot.Count), "Cadastro na geração"],
                        ["Ativos no cadastro", N(snapshot.Count(item => item.State == "active")), "Estado administrativo"],
                        ["Instalações monitoradas", N(snapshot.Count(item => item.Communication != "unmonitored")), "Instalação vigente"],
                        ["Sem comunicação", N(snapshot.Count(item => item.Communication == "offline")), "Sinal atual com cobertura"],
                        ["Cobertura desconhecida", N(snapshot.Count(item => item.Communication == "unknown")), "Evidência insuficiente"],
                        ["Conflitos identificados", N(opened), "Abertos no período"],
                        ["Conflitos resolvidos", N(resolved), "Abertos no período e encerrados até o fim"],
                        ["Conflitos pendentes", N(pending), "Abertos no fechamento do período"],
                        ["Taxa de resolução (%)", opened == 0 ? "—" : N(100m * resolved / opened), "Coorte do período"],
                        ["Tempo médio de resolução (min)", resolutionMinutes.HasValue ? N(resolutionMinutes.Value) : "—", "Coorte resolvida"],
                        ["Novos patrimônios", N(await events.CountAsync(item => item.Action == "asset.created", cancellation)), "Histórico no período"],
                        ["Operações verificadas", N(await verified.CountAsync(cancellation)), "Operações reais concluídas no período"]
                    ], NumericColumns: [1]));
                    break;
                case "inventory":
                    blocks.Add(Block(section, "Inventário na geração", ["Patrimônio", "Setor", "Hostname", "IP principal", "Comunicação", "Último contato"],
                        snapshot.Take(limit + 1).Select(item => new[] { item.Code, item.Sector, item.Hostname, item.Address,
                            Communication(item.Communication), ReportRules.Timestamp(item.Seen) }).ToList(), limit));
                    break;
                case "availability":
                    blocks.Add(Block(section, "Cobertura atual por setor", ["Setor", "Patrimônios", "Online", "Sem contato", "Indeterminado", "Sem agente"],
                        snapshot.GroupBy(item => item.Sector).OrderBy(item => item.Key).Take(limit + 1).Select(group => new[]
                        { group.Key, N(group.Count()), N(group.Count(item => item.Communication == "online")),
                          N(group.Count(item => item.Communication == "offline")), N(group.Count(item => item.Communication == "unknown")),
                          N(group.Count(item => item.Communication == "unmonitored")) }).ToList(), limit, [1, 2, 3, 4, 5]));
                    break;
                case "conflicts":
                    var conflicts = await (from item in db.IpIncidents.AsNoTracking()
                                           join network in db.NetworkContexts on item.ContextId equals network.Id
                                           where item.OpenedAt < until && (item.OpenedAt >= since || item.ResolvedAt == null || item.ResolvedAt >= since)
                                           orderby item.OpenedAt descending, item.Id
                                           select new { item.Address, network.Name, item.OpenedAt, item.ResolvedAt, item.Participants })
                        .Take(limit + 1).ToListAsync(cancellation);
                    blocks.Add(Block(section, "Conflitos no período", ["Contexto", "IP", "Abertura", "Encerramento no período", "Envolvidos"],
                        conflicts.Select(item => new[] { item.Name, item.Address, ReportRules.Timestamp(item.OpenedAt),
                            item.ResolvedAt is { } closed && closed < until ? ReportRules.Timestamp(closed) : "Pendente no fechamento",
                            N(item.Participants.Length) }).ToList(), limit, [4]));
                    blocks.Add(await ConflictTimelineAsync(db, period, cancellation));
                    break;
                case "network":
                case "hostname":
                    blocks.Add(await OperationsAsync(db, verified, section, limit, cancellation));
                    break;
                case "energy":
                    blocks.Add(await EnergyAsync(db, period, limit, cancellation));
                    break;
                case "pending":
                    var operations = await db.Operations.AsNoTracking().Where(item => item.FinishedAt == null)
                        .OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Take(limit + 1).ToListAsync(cancellation);
                    blocks.Add(Block(section, "Operações pendentes na geração", ["Patrimônio", "Ação", "Estado", "Criação"],
                        operations.Select(item => new[] { item.Code, Event(item.Kind), Event(OperationRules.State(item, now)),
                            ReportRules.Timestamp(item.CreatedAt) }).ToList(), limit));
                    break;
                default:
                    blocks.Add(await HistoryAsync(db, events, section, limit, cancellation));
                    break;
            }
        }

        var closedDays = await db.CalendarDays.CountAsync(item => item.Closed && item.Date >= period.Start &&
            item.Date < period.End, cancellation);
        return new ReportDocument(template == "executive" ? "Relatório executivo" : "Relatório técnico",
            period.Start.ToString("yyyy-MM-dd"), period.End.AddDays(-1).ToString("yyyy-MM-dd"), EnergyRules.Zone, now,
            [
                "Inventário e disponibilidade são retratos do momento da geração. A cobertura histórica do Pulse não está disponível.",
                "Operações simuladas ficam fora dos indicadores de execução. Preparação para formatação é um evento de cadastro.",
                "Economia de energia é uma estimativa simulada, com uma execução por dia. Não representa consumo medido.",
                $"Calendário no período: {closedDays} registros de fechamento global ou setorial."
            ], blocks.ToArray());
    }

    private static async Task<ReportBlock> ConflictTimelineAsync(AssetData db, ReportPeriod period, CancellationToken cancellation)
    {
        var daily = period.End.DayNumber - period.Start.DayNumber <= 31;
        var unit = daily ? "day" : "month";
        var counts = await db.Database.SqlQuery<ConflictCount>($"""
            SELECT date_trunc({unit}, "OpenedAt" AT TIME ZONE {EnergyRules.Zone})::date AS "Date",
                   count(*)::integer AS "Count"
            FROM alerts.ip_conflicts
            WHERE "OpenedAt" >= {period.From} AND "OpenedAt" < {period.Until}
            GROUP BY 1
            """).ToDictionaryAsync(item => item.Date, item => item.Count, cancellation);
        var rows = new List<string[]>();
        for (var date = daily ? period.Start : ReportRules.MonthStart(period.Start); date < period.End;
            date = daily ? date.AddDays(1) : date.AddMonths(1))
        {
            rows.Add([date.ToString(daily ? "dd/MM/yyyy" : "MM/yyyy", CultureInfo.InvariantCulture),
                N(counts.GetValueOrDefault(date))]);
        }
        return new("conflict-timeline", "Evolução de conflitos abertos", [daily ? "Dia" : "Mês", "Abertos"],
            rows.ToArray(), NumericColumns: [1]);
    }

    private static async Task<List<AssetRow>> AssetsAsync(AssetData db, PulseStatus pulse, CancellationToken cancellation)
    {
        var records = await (from asset in db.Assets.AsNoTracking()
                             join link in db.Assignments on asset.Id equals link.AssetId
                             join sector in db.Sectors on link.SectorId equals sector.Id
                             where link.EndedAt == null
                             orderby asset.Code
                             select new
                             {
                                 asset.Id, asset.Code, asset.State, sector.Name, sector.Floor,
                                 Hostname = asset.Current == null ? null : asset.Current.Hostname,
                                 Address = asset.Current == null ? null : asset.Current.PrimaryAddress
                             }).ToListAsync(cancellation);
        var agents = await (from installation in db.Installations.AsNoTracking()
                            join heartbeat in db.Pulses on installation.Id equals heartbeat.InstallationId into beats
                            from heartbeat in beats.DefaultIfEmpty()
                            where installation.RevokedAt == null
                            select new { installation.AssetId, installation.Id, Seen = (DateTimeOffset?)heartbeat.LastSeenAt })
            .ToDictionaryAsync(item => item.AssetId, cancellation);
        var coverage = await pulse.HasCoverageAsync(db, cancellation);
        return records.Select(item =>
        {
            var agent = agents.GetValueOrDefault(item.Id);
            return new AssetRow(item.Code, item.Floor.Length == 0 ? item.Name : $"{item.Name} · {item.Floor}", item.State,
                item.Hostname ?? "—", item.Address?.ToString() ?? "—", pulse.Describe(agent?.Id, agent?.Seen, coverage), agent?.Seen);
        }).ToList();
    }

    private static async Task<ReportBlock> OperationsAsync(AssetData db, IQueryable<DeviceOperation> verified,
        string section, int limit, CancellationToken cancellation)
    {
        var kind = section == "network" ? "network" : "hostname";
        var rows = await (from item in verified
                          join receipt in db.OperationReceipts on item.Id equals receipt.OperationId
                          where item.Kind == kind && receipt.State == "completed"
                          orderby item.FinishedAt descending, item.Id
                          select new { item.Code, item.Source, item.FinishedAt, receipt.Evidence })
            .Take(limit + 1).ToListAsync(cancellation);
        return Block(section, kind == "network" ? "Alterações de rede verificadas" : "Padronizações de hostname verificadas",
            ["Patrimônio", "Origem", "Conclusão", "Resultado observado"], rows.Select(item =>
            {
                var evidence = JsonSerializer.Deserialize<OperationReceipt>(item.Evidence);
                var description = evidence?.Observed is { } observed
                    ? $"IPv4 {observed.Address ?? "—"} · {(observed.Dhcp ? "DHCP" : "IP fixo")} · DNS {(observed.DnsAutomatic ? "automático" : string.Join(", ", observed.Dns))}"
                    : evidence?.Hostname ?? "—";
                return new[] { item.Code, item.Source == "enrollment" ? "Cadastro automático" : "Solicitada por TI",
                    ReportRules.Timestamp(item.FinishedAt), description };
            }).ToList(), limit);
    }

    private static async Task<ReportBlock> HistoryAsync(AssetData db, IQueryable<AssetEvent> events,
        string section, int limit, CancellationToken cancellation)
    {
        var filtered = section switch
        {
            "new-assets" => events.Where(item => item.Action == "asset.created"),
            "formatting" => events.Where(item => item.Action == "asset.state" && item.After == "awaiting-format"),
            "reactivations" => events.Where(item => item.Action == "agent.reactivated"),
            "retirements" => events.Where(item => item.Action == "asset.state" &&
                (item.After == "discarded" || item.After.StartsWith("replaced"))),
            _ => events.Where(item => item.Action != "inventory.observed" && item.Action != "agent.pulse-resumed")
        };
        var title = section switch
        {
            "new-assets" => "Novos patrimônios", "formatting" => "Preparações para formatação",
            "reactivations" => "Reativações", "retirements" => "Substituições e descartes", _ => "Histórico operacional"
        };
        var rows = await (from item in filtered
                          join asset in db.Assets on item.AssetId equals asset.Id
                          orderby item.OccurredAt descending, item.Id
                          select new { asset.Code, item.Action, item.OccurredAt, item.After })
            .Take(limit + 1).ToListAsync(cancellation);
        return Block(section, title, ["Patrimônio", "Evento", "Data", "Estado ou origem"], rows.Select(item => new[]
        {
            item.Code, Event(item.Action), ReportRules.Timestamp(item.OccurredAt),
            item.Action == "asset.state" ? Event(item.After) : item.Action == "agent.reactivated" ? "Cadastro autorizado" : "Histórico do Sentinela"
        }).ToList(), limit);
    }

    private static async Task<ReportBlock> EnergyAsync(AssetData db, ReportPeriod period, int limit, CancellationToken cancellation)
    {
        var simulations = await db.EnergyRuns.AsNoTracking().Where(item => item.Mode == "simulation" &&
            item.Date >= period.Start && item.Date < period.End)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .Select(item => new { item.Id, item.Date }).ToListAsync(cancellation);
        var selected = simulations.GroupBy(item => item.Date).Select(group => group.First()).OrderBy(item => item.Date).ToArray();
        var ids = selected.Select(item => item.Id).ToArray();
        var sums = await db.EnergyDecisions.AsNoTracking().Where(item => ids.Contains(item.RunId))
            .GroupBy(item => item.RunId).Select(group => new
            {
                RunId = group.Key, Energy = group.Sum(item => item.EnergyKwh),
                Savings = group.Sum(item => item.Savings), Avoided = group.Sum(item => item.AvoidedMinutes)
            }).ToDictionaryAsync(item => item.RunId, cancellation);
        var rows = selected.Take(limit + 1).Select(item =>
        {
            var total = sums.GetValueOrDefault(item.Id);
            return new[] { item.Date.ToString("dd/MM/yyyy"), N((total?.Avoided ?? 0) / 60m),
                N(total?.Energy ?? 0m), N(total?.Savings ?? 0m) };
        }).ToList();
        return Block("energy", "Estimativas do Sentinela Energy", ["Dia", "Horas estimadas", "kWh estimados", "R$ estimados"], rows, limit, [1, 2, 3]);
    }

    private static ReportBlock Block(string key, string title, string[] columns, List<string[]> rows, int limit, int[]? numeric = null) =>
        new(key, title, columns, rows.Take(limit).ToArray(), rows.Count > limit, numeric);

    private static string Communication(string value) => value switch
    {
        "online" => "Online", "offline" => "Sem comunicação", "unknown" => "Indeterminado", _ => "Sem agente"
    };
    private static string Event(string value) => value switch
    {
        "asset.created" => "Cadastro", "asset.state" => "Ciclo de vida", "asset.transferred" => "Transferência",
        "agent.reactivated" => "Reativação", "agent.revoked" => "Revogação", "operation.requested" => "Solicitação",
        "operation.state" => "Resultado da operação", "network" => "Configuração de rede", "hostname" => "Hostname",
        "inventory" => "Inventário", "awaiting-format" => "Preparação para formatação",
        "discarded" => "Descarte", "requested" => "Solicitada", "executing" => "Em execução",
        "unknown" => "Resultado desconhecido", "expired" => "Prazo expirado", "verifying" => "Verificação",
        "awaiting-restart" => "Aguardando reinicialização", _ when value.StartsWith("replaced") => "Substituição",
        _ => value
    };
    private static string N(decimal value) => decimal.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
    private sealed record AssetRow(string Code, string Sector, string State, string Hostname, string Address,
        string Communication, DateTimeOffset? Seen);
    private sealed record ConflictCount(DateOnly Date, int Count);
}
