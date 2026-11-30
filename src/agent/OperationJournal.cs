using Sentinela.Contracts;

namespace Sentinela.Agent;

internal sealed class OperationJournal
{
    public required OperationCommand Command { get; init; }
    public required Guid Attempt { get; init; }
    public required string Step { get; set; }
    public DateTimeOffset? VerifyBy { get; set; }
    public NetworkState? Before { get; set; }
    public Guid? ReceiptId { get; set; }
    public OperationReceipt? Receipt { get; set; }

    public void Queue(string state, string? note = null, string? hostname = null, Guid? observation = null, NetworkState? observed = null)
    {
        ReceiptId = Guid.NewGuid();
        Receipt = new OperationReceipt(Attempt, state, note, hostname, observation, Before, observed);
    }

    public void ClearReceipt()
    {
        ReceiptId = null;
        Receipt = null;
    }
}
