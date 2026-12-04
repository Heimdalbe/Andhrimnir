namespace Andhrimnir.Domain.Orders;

public sealed class OrderPart
{
    private readonly List<OrderStatusChange> _statusChanges = [];

    private OrderPart()
    {
    }

    internal OrderPart(int sequence, DateTimeOffset? slotStart, DateTimeOffset placedAt, int customerId)
    {
        Sequence = sequence;
        SlotStart = slotStart;
        RecordStatus(slotStart is null ? OrderStatus.Klaar : OrderStatus.Nieuw, placedAt, customerId);
    }

    public long Id { get; private set; }
    public long OrderId { get; private set; }
    public int Sequence { get; private set; }
    public DateTimeOffset? SlotStart { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTimeOffset StatusChangedAt { get; private set; }
    public int Revision { get; private set; }
    public IReadOnlyList<OrderStatusChange> StatusChanges => _statusChanges.AsReadOnly();

    public bool TryChangeStatus(OrderStatus nextStatus, int actorId, DateTimeOffset changedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        if (changedAt < StatusChangedAt || !CanChangeTo(nextStatus, changedAt))
            return false;

        RecordStatus(nextStatus, changedAt.ToUniversalTime(), actorId);
        return true;
    }

    private bool CanChangeTo(OrderStatus nextStatus, DateTimeOffset changedAt) => (Status, nextStatus) switch
    {
        (OrderStatus.Nieuw, OrderStatus.Bezig or OrderStatus.Geannuleerd) => true,
        (OrderStatus.Bezig, OrderStatus.Nieuw or OrderStatus.Klaar or OrderStatus.Geannuleerd) => true,
        (OrderStatus.Klaar, OrderStatus.Bezig) => SlotStart is not null,
        (OrderStatus.Klaar, OrderStatus.Afgehaald) => true,
        (OrderStatus.Afgehaald, OrderStatus.Klaar) => changedAt - StatusChangedAt <= TimeSpan.FromMinutes(2),
        _ => false
    };

    private void RecordStatus(OrderStatus status, DateTimeOffset changedAt, int actorId)
    {
        Status = status;
        StatusChangedAt = changedAt;
        Revision++;
        _statusChanges.Add(new OrderStatusChange(Revision, status, changedAt, actorId));
    }
}

public sealed class OrderStatusChange
{
    private OrderStatusChange()
    {
    }

    internal OrderStatusChange(int revision, OrderStatus status, DateTimeOffset changedAt, int actorId)
    {
        Revision = revision;
        Status = status;
        ChangedAt = changedAt;
        ActorId = actorId;
    }

    public int Revision { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public int ActorId { get; private set; }
}
