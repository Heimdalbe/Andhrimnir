using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class EventSettingsTests
{
    private static readonly DateTimeOffset Start = new(2027, 2, 27, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WarmEnd = Start.AddHours(3);
    private static readonly DateTimeOffset End = Start.AddHours(5);

    [Fact]
    public void UnsavedScheduleRejectsOrdersAndDefaultsToFifteenMinutes()
    {
        var settings = new EventSettings();

        Assert.False(settings.CanPlaceOrder(Start));
        Assert.Equal(TimeSpan.FromMinutes(15), settings.SlotDuration);
        Assert.Equal(TimeSpan.FromMinutes(15), settings.MinimumPreparationTime);
    }

    [Fact]
    public void PausingStopsAllNewOrdersAndResumingRestoresAvailability()
    {
        var settings = ScheduledEvent();
        Assert.True(settings.CanPlaceOrder(Start, includesWarmFood: true));

        settings.OrderingPaused = true;
        Assert.False(settings.CanPlaceOrder(Start));
        Assert.False(settings.CanPlaceOrder(Start, includesWarmFood: true));

        settings.OrderingPaused = false;
        Assert.True(settings.CanPlaceOrder(Start));
        Assert.True(settings.CanPlaceOrder(Start, includesWarmFood: true));
    }

    [Fact]
    public void WarmOrdersCloseBeforeOtherOrders()
    {
        var settings = ScheduledEvent();

        Assert.False(settings.CanPlaceOrder(Start.AddSeconds(-1)));
        Assert.True(settings.CanPlaceOrder(Start, includesWarmFood: true));
        Assert.False(settings.CanPlaceOrder(WarmEnd, includesWarmFood: true));
        Assert.True(settings.CanPlaceOrder(WarmEnd));
        Assert.False(settings.CanPlaceOrder(End));
    }

    private static EventSettings ScheduledEvent() => new()
    {
        OrderingStartsAt = Start,
        WarmOrderingEndsAt = WarmEnd,
        OrderingEndsAt = End
    };
}
