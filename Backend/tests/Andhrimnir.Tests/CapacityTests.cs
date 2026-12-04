using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class CapacityTests
{
    [Theory]
    [InlineData(2, true, 120)]
    [InlineData(1, true, 60)]
    [InlineData(2, false, 0)]
    public void CapacityUsesOnlyActiveDevicePlaces(int count, bool active, int expected)
    {
        var device = new Device { Name = "Airfryer", Count = count, PlacesPerDevice = 4, IsActive = active };

        Assert.Equal(expected, PlaceMinutes.ForDevice(device, TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public void NuggetsAndFrikandellenCanFillOneSlot()
    {
        var device = new Device { Name = "Airfryer", Count = 2, PlacesPerDevice = 4 };
        var nuggets = new MenuItem { Name = "Nuggets", DeviceId = 1, PlacesRequired = 1, PreparationMinutes = 8 };
        var frikandel = new MenuItem { Name = "Frikandel", DeviceId = 1, PlacesRequired = 2, PreparationMinutes = 10 };
        var capacity = PlaceMinutes.ForDevice(device, TimeSpan.FromMinutes(15));

        Assert.Equal(capacity, PlaceMinutes.ForItem(nuggets, 15));
        Assert.Equal(capacity, PlaceMinutes.ForItem(nuggets, 5) + PlaceMinutes.ForItem(frikandel, 4));
        Assert.Equal(0, PlaceMinutes.ForItem(new MenuItem { Name = "Water" }, 3));
    }

    [Fact]
    public void SlotUsesEventGridAndEndsBeforeWarmOrderingCloses()
    {
        var opens = new DateTimeOffset(2027, 2, 27, 18, 30, 0, TimeSpan.Zero);
        var settings = new EventSettings
        {
            OrderingStartsAt = opens,
            WarmOrderingEndsAt = opens.AddMinutes(45),
            OrderingEndsAt = opens.AddHours(1)
        };
        var startsAt = opens.AddMinutes(30).ToOffset(TimeSpan.FromHours(1));

        var slot = Assert.IsType<CapacitySlot>(CapacitySlot.FromStart(settings, startsAt));
        Assert.Equal(startsAt.ToUniversalTime(), slot.StartsAt);
        Assert.Equal(TimeSpan.Zero, slot.StartsAt.Offset);
        Assert.Equal(settings.WarmOrderingEndsAt, slot.EndsAt);
        Assert.Null(CapacitySlot.FromStart(settings, opens.AddMinutes(-15)));
        Assert.Null(CapacitySlot.FromStart(settings, opens.AddMinutes(1)));
        Assert.Null(CapacitySlot.FromStart(settings, opens.AddMinutes(45)));
    }
}
