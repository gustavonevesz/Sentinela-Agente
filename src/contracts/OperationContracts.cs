namespace Sentinela.Contracts;

public sealed record NetworkIntent(string? InterfaceName, string? Mac, string? Mode, string? Address, int? Prefix,
    string? Gateway, string? DnsMode, string[]? Dns);
public sealed record NetworkState(bool Dhcp, string? Address, int? Prefix, string? Gateway, bool DnsAutomatic, string[] Dns,
    ushort? GatewayMetric = null);
public sealed record OperationCommand(Guid Id, Guid InstallationId, string Code, string Kind, bool Simulate,
    DateTimeOffset ExpiresAt, string? Hostname, NetworkIntent? Network);
public sealed record OperationReceipt(Guid AttemptId, string? State, string? Note, string? Hostname,
    Guid? ObservationId, NetworkState? Before, NetworkState? Observed);
public sealed record OperationAck(string State, DateTimeOffset? VerifyBy);

public static class OperationEvidence
{
    public static bool Matches(NetworkIntent intent, NetworkState state)
    {
        var addressMatches = intent.Mode switch
        {
            "dhcp" => state.Dhcp && state.Address is not null,
            "static" => !state.Dhcp && intent.Address == state.Address && intent.Prefix == state.Prefix && intent.Gateway == state.Gateway,
            "dns" => true,
            _ => false
        };
        return addressMatches && intent.DnsMode switch
        {
            "keep" => true,
            "automatic" => state.DnsAutomatic,
            "manual" => !state.DnsAutomatic && (intent.Dns ?? []).SequenceEqual(state.Dns),
            _ => false
        };
    }

    public static bool Restored(NetworkState before, NetworkState observed) =>
        before.Dhcp == observed.Dhcp &&
        (before.Dhcp ? observed.Address is not null
            : before.Address == observed.Address && before.Prefix == observed.Prefix && before.Gateway == observed.Gateway
                && before.GatewayMetric == observed.GatewayMetric)
        && before.DnsAutomatic == observed.DnsAutomatic
        && (before.DnsAutomatic || before.Dns.SequenceEqual(observed.Dns));

    public static bool Unchanged(NetworkState before, NetworkState observed) =>
        before.Dhcp == observed.Dhcp && before.Address == observed.Address && before.Prefix == observed.Prefix
        && before.Gateway == observed.Gateway && before.GatewayMetric == observed.GatewayMetric
        && before.DnsAutomatic == observed.DnsAutomatic
        && before.Dns.SequenceEqual(observed.Dns);
}
