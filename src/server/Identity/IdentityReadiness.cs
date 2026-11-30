using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Sentinela.Server.Identity;

internal sealed class IdentityReadiness(IdentityDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await database.Accounts.AnyAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
