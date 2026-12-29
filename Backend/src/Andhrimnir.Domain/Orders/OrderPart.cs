namespace Andhrimnir.Domain.Orders;

public sealed class OrderPart
{
    private readonly List<OrderStatusChange> _statusChanges = [];
    private readonly List<OrderPartOption> _options = [];
    private readonly List<OrderCancellation> _cancellations = [];

    private OrderPart()
    {
    }

    internal OrderPart(int sequence, DateTimeOffset? slotStart, DateTimeOffset placedAt, int customerId)
    {
        Sequence = sequence;
        SlotStart = slotStart;
        RecordStatus(slotStart is null ? OrderStatus.Klaar : OrderStatus.Nieuw, placedAt, customerId);
    }

    internal OrderPart(int sequence, ConfirmedOrderLine line, DateTimeOffset placedAt, int customerId)
        : this(sequence, line.SlotStart, placedAt, customerId)
    {
        MenuItemId = line.MenuItemId;
        ItemName = line.ItemName;
        Quantity = line.Quantity;
        UnitPrice = line.UnitPrice;
        DeviceId = line.DeviceId;
        PlaceMinutes = line.PlaceMinutes;
        PickupAt = line.PickupAt;
        _options.AddRange(line.Options);
    }

    public long Id { get; private set; }
    public long OrderId { get; private set; }
    public int Sequence { get; private set; }
    public DateTimeOffset? SlotStart { get; private set; }
    public int? MenuItemId { get; private set; }
    public string? ItemName { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int? DeviceId { get; private set; }
    public int PlaceMinutes { get; private set; }
    public DateTimeOffset? PickupAt { get; private set; }
    public IReadOnlyList<OrderPartOption> Options => _options.AsReadOnly();
    public IReadOnlyList<OrderCancellation> Cancellations => _cancellations.AsReadOnly();
    public OrderStatus Status { get; private set; }
    public DateTimeOffset StatusChangedAt { get; private set; }
    public int Revision { get; private set; }
    public IReadOnlyList<OrderStatusChange> StatusChanges => _statusChanges.AsReadOnly();

    public bool TryChangePreparation(OrderStatus nextStatus, int revision, int actorId, DateTimeOffset changedAt) =>
        revision == Revision && Status != OrderStatus.Afgehaald && PendingCancellation() is null &&
        nextStatus is OrderStatus.Nieuw or OrderStatus.Bezig or OrderStatus.Klaar &&
        TryChangeStatus(nextStatus, actorId, changedAt);

    public bool TryChangeStatus(OrderStatus nextStatus, int actorId, DateTimeOffset changedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actorId);
        if (changedAt < StatusChangedAt || !CanChangeTo(nextStatus, changedAt))
            return false;

        if (nextStatus != OrderStatus.Nieuw)
            PendingCancellation()?.Decide(CancellationStatus.Vervallen, null, changedAt);
        RecordStatus(nextStatus, changedAt.ToUniversalTime(), actorId);
        return true;
    }

    public bool RequestCancellation(int actorId, DateTimeOffset at)
    {
        if (Status != OrderStatus.Nieuw || PendingCancellation() is not null)
            return false;
        _cancellations.Add(new OrderCancellation(actorId, at));
        return true;
    }

    public bool DecideCancellation(long? requestId, bool approve, int actorId, DateTimeOffset at, string? reason)
    {
        if (Status != OrderStatus.Nieuw || at < StatusChangedAt || approve && string.IsNullOrWhiteSpace(reason))
            return false;

        var pending = PendingCancellation();
        if (requestId.HasValue && pending?.Id != requestId || !approve && pending is null)
            return false;

        if (pending is null)
        {
            pending = new OrderCancellation(actorId, at);
            _cancellations.Add(pending);
        }

        pending.Decide(approve ? CancellationStatus.Goedgekeurd : CancellationStatus.Geweigerd, actorId, at, reason);
        if (approve) RecordStatus(OrderStatus.Geannuleerd, at, actorId);
        return true;
    }

    private OrderCancellation? PendingCancellation() =>
        _cancellations.SingleOrDefault(value => value.Status == CancellationStatus.InBehandeling);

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

public sealed record ConfirmedOrderLine(int MenuItemId, string ItemName, int Quantity, decimal UnitPrice,
    int? DeviceId, int PlaceMinutes, DateTimeOffset? SlotStart, DateTimeOffset PickupAt, IReadOnlyList<OrderPartOption> Options);

public sealed record OrderPartOption(int GroupId, int OptionId, string Name, decimal Surcharge);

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
