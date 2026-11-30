using System.Net;
using System.Text.RegularExpressions;

namespace Sentinela.Server.Assets;

internal sealed record SectorInput(string? Name, string? Floor, string? Color, bool? Active, Guid? ExpectedVersion);
internal sealed record AssetInput(string? Code, Guid SectorId);
internal sealed record TransferInput(Guid SectorId, Guid ExpectedVersion);
internal sealed record StateInput(string? State, Guid? SuccessorId, Guid ExpectedVersion);
internal sealed record InventoryInput(Guid Id, DateTimeOffset ObservedAt, string? Hostname, string? Model,
    string? Manufacturer, string? Serial, Guid? HardwareUuid, string? OperatingSystem, string? User,
    InterfaceInput?[]? Interfaces);
internal sealed record InterfaceInput(string? Name, string? Mac, bool? Dhcp, string?[]? Addresses,
    string? Gateway, string?[]? Dns, bool? Up);
internal sealed record InventoryPayload(string? Model, string? Manufacturer, string? Serial, Guid? HardwareUuid,
    string? OperatingSystem, string? User, InterfaceInput[] Interfaces);
internal sealed record AssetListRow(Guid Id, string Code, string State, Guid SectorId, string Sector,
    string? Hostname, string? Address, DateTimeOffset? ObservedAt)
{
    public bool? HostnameMismatch => Hostname is null ? null : !string.Equals(Hostname, Code, StringComparison.OrdinalIgnoreCase);
}

internal static partial class AssetInputRules
{
    public static bool ValidCode(string? code) => code is not null && Code().IsMatch(code);
    public static bool ValidColor(string? color) => color is not null && Color().IsMatch(color);
    public static bool ValidText(string? value, int limit) => value is not null && value.Trim().Length > 0 &&
        value.Length <= limit && !value.Any(char.IsControl);
    public static bool OptionalText(string? value, int limit) => value is null || ValidText(value, limit);

    public static bool TryAddress(string? value, out IPAddress? address)
    {
        address = null;
        return value is not null && value.Length <= 45 && !value.Contains('%') && IPAddress.TryParse(value, out address)
            && (value.Contains(':') || address.ToString() == value);
    }

    public static bool ValidObservation(InventoryInput input, DateTimeOffset now) =>
        input.Id != Guid.Empty && input.ObservedAt > DateTimeOffset.UnixEpoch && input.ObservedAt <= now.AddMinutes(5)
        && ValidText(input.Hostname, 253) && OptionalText(input.Model, 200) && OptionalText(input.Manufacturer, 200)
        && OptionalText(input.Serial, 150) && OptionalText(input.OperatingSystem, 150) && OptionalText(input.User, 150)
        && input.Interfaces is { Length: <= 32 } && input.Interfaces.All(item =>
            item is not null && ValidText(item.Name, 100) && (item.Mac is null || Mac().IsMatch(item.Mac))
            && item.Addresses is { Length: <= 32 } && item.Addresses.All(value => TryAddress(value, out _))
            && (item.Gateway is null || TryAddress(item.Gateway, out _))
            && item.Dns is { Length: <= 16 } && item.Dns.All(value => TryAddress(value, out _)));

    public static bool CanTransition(string from, string to) => from switch
    {
        "active" => to is "maintenance" or "awaiting-format" or "stock" or "replaced" or "discarded",
        "maintenance" => to is "active" or "awaiting-format" or "stock" or "replaced" or "discarded",
        "awaiting-format" => to is "maintenance" or "awaiting-reactivation" or "discarded",
        "awaiting-reactivation" => to is "active" or "maintenance" or "stock" or "replaced" or "discarded",
        "stock" => to is "active" or "maintenance" or "awaiting-format" or "replaced" or "discarded",
        _ => false
    };

    [GeneratedRegex(@"\APC[0-9]{6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Code();

    [GeneratedRegex(@"\A#[0-9A-Fa-f]{6}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Color();

    [GeneratedRegex(@"\A(?:[0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Mac();
}
