namespace Andhrimnir.Domain;

public readonly record struct CapacitySlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    public static IEnumerable<CapacitySlot> FromEarliest(EventSettings settings, DateTimeOffset earliest)
    {
        var duration = settings.SlotDuration.Ticks;
        if (duration <= 0 || settings.OrderingStartsAt is not { } startsAt)
            yield break;

        var first = Math.Max(earliest.UtcTicks, startsAt.UtcTicks);
        var remainder = (first - startsAt.UtcTicks) % duration;
        var alignment = remainder == 0 ? 0 : duration - remainder;
        if (alignment > DateTimeOffset.MaxValue.UtcTicks - first)
            yield break;

        for (var start = new DateTimeOffset(first + alignment, TimeSpan.Zero); FromStart(settings, start) is { } slot; start = slot.EndsAt)
            yield return slot;
    }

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
