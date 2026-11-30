namespace Andhrimnir.Domain;

public sealed class EventSettings
{
    public int Id { get; private set; } = 1;
    public DateTimeOffset? OrderingStartsAt { get; set; }
    public DateTimeOffset? WarmOrderingEndsAt { get; set; }
    public DateTimeOffset? OrderingEndsAt { get; set; }
    public TimeSpan SlotDuration { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan MinimumPreparationTime { get; set; } = TimeSpan.FromMinutes(15);
    public bool OrderingPaused { get; set; }

    public bool CanPlaceOrder(DateTimeOffset now, bool includesWarmFood = false) =>
        !OrderingPaused &&
        OrderingStartsAt is { } startsAt && now >= startsAt &&
        OrderingEndsAt is { } endsAt && now < endsAt &&
        (!includesWarmFood || WarmOrderingEndsAt is { } warmEndsAt && now < warmEndsAt);
}
