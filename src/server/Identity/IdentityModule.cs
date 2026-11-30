using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Sentinela.Server.Identity;

internal static class IdentityModule
{
    public static void AddIdentityModule(this WebApplicationBuilder builder, string? connectionString)
    {
        builder.Services.AddDbContext<IdentityDbContext>(options =>
            options.UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(17, 0)
                .MigrationsHistoryTable("__IdentityMigrationsHistory")));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.Configure<PasswordHasherOptions>(options => options.IterationCount = 210_000);
        builder.Services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
        builder.Services.AddSingleton<IdentityPasswordFallback>();
        builder.Services.AddScoped<IdentityStore>();
        builder.Services.AddSingleton<IdentityDelivery>();
        builder.Services.AddSingleton<IdentityRecoveryQueue>();
        builder.Services.AddHostedService(services => services.GetRequiredService<IdentityRecoveryQueue>());
        builder.Services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, IdentityAuthentication>(IdentityAuthentication.SchemeName, _ => { });
        builder.Services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder(IdentityAuthentication.SchemeName)
                .RequireAuthenticatedUser().Build();
            options.AddPolicy(IdentityPolicy.DirectoryManage, policy => policy
                .AddAuthenticationSchemes(IdentityAuthentication.SchemeName)
                .RequireClaim(IdentityAuthentication.PermissionClaim, IdentityPolicy.DirectoryManage));
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("identity-sign-in", context => PerClient(context, 12));
            options.AddPolicy("identity-recovery", context => PerClient(context, 5));
            options.AddPolicy("identity-sensitive", context => PerClient(context, 15));
            options.AddPolicy("identity-directory", context => PerClient(context, 25));
        });
    }

    internal static RateLimitPartition<string> PerClient(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

    public static void MapIdentityModule(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1").AddEndpointFilter<IdentityRequestFilter>();
        AuthEndpoints.Map(api.MapGroup("/auth"));
        ProfileEndpoints.Map(api.MapGroup("/me").RequireAuthorization());
        DirectoryEndpoints.Map(api.MapGroup("/admin/users").RequireAuthorization(IdentityPolicy.DirectoryManage));
    }

    public static async Task BootstrapAsync(IServiceProvider services, TextReader input, CancellationToken cancellation)
    {
        var environment = services.GetRequiredService<IHostEnvironment>();
        if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
        {
            throw new InvalidOperationException("Bootstrap disponível em Development e Testing.");
        }
        var config = services.GetRequiredService<IConfiguration>().GetSection("Identity:Bootstrap");
        var login = config["Login"];
        var name = config["Name"];
        var email = config["Email"];
        var password = await input.ReadLineAsync(cancellation);
        if (!IdentityPolicy.ValidLogin(login) || !IdentityPolicy.ValidName(name) || !IdentityPolicy.ValidEmail(email)
            || !IdentityPolicy.ValidPassword(password))
        {
            throw new InvalidOperationException("Configure login, nome e e-mail sintéticos e informe uma senha válida pela entrada padrão.");
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var store = scope.ServiceProvider.GetRequiredService<IdentityStore>();
        var created = await store.WriteAsync(async () =>
        {
            if (await db.Accounts.AnyAsync(cancellation))
            {
                return false;
            }
            var account = store.AddAccount(login!, name!, email!, IdentityPolicy.Administrator, password!, temporary: false);
            store.Audit("account.bootstrapped", $"bootstrap-{Guid.NewGuid():N}", subject: account.Id,
                newRole: account.Role, newActive: true);
            return true;
        }, cancellation);
        if (!created)
        {
            throw new InvalidOperationException("O diretório já possui contas.");
        }
    }

    public static IResult Invalid(string message) => Results.BadRequest(new { message });
    public static IResult Conflict(string message) => Results.Conflict(new { message });
}
