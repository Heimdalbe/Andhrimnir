namespace Andhrimnir.Domain.Orders;

public sealed class OrderCancellation
{
    private OrderCancellation()
    {
    }

    internal OrderCancellation(int actorId, DateTimeOffset requestedAt)
    {
        RequestedBy = actorId;
        RequestedAt = requestedAt;
    }

    public long Id { get; private set; }
    public long OrderPartId { get; private set; }
    public int RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public int? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? Reason { get; private set; }
    public CancellationStatus Status { get; private set; }

    internal void Decide(CancellationStatus status, int? actorId, DateTimeOffset at, string? reason = null)
    {
        if (Status != CancellationStatus.InBehandeling)
            throw new InvalidOperationException("The cancellation request has already been decided.");

        Status = status;
        DecidedBy = actorId;
        DecidedAt = at;
        Reason = reason;
    }
}

public enum CancellationStatus
{
    InBehandeling,
    Goedgekeurd,
    Geweigerd,
    Vervallen
}
