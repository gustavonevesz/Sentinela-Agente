using System.Threading.Channels;
using static Sentinela.Server.Identity.IdentityPolicy;

namespace Sentinela.Server.Identity;

internal sealed record QueuedRecovery(string Login, string CorrelationId);

internal sealed class IdentityRecoveryQueue(
    IServiceScopeFactory scopes, IdentityDelivery delivery, ILogger<IdentityRecoveryQueue> logger) : BackgroundService
{
    private readonly Channel<QueuedRecovery> requests = Channel.CreateBounded<QueuedRecovery>(
        new BoundedChannelOptions(128) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    public bool TryEnqueue(QueuedRecovery request) => requests.Writer.TryWrite(request);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in requests.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IdentityStore>();
                var message = await store.WriteAsync<Delivery?>(async () =>
                {
                    var account = await store.ByLoginAsync(request.Login, stoppingToken);
                    var canRecover = account is { Active: true, EmailVerifiedAt: not null } && delivery.Available(Recovery)
                        && !await store.HasPendingRecoveryAsync(account.Id, stoppingToken);
                    store.Audit("recovery.requested", request.CorrelationId, subject: account?.Id, succeeded: canRecover);
                    return canRecover ? await store.NewChallengeAsync(account!.Id, Recovery, account.Email, stoppingToken) : null;
                }, stoppingToken);
                if (message is not null)
                {
                    await delivery.SendAsync(message, stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Falha ao processar recuperação ({ErrorType})", exception.GetType().Name);
            }
        }
    }
}
