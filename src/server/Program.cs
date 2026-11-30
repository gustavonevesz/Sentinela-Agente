using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Agents;
using Sentinela.Server.Assets;
using Sentinela.Server.Energy;
using Sentinela.Server.Foundation;
using Sentinela.Server.Identity;
using Sentinela.Server.Ipam;
using Sentinela.Server.Operations;
using Sentinela.Server.Reports;

var migrate = args.SequenceEqual(["--migrate"]);
var bootstrap = args.SequenceEqual(["--bootstrap-identity"]);
AppContext.SetSwitch("Microsoft.AspNetCore.Authentication.SuppressAutoDefaultScheme", true);
var builder = WebApplication.CreateBuilder(migrate || bootstrap ? [] : args);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var connectionName = migrate ? "Migration" : "Runtime";
var connectionString = builder.Configuration.GetConnectionString(connectionName);

builder.Services.AddDbContext<FoundationDbContext>(options =>
    options.UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(17, 0)));
builder.AddIdentityModule(bootstrap ? builder.Configuration.GetConnectionString("Migration") : connectionString);
builder.AddAssetModule(connectionString);
builder.Services.AddSingleton<PulseStatus>();
builder.Services.AddRateLimiter(options =>
    options.AddPolicy("agent-enrollment", context => IdentityModule.PerClient(context, 30)));
builder.Services.AddRateLimiter(options =>
    options.AddPolicy("ipam-write", context => IdentityModule.PerClient(context, 60)));
builder.Services.AddRateLimiter(options =>
    options.AddPolicy("operation-write", context => IdentityModule.PerClient(context, 30)));
builder.Services.AddRateLimiter(options =>
    options.AddPolicy("energy-write", context => IdentityModule.PerClient(context, 40)));
builder.Services.AddRateLimiter(options =>
    options.AddPolicy("report-work", context => IdentityModule.PerClient(context, 40)));
builder.Services.AddSingleton<ReportExporter>();
builder.Services.AddSingleton<ReportMail>();
builder.Services.AddHostedService<ReportWorker>();

if (migrate)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("Configure ConnectionStrings__Migration.");
    }

    await using var host = builder.Build();
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FoundationDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AssetData>().Database.MigrateAsync();
    return;
}

if (bootstrap)
{
    await using var host = builder.Build();
    await IdentityModule.BootstrapAsync(host.Services, Console.In, CancellationToken.None);
    return;
}

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadiness>("database", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<IdentityReadiness>("identity", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<AssetReadiness>("assets", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<AgentReadiness>("agents", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<IpamReadiness>("ipam", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<OperationReadiness>("operations", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<EnergyReadiness>("energy", tags: ["ready"], timeout: TimeSpan.FromSeconds(3))
    .AddCheck<ReportReadiness>("reports", tags: ["ready"], timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();
_ = app.Services.GetRequiredService<PulseStatus>();
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing")) app.UseHsts();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["Content-Security-Policy"] = "frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/agent"))
            headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    using var scope = app.Logger.BeginScope(new Dictionary<string, object>
    {
        ["CorrelationId"] = context.TraceIdentifier
    });
    await next(context);
    app.Logger.LogInformation("HTTP {Method} retornou {StatusCode}",
        context.Request.Method, context.Response.StatusCode);
});
app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live", CreateHealthOptions(_ => false));
app.MapHealthChecks("/health/ready", CreateHealthOptions(check => check.Tags.Contains("ready")));
app.MapGet("/api/v1/system", () => new { name = "Sentinela", apiVersion = "v1" });
app.MapIdentityModule();
app.MapAssetModule();
app.MapAgentModule();
app.MapIpam();
app.MapOperations();
app.MapEnergy();
app.MapReports();
app.Run();

static HealthCheckOptions CreateHealthOptions(
    Func<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckRegistration, bool> predicate) =>
    new()
    {
        Predicate = predicate,
        ResponseWriter = (context, report) =>
            context.Response.WriteAsJsonAsync(new { status = report.Status.ToString().ToLowerInvariant() },
                cancellationToken: context.RequestAborted)
    };
