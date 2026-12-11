using System.Globalization;

namespace Andhrimnir.Domain.Orders;

public sealed class Order
{
    private readonly List<OrderPart> _parts = [];

    private Order()
    {
    }

    public Order(int eventId, int number, int customerId, int totalCoins,
        DateTimeOffset placedAt, IEnumerable<DateTimeOffset?> slotStarts, int? tableNumber = null, string? note = null)
        : this(eventId, number, customerId, totalCoins, placedAt, tableNumber, note)
    {
        var slots = slotStarts.Select(slot => slot?.ToUniversalTime()).Order().ToArray();
        if (slots.Length == 0 || slots.Length > 1 && (slots[0] is null || slots.Distinct().Count() != slots.Length))
            throw new ArgumentException("Supply one part without a slot or one part per distinct slot.", nameof(slotStarts));

        for (var index = 0; index < slots.Length; index++)
            _parts.Add(new OrderPart(index + 1, slots[index], PlacedAt, customerId));
    }

    private Order(int eventId, int number, int customerId, int totalCoins,
        DateTimeOffset placedAt, int? tableNumber, string? note)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eventId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(customerId);
        ArgumentOutOfRangeException.ThrowIfNegative(totalCoins);
        if (tableNumber is <= 0)
            throw new ArgumentOutOfRangeException(nameof(tableNumber));

        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (Note?.Length > 200)
            throw new ArgumentException("The note cannot exceed 200 characters.", nameof(note));

        EventId = eventId;
        Number = number;
        CustomerId = customerId;
        TotalCoins = totalCoins;
        TableNumber = tableNumber;
        PlacedAt = placedAt.ToUniversalTime();
    }

    public static Order Confirm(int eventId, int number, int customerId, int totalCoins, DateTimeOffset placedAt,
        IReadOnlyList<ConfirmedOrderLine> lines, Guid confirmationKey, string confirmationHash,
        string? tableCode, string? note)
    {
        if (lines.Count == 0)
            throw new ArgumentException("Supply at least one order line.", nameof(lines));

        int? tableNumber = int.TryParse(tableCode, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
        var order = new Order(eventId, number, customerId, totalCoins, placedAt, tableNumber, note)
        {
            TableCode = tableCode,
            ConfirmationKey = confirmationKey,
            ConfirmationHash = confirmationHash
        };
        for (var index = 0; index < lines.Count; index++)
            order._parts.Add(new OrderPart(index + 1, lines[index], order.PlacedAt, customerId));
        return order;
    }

    public long Id { get; private set; }
    public int EventId { get; private set; }
    public int Number { get; private set; }
    public int CustomerId { get; private set; }
    public int TotalCoins { get; private set; }
    public int? TableNumber { get; private set; }
    public string? TableCode { get; private set; }
    public Guid? ConfirmationKey { get; private set; }
    public string? ConfirmationHash { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public IReadOnlyList<OrderPart> Parts => _parts.AsReadOnly();

    public string PickupNumber(int sequence)
    {
        if (sequence < 1 || sequence > _parts.Count)
            throw new ArgumentOutOfRangeException(nameof(sequence));

        var number = Number.ToString("D3", CultureInfo.InvariantCulture);
        return _parts.Count == 1 ? number : FormattableString.Invariant($"{number}-{sequence}");
    }
}
