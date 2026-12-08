using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class InventoryCollector(bool synthetic)
{
    public HardwareIdentity ReadHardware()
    {
        if (synthetic) return new("LAB-SERIAL", Guid.Parse("7070f124-376b-4c2f-a442-962747d59a01"));
        var row = ReadWmi("SELECT IdentifyingNumber, UUID FROM Win32_ComputerSystemProduct", "IdentifyingNumber", "UUID");
        var uuid = Guid.TryParse(row[1], out var parsed) && parsed != Guid.Empty && parsed != Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")
            ? parsed : (Guid?)null;
        var serial = row[0] is "Default string" or "To Be Filled By O.E.M." ? null : row[0];
        return new(serial, uuid);
    }

    public (string Hostname, InterfaceInput[] Interfaces) ReadNetwork() => synthetic
        ? ("AGENTE-LAB",
            [new("Ethernet virtual", "02:00:00:00:00:04", true, ["192.0.2.40", "2001:db8::40"], "192.0.2.1", [], true, [24, 64])])
        : (Environment.MachineName, ReadInterfaces());

    public InventoryInput Collect((string Hostname, InterfaceInput[] Interfaces) network)
    {
        var hardware = ReadHardware();
        if (synthetic)
        {
            return new(Guid.NewGuid(), DateTimeOffset.UtcNow, network.Hostname, "Modelo sintético", "Fabricante sintético",
                hardware.Serial, hardware.Uuid, "Windows de teste", null, network.Interfaces);
        }

        var system = ReadWmi("SELECT Model, Manufacturer, UserName FROM Win32_ComputerSystem", "Model", "Manufacturer", "UserName");
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, network.Hostname, system[0], system[1], hardware.Serial,
            hardware.Uuid, RuntimeInformation.OSDescription.Trim(), system[2], network.Interfaces);
    }

    private static string?[] ReadWmi(string query, params string[] properties)
    {
        try
        {
            using var search = new ManagementObjectSearcher(new ManagementScope(@"root\CIMV2"), new ObjectQuery(query),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true });
            using var results = search.Get();
            foreach (ManagementObject row in results)
                using (row) return properties.Select(name => Bounded(row[name]?.ToString(), name == "Model" || name == "Manufacturer" ? 200 : 150)).ToArray();
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or COMException)
        {
            // Inventory fields can be unavailable under the service account.
        }
        return new string?[properties.Length];
    }

    private static InterfaceInput[] ReadInterfaces()
    {
        var output = new List<InterfaceInput>();
        NetworkInterface[] interfaces;
        try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return []; }

        foreach (var item in interfaces.Where(item => item.NetworkInterfaceType != NetworkInterfaceType.Loopback).Take(32))
        {
            try
            {
                var properties = item.GetIPProperties();
                var addresses = properties.UnicastAddresses.Take(32).ToArray();
                var mac = item.GetPhysicalAddress().GetAddressBytes();
                bool? dhcp = item.Supports(NetworkInterfaceComponent.IPv4) ? properties.GetIPv4Properties()?.IsDhcpEnabled : null;
                output.Add(new InterfaceInput(Bounded(item.Name, 100) ?? "Interface",
                    mac.Length == 6 ? BitConverter.ToString(mac).Replace('-', ':') : null, dhcp,
                    addresses.Select(value => Address(value.Address)).ToArray(),
                    properties.GatewayAddresses.FirstOrDefault()?.Address is { } gateway ? Address(gateway) : null,
                    properties.DnsAddresses.Take(16).Select(Address).ToArray(), item.OperationalStatus == OperationalStatus.Up,
                    addresses.Select(value => (int?)value.PrefixLength).ToArray()));
            }
            catch (NetworkInformationException)
            {
                // An interface can disappear while its properties are being read.
            }
        }
        return output.ToArray();
    }

    private static string Address(IPAddress address) => new IPAddress(address.GetAddressBytes()).ToString();
    private static string? Bounded(string? value, int limit)
    {
        value = value?.Trim();
        return string.IsNullOrEmpty(value) || value.Any(char.IsControl) ? null : value[..Math.Min(limit, value.Length)];
    }
}
