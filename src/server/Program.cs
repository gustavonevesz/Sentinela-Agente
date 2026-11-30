using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Sentinela.Server.Foundation;

var migrate = args.SequenceEqual(["--migrate"]);
var builder = WebApplication.CreateBuilder(migrate ? [] : args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var connectionName = migrate ? "Migration" : "Runtime";
var connectionString = builder.Configuration.GetConnectionString(connectionName);

builder.Services.AddDbContext<FoundationDbContext>(options =>
    options.UseNpgsql(connectionString, postgres => postgres.SetPostgresVersion(17, 0)));

if (migrate)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("Configure ConnectionStrings__Migration.");
    }

    await using var host = builder.Build();
    await using var scope = host.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<FoundationDbContext>().Database.MigrateAsync();
    return;
}

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseReadiness>("database", tags: ["ready"], timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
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

app.MapHealthChecks("/health/live", CreateHealthOptions(_ => false));
app.MapHealthChecks("/health/ready", CreateHealthOptions(check => check.Tags.Contains("ready")));
app.MapGet("/api/v1/system", () => new { name = "Sentinela", apiVersion = "v1" });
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
