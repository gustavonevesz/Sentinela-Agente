using Sentinela.Server.Energy;

namespace Sentinela.Server.Reports;

internal sealed record ReportFilter(string? Period, DateOnly Start, DateOnly? End, string? Template, string[]? Sections);
internal sealed record GenerateReport(Guid Id, ReportFilter? Filter, string[]? Formats);
internal sealed record ScheduleInput(bool Enabled, int Day, TimeOnly? Time, string? Primary, string[]? Additional,
    string? Template, string[]? Sections, string[]? Formats, Guid? ExpectedVersion);
internal sealed record DeliveryInput(string? Note, bool ConfirmAmbiguous = false);
internal sealed record DeliveryEvidenceInput(string? Evidence);
internal sealed record ReportBlock(string Key, string Title, string[] Columns, string[][] Rows, bool Truncated = false,
    int[]? NumericColumns = null);
internal sealed record ReportDocument(string Title, string From, string Through, string Timezone,
    DateTimeOffset GeneratedAt, string[] Notes, ReportBlock[] Blocks);

internal static class ReportRules
{
    public static readonly string[] Sections =
    [
        "summary", "inventory", "conflicts", "network", "hostname", "formatting", "reactivations",
        "new-assets", "retirements", "availability", "energy", "audit", "pending"
    ];
    public static readonly string[] DefaultSections = ["summary", "conflicts", "availability", "energy"];
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(EnergyRules.Zone);
    public const int MaxRows = 500;

    public static bool Template(string? value) => value is "executive" or "technical";
    public static bool Content(string[]? sections) => ValidChoices(sections, Sections);
    public static bool Formats(string[]? formats) => ValidChoices(formats, ["pdf", "xlsx"]);
    private static bool ValidChoices(string[]? inputs, string[] allowed) =>
        inputs is { Length: > 0 } && inputs.Length <= allowed.Length && inputs.Distinct().Count() == inputs.Length &&
        inputs.All(item => allowed.Contains(item));

    public static ReportPeriod? Period(ReportFilter filter)
    {
        if (!EnergyRules.ValidDate(filter.Start)) return null;
        return filter.Period switch
        {
            "monthly" when filter.End is null => Month(MonthStart(filter.Start)),
            "yearly" when filter.End is null => new(new DateOnly(filter.Start.Year, 1, 1), new DateOnly(filter.Start.Year + 1, 1, 1)),
            "custom" when filter.End is { } end && EnergyRules.ValidDate(end) && end >= filter.Start &&
                end.DayNumber - filter.Start.DayNumber <= 366 => new(filter.Start, end.AddDays(1)),
            _ => null
        };
    }
    public static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);
    public static ReportPeriod Month(DateOnly month) => new(month, month.AddMonths(1));
    public static DateOnly LocalDate(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Zone).DateTime);

    public static DateTimeOffset Due(DateOnly month, int day, TimeOnly time) =>
        Boundary(new DateOnly(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month))), time);

    public static DateTimeOffset Boundary(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        while (Zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        var offset = Zone.IsAmbiguousTime(local) ? Zone.GetAmbiguousTimeOffsets(local).Max() : Zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
    public static string Timestamp(DateTimeOffset? stamp) => stamp is { } value
        ? TimeZoneInfo.ConvertTime(value, Zone).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture) : "—";
}

internal sealed record ReportPeriod(DateOnly Start, DateOnly End)
{
    public DateTimeOffset From => ReportRules.Boundary(Start, TimeOnly.MinValue);
    public DateTimeOffset Until => ReportRules.Boundary(End, TimeOnly.MinValue);
}
