using System.Net;
using System.Numerics;
using Sentinela.Server.Assets;

namespace Sentinela.Server.Ipam;

internal sealed record CreateContext(string? Name);
internal sealed record CreateRange(string? Cidr, string? First, string? Last, string? Category);
internal sealed record BindInterface(Guid AssetId, string? InterfaceName);
internal sealed record AddEvidence(string? Address, string? Origin, string? Kind, string? Detail, Guid? AssetId, int ValidMinutes);
internal sealed record ReserveAddress(string? Address, string? Reason, Guid? AssetId);
internal sealed record ChangeIncident(string? Status, string? Note);

internal static class IpamRules
{
    public const int PageSize = 128;
    public static BigInteger Number(IPAddress address) => new(address.GetAddressBytes(), true, true);
    public static IPAddress Address(BigInteger value, int bytes)
    {
        var result = new byte[bytes];
        var integer = value.ToByteArray(true, true);
        integer.CopyTo(result, bytes - integer.Length);
        return new IPAddress(result);
    }

    public static bool TryCanonical(string? text, out string canonical)
    {
        canonical = "";
        if (!AssetInputRules.TryAddress(text?.Trim(), out var value)) return false;
        canonical = value!.ToString();
        return true;
    }

    public static bool Contains(NetworkRange range, string address)
    {
        var parsed = IPAddress.Parse(address);
        var first = IPAddress.Parse(range.First);
        var last = IPAddress.Parse(range.Last);
        var value = Number(parsed);
        return parsed.AddressFamily == first.AddressFamily && value >= Number(first) && value <= Number(last);
    }

    public static bool Special(NetworkRange range, string address)
    {
        var ip = IPAddress.Parse(address);
        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || IPAddress.IsLoopback(ip) ||
            ip.IsIPv6Multicast || ip.IsIPv6LinkLocal || ip.Equals(IPAddress.Broadcast)) return true;
        var ipv4 = ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
        var bytes = ip.GetAddressBytes();
        if (ipv4 && (bytes[0] >= 224 || bytes[0] == 169 && bytes[1] == 254)) return true;
        var network = IPNetwork.Parse(range.Cidr);
        if (!ipv4 || network.PrefixLength >= 31) return false;
        var first = Number(network.BaseAddress);
        var end = first + (BigInteger.One << (32 - network.PrefixLength)) - 1;
        return Number(ip) == first || Number(ip) == end;
    }

    public static string Classify(string address, NetworkRange range, IEnumerable<AddressEvidence> evidence,
        AddressReservation? reservation, IpIncident? incident, DateTimeOffset now)
    {
        if (incident is not null) return "conflict";
        if (Special(range, address)) return "special";
        if (reservation is not null) return "reserved";
        var records = evidence.ToArray();
        var active = records.Where(item => item.EndedAt is null && item.ExpiresAt > now).ToArray();
        if (active.Any(item => item.Kind == "occupied")) return "occupied";
        var lastOccupied = records.Where(item => item.Kind == "occupied").Select(item => (DateTimeOffset?)item.SeenAt).Max();
        if (active.Any(item => item.Kind == "available" && (lastOccupied is null || item.SeenAt > lastOccupied))) return "available";
        return active.Any(item => item.Kind is "candidate" or "available") ? "candidate" : "unknown";
    }
}
