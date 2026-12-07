namespace Andhrimnir.Domain;

public readonly record struct CapacitySlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public static CapacitySlot? FromStart(EventSettings settings, DateTimeOffset startsAt)
    {
        var duration = settings.SlotDuration;
        if (duration <= TimeSpan.Zero || settings.OrderingStartsAt is not { } orderingStartsAt ||
            settings.WarmOrderingEndsAt is not { } warmEndsAt || settings.OrderingEndsAt is not { } orderingEndsAt)
            return null;

        var end = warmEndsAt < orderingEndsAt ? warmEndsAt : orderingEndsAt;
        if (startsAt < orderingStartsAt || end - startsAt < duration ||
            (startsAt - orderingStartsAt).Ticks % duration.Ticks != 0)
            return null;

        var utcStart = startsAt.ToUniversalTime();
        return new CapacitySlot(utcStart, utcStart + duration);
    }
}
