using System.Management;
using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class OperationRunner(AgentStateStore store, WindowsOperations windows, ILogger<OperationRunner> log)
{
    public async Task RecoverInterruptedAsync(AgentState state, CancellationToken cancellation)
    {
        if (state.Operation is not { } work) return;
        if (work.Step == "network-in-flight")
            await RollBackAsync(state, work, cancellation);
        if (work.Step == "rename-in-flight")
        {
            if (string.Equals(WindowsOperations.Hostname, work.Command.Code, StringComparison.OrdinalIgnoreCase))
                Finish(state, work, "completed", hostname: WindowsOperations.Hostname);
            else if (windows.HasScheduledHostname(work.Command.Code))
                PersistRestart(state, work);
            else
                Finish(state, work, "unknown", "Reinício do agente durante a tentativa de renomeação.");
        }
    }

    public async Task TickAsync(HttpClient http, Func<HttpClient> freshClient, AgentState state,
        Func<Task<Guid>> collect, CancellationToken cancellation)
    {
        try
        {
            var work = state.Operation ?? await NextAsync(http, state, cancellation);
            if (work is null) return;
            if (work.Step == "starting")
            {
                var ack = await SendAsync(http, work, cancellation);
                work.ClearReceipt();
                if (ack.State != "executing")
                {
                    Clear(state);
                    return;
                }
                work.VerifyBy = ack.VerifyBy;
                work.Step = "started";
                store.Save(state);
            }
            if (work.Step == "started")
                await ExecuteAsync(state, work, freshClient, collect, cancellation);
            if (work.Step == "waiting-restart")
                await CheckRestartAsync(http, state, work, cancellation);
            if (work.Step == "terminal")
            {
                await SendAsync(http, work, cancellation);
                Clear(state);
            }
        }
        catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
        {
            await RecoverInterruptedAsync(state, cancellation);
            log.LogWarning("Servidor encerrou ou não reconheceu a tentativa.");
            Clear(state);
        }
    }

    private async Task<OperationJournal?> NextAsync(HttpClient http, AgentState state, CancellationToken cancellation)
    {
        var queue = await http.GetFromJsonAsync<OperationCommand[]>("agent/v1/operations", cancellation);
        var next = queue?.FirstOrDefault();
        if (next is null || next.InstallationId != state.InstallationId || next.Code != state.Code ||
            next.ExpiresAt <= DateTimeOffset.UtcNow || next.Kind is not ("inventory" or "hostname" or "network"))
            return null;
        var work = new OperationJournal { Command = next, Attempt = Guid.NewGuid(), Step = "starting" };
        work.Queue("executing");
        state.Operation = work;
        store.Save(state);
        return work;
    }

    private async Task ExecuteAsync(AgentState state, OperationJournal work, Func<HttpClient> freshClient,
        Func<Task<Guid>> collect, CancellationToken cancellation)
    {
        var command = work.Command;
        if (work.VerifyBy is null || work.VerifyBy <= DateTimeOffset.UtcNow)
        {
            Finish(state, work, "unknown", "Prazo de execução vencido.");
            return;
        }
        if (command.Kind == "inventory")
        {
            Finish(state, work, command.Simulate ? "simulated" : "completed", observation: await collect());
            return;
        }
        if (!command.Simulate && !windows.Enabled)
        {
            Finish(state, work, "rejected", "Alterações reais desabilitadas nesta estação.");
            return;
        }
        if (command.Kind == "hostname")
        {
            ChangeHostname(state, work);
            return;
        }
        if (command.Network is not { } network || !ValidNetwork(network))
        {
            Finish(state, work, "rejected", "Parâmetros de rede inválidos.");
            return;
        }
        await ChangeNetworkAsync(state, work, network, freshClient, cancellation);
    }

    private void ChangeHostname(AgentState state, OperationJournal work)
    {
        var command = work.Command;
        if (command.Hostname != state.Code || !System.Text.RegularExpressions.Regex.IsMatch(state.Code, @"\APC[0-9]{6}\z"))
        {
            Finish(state, work, "rejected", "O hostname solicitado difere do patrimônio autorizado.");
            return;
        }
        if (command.Simulate)
        {
            Finish(state, work, "simulated", "Projeção sem alterações no Windows.", hostname: state.Code);
            return;
        }

        try
        {
            work.Step = "rename-in-flight";
            store.Save(state);
            if (windows.ScheduleHostname(state.Code)) PersistRestart(state, work);
            else Finish(state, work, "completed", hostname: WindowsOperations.Hostname);
        }
        catch (Exception error) when (NativeError(error))
        {
            Finish(state, work, "failed", "O Windows não confirmou a renomeação.");
        }
    }

    private void PersistRestart(AgentState state, OperationJournal work)
    {
        work.Step = "waiting-restart";
        work.Queue("awaiting-restart", "Aguardando reinicialização autorizada fora do Sentinela.", WindowsOperations.Hostname);
        store.Save(state);
    }

    private async Task CheckRestartAsync(HttpClient http, AgentState state, OperationJournal work, CancellationToken cancellation)
    {
        if (work.Receipt is not null)
        {
            await SendAsync(http, work, cancellation);
            work.ClearReceipt();
            store.Save(state);
        }
        if (work.VerifyBy <= DateTimeOffset.UtcNow) Finish(state, work, "unknown", "O hostname não foi verificado no prazo.");
        else if (string.Equals(WindowsOperations.Hostname, work.Command.Code, StringComparison.OrdinalIgnoreCase))
            Finish(state, work, "completed", hostname: WindowsOperations.Hostname);
    }

    private async Task ChangeNetworkAsync(AgentState state, OperationJournal work, NetworkIntent intent,
        Func<HttpClient> freshClient, CancellationToken cancellation)
    {
        try
        {
            work.Before = work.Command.Simulate
                ? new NetworkState(false, "192.0.2.100", 24, "192.0.2.1", true, []) : windows.Read(intent);
        }
        catch (Exception error) when (NativeError(error))
        {
            Finish(state, work, "rejected", "A interface ou configuração anterior está indisponível.");
            return;
        }
        if (!work.Command.Simulate && !windows.CanRestore(work.Before))
        {
            Finish(state, work, "rejected", "A configuração anterior não pôde ser registrada para recuperação.");
            return;
        }

        work.Step = "network-in-flight";
        store.Save(state);
        try
        {
            if (!work.Command.Simulate) windows.Apply(intent, work.Before);
            var end = DateTimeOffset.UtcNow.AddSeconds(45);
            using var fresh = freshClient();
            fresh.DefaultRequestHeaders.ConnectionClose = true;
            fresh.Timeout = TimeSpan.FromSeconds(5);
            while (DateTimeOffset.UtcNow < end && DateTimeOffset.UtcNow < work.VerifyBy)
            {
                var observed = work.Command.Simulate ? Simulate(intent, work.Before) : windows.Read(intent);
                if (OperationEvidence.Matches(intent, observed))
                {
                    if (work.Receipt is null)
                    {
                        work.Queue("verifying", observed: observed);
                        store.Save(state);
                    }
                    try
                    {
                        var ack = await SendAsync(fresh, work, cancellation);
                        if (ack.State == "verifying")
                        {
                            Finish(state, work, work.Command.Simulate ? "simulated" : "completed",
                                work.Command.Simulate ? "Projeção sem alterações no Windows." : null, observed: work.Receipt!.Observed);
                            return;
                        }
                        break;
                    }
                    catch (HttpRequestException error) when (error.StatusCode is null or >= HttpStatusCode.InternalServerError) { }
                    catch (TaskCanceledException) when (!cancellation.IsCancellationRequested) { }
                }
                await Task.Delay(TimeSpan.FromSeconds(2), cancellation);
            }
        }
        catch (Exception error) when (NativeError(error) || (error is HttpRequestException && !cancellation.IsCancellationRequested)) { }
        await RollBackAsync(state, work, cancellation);
    }

    private async Task RollBackAsync(AgentState state, OperationJournal work, CancellationToken cancellation)
    {
        if (work.Command.Network is not { } intent || work.Before is not { } before)
        {
            Finish(state, work, "unknown", "Configuração anterior indisponível.");
            return;
        }
        try
        {
            if (!work.Command.Simulate) windows.Restore(intent, before);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                var observed = work.Command.Simulate ? before : windows.Read(intent);
                if (OperationEvidence.Restored(before, observed))
                {
                    Finish(state, work, "rolled-back", "A configuração anterior foi recuperada e observada.", observed: observed);
                    return;
                }
                await Task.Delay(TimeSpan.FromSeconds(2), cancellation);
            }
        }
        catch (Exception error) when (NativeError(error)) { }
        Finish(state, work, "unknown", "Não foi possível validar a recuperação da interface.");
    }

    private void Finish(AgentState state, OperationJournal work, string status, string? note = null,
        string? hostname = null, Guid? observation = null, NetworkState? observed = null)
    {
        work.Step = "terminal";
        work.Queue(status, note, hostname, observation, observed);
        store.Save(state);
    }

    private void Clear(AgentState state)
    {
        state.Operation = null;
        store.Save(state);
    }

    private static async Task<OperationAck> SendAsync(HttpClient http, OperationJournal work, CancellationToken cancellation)
    {
        using var response = await http.PutAsJsonAsync($"agent/v1/operations/{work.Command.Id}/receipts/{work.ReceiptId}",
            work.Receipt!, cancellation);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OperationAck>(cancellation) ??
            throw new HttpRequestException("Recibo de operação ausente.");
    }

    private static bool ValidNetwork(NetworkIntent intent) =>
        intent.InterfaceName is { Length: >= 1 and <= 100 } && intent.Mac is { Length: 17 }
        && intent.Mode is "dhcp" or "static" or "dns" && intent.DnsMode is "keep" or "manual" or "automatic"
        && (intent.Mode != "static" || (IPv4(intent.Address) && IPv4(intent.Gateway) && intent.Prefix is >= 1 and <= 30))
        && (intent.DnsMode != "manual" || (intent.Dns is { Length: >= 1 and <= 4 } && intent.Dns.All(IPv4)));

    private static bool IPv4(string? address) => IPAddress.TryParse(address, out var ip) &&
        ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == address && ip.GetAddressBytes()[0] is > 0 and < 224
        && !IPAddress.IsLoopback(ip);

    private static NetworkState Simulate(NetworkIntent intent, NetworkState before)
    {
        var desired = intent.Mode switch
        {
            "static" => before with { Dhcp = false, Address = intent.Address, Prefix = intent.Prefix, Gateway = intent.Gateway },
            "dhcp" => before with { Dhcp = true },
            _ => before
        };
        return intent.DnsMode switch
        {
            "automatic" => desired with { DnsAutomatic = true, Dns = [] },
            "manual" => desired with { DnsAutomatic = false, Dns = intent.Dns! },
            _ => desired
        };
    }

    private static bool NativeError(Exception error) =>
        error is InvalidOperationException or ManagementException or UnauthorizedAccessException or NetworkInformationException or COMException;
}
