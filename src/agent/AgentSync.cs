using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class AgentSync(
    AgentStateStore store, InventoryCollector collector, LocalStatus local, IConfiguration configuration, ILogger<AgentSync> log,
    OperationRunner operations)
{
    public static readonly string Version = typeof(AgentSync).Assembly.GetName().Version!.ToString(3);
    private string? confirmedNetwork;

    public async Task RunAsync(bool once, CancellationToken cancellation)
    {
        using var stateLock = store.Lock();
        var state = store.Load();
        var server = ValidateServer(state.Server, configuration);
        HttpClient CreateClient()
        {
            var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            {
                BaseAddress = server, Timeout = TimeSpan.FromSeconds(12)
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", state.Secret);
            client.DefaultRequestHeaders.Add(AgentProtocol.InstallationHeader, state.InstallationId.ToString());
            return client;
        }
        using var http = CreateClient();
        local.Set(state.CachedStatus is { } previous ? previous with { Communication = "connecting", Version = Version }
            : new LocalAgentStatus(state.Code, null, null, null, null, "connecting", state.LastSyncAt, Version));

        var failures = 0;
        var refresh = true;
        await operations.RecoverInterruptedAsync(state, cancellation);
        if (!once) await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(0, 15000)), cancellation);
        while (!cancellation.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                if (state.Ticket is not null)
                {
                    using var registration = await PostAsync(http, "enrollments",
                        new AgentEnrollment(state.InstallationId, state.Code, state.Ticket, Version, collector.ReadHardware()), cancellation);
                    state.Ticket = null;
                    store.Save(state);
                }

                state.Sequence = checked(state.Sequence + 1);
                store.Save(state);
                using var heartbeat = await PostAsync(http, "pulse", new AgentPulse(state.Sequence, Version), cancellation);
                var receipt = await heartbeat.Content.ReadFromJsonAsync<PulseReceipt>(cancellationToken: cancellation)
                    ?? throw new HttpRequestException("Resposta de heartbeat ausente.");
                if (receipt.Code != state.Code || receipt.AcceptedSequence < state.Sequence || receipt.AcceptedSequence >= long.MaxValue)
                    throw new HttpRequestException("Resposta de heartbeat incompatível com a instalação.");
                state.Sequence = receipt.AcceptedSequence;
                local.Set(local.Status! with { Sector = receipt.Sector, Communication = "online" });

                if (state.PendingInventory is not null)
                    await SendInventoryAsync(http, state, cancellation);
                var network = collector.ReadNetwork();
                if (refresh || receipt.RequestInventory || confirmedNetwork != NetworkStamp(network.Hostname, network.Interfaces) ||
                    state.LastSyncAt is null ||
                    state.LastSyncAt <= DateTimeOffset.UtcNow.AddSeconds(-Math.Clamp(receipt.InventorySeconds, 10, 86400)))
                {
                    state.PendingInventory = collector.Collect(network);
                    store.Save(state);
                    await SendInventoryAsync(http, state, cancellation);
                }
                await operations.TickAsync(http, CreateClient, state, async () =>
                {
                    if (state.PendingInventory is null)
                    {
                        state.PendingInventory = collector.Collect(collector.ReadNetwork());
                        store.Save(state);
                    }
                    var id = state.PendingInventory.Id;
                    await SendInventoryAsync(http, state, cancellation);
                    return id;
                }, cancellation);

                var recovered = failures > 0;
                failures = 0;
                refresh = false;
                if (recovered) log.LogInformation("Comunicação com o Sentinela restabelecida.");
                if (once) return;
                var heartbeatSeconds = Math.Clamp(receipt.HeartbeatSeconds, 2, 600);
                delay = TimeSpan.FromSeconds(heartbeatSeconds) + Jitter(heartbeatSeconds * 0.1);
            }
            catch (Exception exception) when (!cancellation.IsCancellationRequested &&
                exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                var status = (exception as HttpRequestException)?.StatusCode;
                var denied = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden;
                if (failures == 0) log.LogWarning("Sincronização indisponível. HTTP {Status}.", (int?)status);
                local.Set(local.Status! with { Communication = denied ? "denied" : "unavailable" });
                if (once) throw new InvalidOperationException("Falha ao sincronizar o agente no teste local.", exception);
                failures = Math.Min(failures + 1, 8);
                refresh = true;
                var backoff = denied ? 300 : Math.Min(300, 2 << failures);
                await Task.Delay(TimeSpan.FromSeconds(backoff) + Jitter(backoff * 0.25), cancellation);
                continue;
            }

            refresh = await local.WaitRefreshAsync(delay, cancellation);
        }
    }

    private async Task SendInventoryAsync(HttpClient http, AgentState state, CancellationToken cancellation)
    {
        var pending = state.PendingInventory!;
        using var result = await http.PostAsJsonAsync("agent/v1/inventory-observations", pending, cancellation);
        if (result.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
        {
            state.PendingInventory = null;
            store.Save(state);
        }
        RequireSuccess(result);
        state.PendingInventory = null;
        state.LastSyncAt = DateTimeOffset.UtcNow;
        confirmedNetwork = NetworkStamp(pending.Hostname, pending.Interfaces!);
        var network = pending.Interfaces!.FirstOrDefault(item => item?.Addresses?.Length > 0);
        var status = local.Status! with { Hostname = pending.Hostname, PrimaryAddress = network?.Addresses?[0],
            Dhcp = network?.Dhcp, LastSyncAt = state.LastSyncAt };
        state.CachedStatus = status;
        store.Save(state);
        local.Set(status);
    }

    private static string NetworkStamp(string? hostname, InterfaceInput?[] interfaces) =>
        JsonSerializer.Serialize(new
        {
            Hostname = hostname?.ToUpperInvariant(),
            Interfaces = interfaces.Select(item => JsonSerializer.Serialize(item)).Order(StringComparer.Ordinal)
        });

    private static async Task<HttpResponseMessage> PostAsync<T>(HttpClient http, string route, T input, CancellationToken cancellation)
    {
        var result = await http.PostAsJsonAsync("agent/v1/" + route, input, cancellation);
        if (result.IsSuccessStatusCode) return result;
        using (result) RequireSuccess(result);
        throw new InvalidOperationException("Resposta de sincronização inesperada.");
    }

    private static void RequireSuccess(HttpResponseMessage result)
    {
        if (!result.IsSuccessStatusCode)
            throw new HttpRequestException($"Sincronização retornou HTTP {(int)result.StatusCode}.", null, result.StatusCode);
    }

    private static TimeSpan Jitter(double seconds) => TimeSpan.FromSeconds(seconds * Random.Shared.NextDouble());

    public static Uri ValidateServer(string value, IConfiguration configuration)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
            uri.PathAndQuery != "/" || uri.Fragment.Length != 0 ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback &&
                configuration["SENTINELA_ALLOW_LOOPBACK_HTTP"] == "1")))
            throw new InvalidOperationException("Configure uma origem HTTPS do Sentinela.");
        return uri;
    }
}
