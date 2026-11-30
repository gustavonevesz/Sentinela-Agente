using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class LocalStatus : IDisposable
{
    private readonly SemaphoreSlim refresh = new(0, 1);
    private LocalAgentStatus? status;
    private long lastRequested = long.MinValue / 2;

    public LocalAgentStatus? Status => Volatile.Read(ref status);
    public void Set(LocalAgentStatus value) => Volatile.Write(ref status, value);
    public Task<bool> WaitRefreshAsync(TimeSpan delay, CancellationToken cancellation) => refresh.WaitAsync(delay, cancellation);

    public bool QueueRefresh()
    {
        var now = Environment.TickCount64;
        var previous = Volatile.Read(ref lastRequested);
        if (now - previous < 30_000 || Interlocked.CompareExchange(ref lastRequested, now, previous) != previous)
            return false;
        if (refresh.CurrentCount == 0) refresh.Release();
        return true;
    }

    public void Dispose() => refresh.Dispose();
}

internal sealed record LocalPipeAddress(string Name);

internal sealed class LocalAgentPipe(LocalStatus status, LocalPipeAddress address) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("Identidade local indisponível.");
        var access = new PipeSecurity();
        access.SetOwner(owner);
        access.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        access.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
        access.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
            PipeAccessRights.ReadWrite, AccessControlType.Allow));

        while (!stoppingToken.IsCancellationRequested)
        {
            await using var pipe = NamedPipeServerStreamAcl.Create(address.Name, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 1024, 4096, access);
            await pipe.WaitForConnectionAsync(stoppingToken);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            lifetime.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                var buffer = new byte[1];
                if (await pipe.ReadAsync(buffer, lifetime.Token) != 1 ||
                    buffer[0] is not (AgentProtocol.ReadStatus or AgentProtocol.Refresh)) continue;
                var accepted = buffer[0] == AgentProtocol.Refresh && status.QueueRefresh();
                await JsonSerializer.SerializeAsync(pipe, new LocalAgentReply(status.Status, accepted), cancellationToken: lifetime.Token);
            }
            catch (IOException) { }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { }
        }
    }
}
