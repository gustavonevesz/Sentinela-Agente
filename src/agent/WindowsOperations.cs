using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class WindowsOperations(IConfiguration configuration)
{
    public bool Enabled => configuration["SENTINELA_ENABLE_WINDOWS_CHANGES"] == "1";
    public static string Hostname => Environment.MachineName;

    public bool HasScheduledHostname(string expected)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName");
            return string.Equals(key?.GetValue("ComputerName") as string, expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException) { return false; }
    }

    public bool ScheduleHostname(string approvedCode)
    {
        RequireEnabled();
        const string root = @"SYSTEM\CurrentControlSet\Control\ComputerName";
        using var active = Registry.LocalMachine.OpenSubKey(root + @"\ActiveComputerName");
        using var scheduled = Registry.LocalMachine.OpenSubKey(root + @"\ComputerName");
        var activeName = active?.GetValue("ComputerName") as string;
        var nextName = scheduled?.GetValue("ComputerName") as string;
        if (activeName is null || nextName is null) throw new InvalidOperationException("Estado do hostname indisponível.");
        if (!string.Equals(activeName, nextName, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(nextName, approvedCode, StringComparison.OrdinalIgnoreCase)) return true;
            throw new InvalidOperationException("Já existe outra renomeação pendente.");
        }
        if (string.Equals(Hostname, approvedCode, StringComparison.OrdinalIgnoreCase)) return false;

        using var computer = Find("SELECT * FROM Win32_ComputerSystem", _ => true);
        if (computer["PartOfDomain"] is not false)
            throw new InvalidOperationException("Renomeação local indisponível para estação em domínio.");
        Invoke(computer, "Rename", ("Name", approvedCode));
        return true;
    }

    public NetworkState Read(NetworkIntent intent)
    {
        var nic = FindInterface(intent);
        var properties = nic.GetIPProperties();
        var ipv4 = properties.GetIPv4Properties() ?? throw new InvalidOperationException("IPv4 indisponível.");
        var addresses = properties.UnicastAddresses.Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork).ToArray();
        var gateways = properties.GatewayAddresses.Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(item => item.Address.ToString()).Distinct().ToArray();
        if (addresses.Length > 1 || gateways.Length > 1) throw new InvalidOperationException("Configuração IPv4 múltipla não suportada.");

        using var key = Registry.LocalMachine.OpenSubKey(
            $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{Guid.Parse(nic.Id):B}")
            ?? throw new InvalidOperationException("Configuração da interface indisponível.");
        var nameServers = (key.GetValue("NameServer") as string ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (nameServers.Length > 8 || nameServers.Any(item => !IPAddress.TryParse(item, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork))
            throw new InvalidOperationException("Configuração DNS estática não suportada.");
        var ipAddress = addresses.SingleOrDefault();
        ushort? metric = null;
        if (!ipv4.IsDhcpEnabled && gateways.Length == 1)
        {
            using var native = Configuration(intent);
            if (native["GatewayCostMetric"] is ushort[] { Length: 1 } metrics) metric = metrics[0];
        }
        return new NetworkState(ipv4.IsDhcpEnabled, ipAddress?.Address.ToString(), ipAddress?.PrefixLength, gateways.SingleOrDefault(),
            nameServers.Length == 0, nameServers, metric);
    }

    public void Apply(NetworkIntent intent, NetworkState baseline)
    {
        RequireEnabled();
        if (!CanRestore(baseline))
            throw new InvalidOperationException("Configuração anterior insuficiente para recuperar esta interface.");
        if (!OperationEvidence.Unchanged(baseline, Read(intent)))
            throw new InvalidOperationException("A interface mudou desde a captura da configuração anterior.");
        using var adapter = Configuration(intent);
        if (intent.Mode == "static") SetStatic(adapter, intent.Address!, intent.Prefix!.Value, intent.Gateway!, baseline.GatewayMetric ?? 1);
        if (intent.Mode == "dhcp") Invoke(adapter, "EnableDHCP");
        if (intent.DnsMode != "keep") SetDns(adapter, intent.DnsMode == "automatic" ? null : intent.Dns);
    }

    public bool CanRestore(NetworkState baseline) => baseline.Address is not null &&
        (baseline.Dhcp || (baseline.Prefix is >= 1 and <= 30 && baseline.Gateway is not null && baseline.GatewayMetric.HasValue));

    public void Restore(NetworkIntent intent, NetworkState baseline)
    {
        using var adapter = Configuration(intent);
        if (intent.Mode != "dns")
        {
            if (baseline.Dhcp) Invoke(adapter, "EnableDHCP");
            else SetStatic(adapter, baseline.Address!, baseline.Prefix!.Value, baseline.Gateway!, baseline.GatewayMetric!.Value);
        }
        if (intent.DnsMode != "keep") SetDns(adapter, baseline.DnsAutomatic ? null : baseline.Dns);
    }

    private void RequireEnabled()
    {
        if (!Enabled) throw new InvalidOperationException("Alterações reais desabilitadas nesta estação.");
    }

    private static ManagementObject Configuration(NetworkIntent intent)
    {
        var id = Guid.Parse(FindInterface(intent).Id);
        return Find("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE",
            item => Guid.TryParse(item["SettingID"] as string, out var value) && value == id);
    }

    private static NetworkInterface FindInterface(NetworkIntent intent) =>
        NetworkInterface.GetAllNetworkInterfaces().SingleOrDefault(item =>
            string.Equals(item.Name?.Trim(), intent.InterfaceName?.Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(BitConverter.ToString(item.GetPhysicalAddress().GetAddressBytes()).Replace('-', ':'),
                intent.Mac, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Interface autorizada indisponível.");

    private static ManagementObject Find(string query, Func<ManagementObject, bool> predicate)
    {
        using var search = new ManagementObjectSearcher(new ManagementScope(@"root\CIMV2"), new ObjectQuery(query),
            new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(5) });
        using var values = search.Get();
        foreach (ManagementObject value in values)
            using (value)
                if (predicate(value)) return (ManagementObject)value.Clone();
        throw new InvalidOperationException("Objeto de gerenciamento do Windows indisponível.");
    }

    private static void SetStatic(ManagementObject adapter, string address, int prefix, string gateway, ushort metric)
    {
        var mask = uint.MaxValue << (32 - prefix);
        var subnet = new IPAddress(new byte[] { (byte)(mask >> 24), (byte)(mask >> 16), (byte)(mask >> 8), (byte)mask }).ToString();
        Invoke(adapter, "EnableStatic", ("IPAddress", new[] { address }), ("SubnetMask", new[] { subnet }));
        Invoke(adapter, "SetGateways", ("DefaultIPGateway", new[] { gateway }), ("GatewayCostMetric", new[] { metric }));
    }

    private static void SetDns(ManagementObject adapter, string[]? servers) =>
        Invoke(adapter, "SetDNSServerSearchOrder", ("DNSServerSearchOrder", servers));

    private static void Invoke(ManagementObject obj, string name, params (string Key, object? Value)[] arguments)
    {
        using var input = arguments.Length == 0 ? null : obj.GetMethodParameters(name);
        foreach (var argument in arguments) input![argument.Key] = argument.Value;
        using var output = obj.InvokeMethod(name, input, new InvokeMethodOptions { Timeout = TimeSpan.FromSeconds(12) });
        if (output?["ReturnValue"] is not uint code || code != 0)
            throw new InvalidOperationException($"O Windows não confirmou {name}.");
    }
}
