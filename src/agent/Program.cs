using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sentinela.Agent;
using Sentinela.Contracts;

var prepare = args.Length is 2 or 3 && args[0] == "--prepare";
var once = args is ["--once"] or ["--once", "--synthetic"];
var backgroundTest = args is ["--run-synthetic"];
var synthetic = backgroundTest || args is ["--once", "--synthetic"];
if (!prepare && !once && !backgroundTest && args.Length != 0)
    throw new ArgumentException("Uso: --prepare <origem> [patrimônio] ou --once [--synthetic].");

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], ContentRootPath = AppContext.BaseDirectory });
builder.Services.AddWindowsService(options => options.ServiceName = "Sentinela Agent");
builder.Services.AddSingleton<AgentStateStore>();
builder.Services.AddSingleton(new InventoryCollector(synthetic));
var pipeName = backgroundTest ? builder.Configuration["SENTINELA_AGENT_TEST_PIPE"] : AgentProtocol.PipeName;
if (backgroundTest && (pipeName is null || !Regex.IsMatch(pipeName, @"\ASentinela\.Test\.[0-9a-f]{32}\z")))
    throw new InvalidOperationException("Nome de pipe de teste inválido.");
builder.Services.AddSingleton(new LocalPipeAddress(pipeName!));
builder.Services.AddSingleton<LocalStatus>();
builder.Services.AddSingleton<AgentSync>();
builder.Services.AddSingleton<WindowsOperations>();
builder.Services.AddSingleton<OperationRunner>();
builder.Services.AddHostedService<LocalAgentPipe>();
builder.Services.AddHostedService<AgentWorker>();
using var host = builder.Build();

if (prepare)
{
    var server = AgentSync.ValidateServer(args[1], builder.Configuration);
    var hostname = Environment.MachineName;
    var code = args.Length == 3 ? args[2] : hostname.ToUpperInvariant();
    if (!Regex.IsMatch(code, @"\APC[0-9]{6}\z", RegexOptions.CultureInvariant))
        throw new InvalidOperationException(
            "O patrimônio deve ter PC seguido de seis dígitos. Informe o código da etiqueta em --prepare <origem> <patrimônio>.");

    if (!string.Equals(hostname, code, StringComparison.OrdinalIgnoreCase))
        Console.WriteLine($"Nome atual: {hostname}. Nome esperado: {code}. Após sincronizar, a correção pode ser solicitada no painel.");
    else if (args.Length == 2)
        Console.WriteLine($"Patrimônio identificado pelo nome do computador: {code}.");

    var ticket = Console.ReadLine()?.Trim();
    if (ticket?.Length != 64 || !ticket.All(Uri.IsHexDigit))
        throw new InvalidOperationException("Autorização de cadastro inválida.");

    var store = host.Services.GetRequiredService<AgentStateStore>();
    using var stateLock = store.Lock();
    store.Prepare(new AgentState
    {
        InstallationId = Guid.NewGuid(), Code = code, Server = server.AbsoluteUri,
        Ticket = ticket, Secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
    });
    Console.WriteLine("Identidade inicial protegida e pronta para cadastro.");
    return;
}

if (synthetic)
{
    var state = host.Services.GetRequiredService<AgentStateStore>().Load();
    if (!AgentSync.ValidateServer(state.Server, builder.Configuration).IsLoopback ||
        builder.Configuration["SENTINELA_ALLOW_LOOPBACK_HTTP"] != "1")
        throw new InvalidOperationException("A coleta sintética é exclusiva do teste local.");
}

if (once)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
    await host.Services.GetRequiredService<AgentSync>().RunAsync(true, timeout.Token);
    Console.WriteLine("Sincronização concluída.");
    return;
}

await host.RunAsync();

namespace Sentinela.Agent
{
    internal sealed class AgentWorker(AgentSync sync) : BackgroundService
    {
        protected override Task ExecuteAsync(CancellationToken stoppingToken) => sync.RunAsync(false, stoppingToken);
    }
}
