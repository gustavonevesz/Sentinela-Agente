namespace Sentinela.Server.Energy;

internal sealed record CategoryInput(Guid? Id, string? Name, decimal Watts, Guid? ExpectedVersion);
internal sealed record ProfileInput(string? Classification, Guid? CategoryId, string? Baseline, string? Note, Guid? ExpectedVersion);
internal sealed record PolicyInput(string? Scope, Guid? Target, string? Mode, bool Enabled, TimeOnly? Cutoff,
    int[]? Days, int NoticeMinutes, int BaselineMinutes, decimal Tariff, Guid? ExpectedVersion);
internal sealed record CalendarInput(DateOnly Date, Guid? SectorId, bool Closed, string? Reason, Guid? ExpectedVersion);
internal sealed record ExceptionInput(Guid AssetId, DateOnly Date, string? Kind, int? DelayMinutes, string? Reason, Guid? ExpectedVersion);
internal sealed record RunInput(Guid Id, DateOnly Date, string? Mode, bool AssumeRunningAndClear);

internal static class EnergyRules
{
    public const string Zone = "America/Sao_Paulo";
    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById(Zone);

    public static bool ValidDate(DateOnly date) => date.Year is >= 2000 and <= 2100;
    public static bool Mode(string? mode) => mode is "simulation" or "evaluation";
    public static DateOnly Today(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, TimeZone).DateTime);

    public static DateTimeOffset? Utc(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (TimeZone.IsInvalidTime(local) || TimeZone.IsAmbiguousTime(local)) return null;
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, TimeZone));
    }
}
