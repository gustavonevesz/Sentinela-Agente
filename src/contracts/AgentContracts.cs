namespace Sentinela.Contracts;

public sealed record AgentEnrollment(Guid InstallationId, string? Code, string? Ticket, string? Version, HardwareIdentity? Hardware);
public sealed record HardwareIdentity(string? Serial, Guid? Uuid);
public sealed record AgentPulse(long Sequence, string? Version);
public sealed record PulseReceipt(long AcceptedSequence, int HeartbeatSeconds, int InventorySeconds, bool RequestInventory,
    string Code, string Sector);
public sealed record InventoryInput(Guid Id, DateTimeOffset ObservedAt, string? Hostname, string? Model,
    string? Manufacturer, string? Serial, Guid? HardwareUuid, string? OperatingSystem, string? User,
    InterfaceInput?[]? Interfaces);
public sealed record InterfaceInput(string? Name, string? Mac, bool? Dhcp, string?[]? Addresses,
    string? Gateway, string?[]? Dns, bool? Up, int?[]? PrefixLengths = null);
public sealed record LocalAgentStatus(string Code, string? Sector, string? Hostname, string? PrimaryAddress, bool? Dhcp,
    string Communication, DateTimeOffset? LastSyncAt, string Version);
public sealed record LocalAgentReply(LocalAgentStatus? Status, bool RefreshQueued);

public static class AgentProtocol
{
    public const string InstallationHeader = "X-Sentinela-Installation";
    public const string PipeName = "Sentinela.Agent.Status.v1";
    public const byte ReadStatus = 0;
    public const byte Refresh = 1;
}
