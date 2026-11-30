using System.Security.Cryptography;
using System.Text.Json;
using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class AgentState
{
    public required Guid InstallationId { get; init; }
    public required string Server { get; init; }
    public required string Code { get; init; }
    public required string Secret { get; init; }
    public string? Ticket { get; set; }
    public long Sequence { get; set; }
    public InventoryInput? PendingInventory { get; set; }
    public DateTimeOffset? LastSyncAt { get; set; }
    public LocalAgentStatus? CachedStatus { get; set; }
    public OperationJournal? Operation { get; set; }
}

internal sealed class AgentStateStore
{
    private readonly string _path;

    public AgentStateStore(IConfiguration config)
    {
        var directory = config["SENTINELA_AGENT_STATE"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sentinela", "Agent");
        _path = Path.Combine(Path.GetFullPath(directory), "state.dat");
    }

    public FileStream Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        return new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public AgentState Load()
    {
        var data = File.ReadAllBytes(_path);
        return JsonSerializer.Deserialize<AgentState>(ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser))
            ?? throw new InvalidOperationException("Arquivo de identidade vazio.");
    }

    public void Prepare(AgentState state)
    {
        if (File.Exists(_path)) throw new InvalidOperationException("Já há uma identidade de agente neste diretório.");
        Save(state);
    }

    public void Save(AgentState state)
    {
        var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(state), null, DataProtectionScope.CurrentUser);
        var temporary = _path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, _path, overwrite: true);
    }
}
