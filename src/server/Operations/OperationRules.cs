using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Sentinela.Contracts;
using Sentinela.Server.Assets;
using Sentinela.Server.Ipam;

namespace Sentinela.Server.Operations;

internal sealed record RequestOperation(string? Kind, string? Reason, bool Simulate, NetworkIntent? Network);
internal sealed record ReviewOperation(string? Note);

internal static class OperationRules
{
    public static NetworkIntent? Intent(DeviceOperation item) => item.NetworkJson is null
        ? null : JsonSerializer.Deserialize<NetworkIntent>(item.NetworkJson);

    public static string State(DeviceOperation item, DateTimeOffset now)
    {
        if (item.FinishedAt is not null) return item.State;
        if (item.State == "requested" && item.ExpiresAt <= now) return "expired";
        if (item.VerifyBy <= now) return "unknown";
        return item.State;
    }

    public static async Task<(string? Error, Guid? Reservation)> CheckNetworkAsync(AssetData db, Asset asset,
        NetworkIntent intent, CancellationToken cancellation)
    {
        if (!AssetInputRules.ValidText(intent.InterfaceName, 100) || !AssetInputRules.ValidText(intent.Mac, 17) ||
            intent.Mode is not ("dhcp" or "static" or "dns") || intent.DnsMode is not ("keep" or "automatic" or "manual") ||
            (intent.DnsMode == "manual" ? intent.Dns is not { Length: >= 1 and <= 4 } || !intent.Dns.All(UsableIPv4)
                || intent.Dns.Distinct().Count() != intent.Dns.Length : intent.Dns is { Length: > 0 }))
            return ("Confira interface, MAC, modo de rede e servidores DNS IPv4.", null);

        var observed = asset.CurrentObservationId is { } observationId
            ? await db.Observations.FindAsync([observationId], cancellation) : null;
        var key = intent.InterfaceName!.Trim().ToUpperInvariant();
        var adapter = observed is null ? null : JsonSerializer.Deserialize<InventoryPayload>(observed.Payload)!.Interfaces
            .FirstOrDefault(item => item.Name?.Trim().ToUpperInvariant() == key &&
                string.Equals(item.Mac, intent.Mac, StringComparison.OrdinalIgnoreCase));
        if (adapter is null) return ("A interface e o MAC precisam corresponder ao inventário atual.", null);
        var binding = await db.InterfaceBindings.FindAsync([asset.Id, key], cancellation);
        if (binding is null) return ("Vincule a interface a um contexto no IPAM.", null);

        if (intent.Mode != "static")
            return intent.Address is null && intent.Prefix is null && intent.Gateway is null &&
                (intent.Mode != "dns" || intent.DnsMode != "keep")
                ? (null, null) : ("Use apenas os parâmetros do modo selecionado.", null);

        if (!UsableIPv4(intent.Address) || intent.Prefix is not (>= 1 and <= 30) || !UsableIPv4(intent.Gateway))
            return ("Informe IP, prefixo IPv4 de 1 a 30 e gateway válido.", null);
        var range = await IpamModule.FindRangeAsync(db, binding.ContextId, intent.Address!, cancellation);
        if (range is null || IPNetwork.Parse(range.Cidr).PrefixLength != intent.Prefix ||
            !IPNetwork.Parse(range.Cidr).Contains(IPAddress.Parse(intent.Gateway!)) ||
            IpamRules.Special(range, intent.Address!) || IpamRules.Special(range, intent.Gateway!) ||
            intent.Address == intent.Gateway)
            return ("O endereço e gateway precisam ser válidos na sub-rede cadastrada.", null);

        var reservation = await db.AddressReservations.SingleOrDefaultAsync(item => item.ContextId == binding.ContextId &&
            item.Address == intent.Address && item.ReleasedAt == null && item.AssetId == asset.Id, cancellation);
        if (reservation is null || await db.IpIncidents.AnyAsync(item => item.ContextId == binding.ContextId &&
            item.Address == intent.Address && item.ResolvedAt == null, cancellation))
            return ("O IP fixo exige reserva para este patrimônio e ausência de conflito.", null);
        return (null, reservation.Id);
    }

    public static Task<bool> HostnameInUseAsync(AssetData db, Asset asset, CancellationToken cancellation) =>
        db.Assets.AnyAsync(other => other.Id != asset.Id && other.State != "discarded" && other.State != "replaced" &&
            other.Current != null && other.Current.Hostname == asset.Code, cancellation);

    private static bool UsableIPv4(string? input) =>
        AssetInputRules.TryAddress(input, out var ip) && ip!.AddressFamily == AddressFamily.InterNetwork
        && !IPAddress.IsLoopback(ip) && ip.GetAddressBytes()[0] is > 0 and < 224
        && !ip.ToString().StartsWith("169.254.", StringComparison.Ordinal);
}
