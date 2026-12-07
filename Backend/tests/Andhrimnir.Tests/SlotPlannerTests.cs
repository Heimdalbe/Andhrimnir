using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class SlotPlannerTests
{
    private static readonly DateTimeOffset FirstSlot = new(2027, 2, 27, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = FirstSlot.AddMinutes(-15);

    [Theory]
    [InlineData(120)]
    [InlineData(80)]
    public void PrefersTheFirstSlotThatFitsTheWholeOrder(int booked)
    {
        var result = Plan([new(1, 4), new(2, 2)], bookings: new() { [(FirstSlot, 1)] = booked });

        Assert.Null(result.Error);
        Assert.All(result.Lines, line =>
        {
            Assert.Equal(FirstSlot.AddMinutes(15), line.SlotStart);
            Assert.Equal(FirstSlot.AddMinutes(30), line.PickupAt);
            Assert.Equal(OrderStatus.Nieuw, line.Status);
        });
    }

    [Fact]
    public void DividesWholeLinesAndKeepsTheirQuantities()
    {
        var result = Plan([new(1, 4), new(2, 5), new(3, 2)]);

        Assert.Null(result.Error);
        Assert.Equal(new PlannedOrderLine(1, 1, 4, FirstSlot, FirstSlot.AddMinutes(15), 1, 80), result.Lines[0]);
        Assert.Equal(new PlannedOrderLine(2, 2, 5, FirstSlot.AddMinutes(15), FirstSlot.AddMinutes(30), 1, 50), result.Lines[1]);
        Assert.Equal(new PlannedOrderLine(3, 3, 2, null, Now, null, 0), result.Lines[2]);
        Assert.Equal(OrderStatus.Klaar, result.Lines[2].Status);
    }

    [Fact]
    public void FitsLargerLinesFirstWhenSplittingAvoidsFragmentation()
    {
        var settings = EventSettings();
        settings.WarmOrderingEndsAt = FirstSlot.AddMinutes(30);
        var result = Plan([new(2, 4), new(2, 4), new(1, 4), new(1, 4)], settings: settings);

        Assert.Null(result.Error);
        Assert.Equal(new[] { FirstSlot, FirstSlot.AddMinutes(15) },
            result.Lines.GroupBy(line => line.SlotStart).Select(group => group.Key!.Value));
        Assert.All(result.Lines.GroupBy(line => line.SlotStart), group => Assert.Equal(120, group.Sum(line => line.PlaceMinutes)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void TriesAnotherPackingWhenTheGreedyPlanNeedsAnExtraSlot(int availableSlots)
    {
        var settings = EventSettings();
        settings.WarmOrderingEndsAt = FirstSlot.AddMinutes(15 * availableSlots);
        var lines = new SlotPlanLine[] { new(1, 1), new(1, 1), new(2, 1), new(2, 1), new(2, 1), new(2, 1) };
        var items = new Dictionary<int, MenuItem>
        {
            [1] = new() { Name = "Pizza", DeviceId = 1, PlacesRequired = 3, PreparationMinutes = 15 },
            [2] = new() { Name = "Snack", DeviceId = 1, PlacesRequired = 2, PreparationMinutes = 15 }
        };
        var devices = new Dictionary<int, Device> { [1] = new() { Name = "Oven", Count = 1, PlacesPerDevice = 7 } };

        var result = SlotPlanner.Plan(settings, lines, items, devices,
            new Dictionary<(DateTimeOffset, int), int>(), Now);

        Assert.Null(result.Error);
        Assert.Equal(lines.Length, result.Lines.Count);
        var slots = result.Lines.GroupBy(line => line.SlotStart).OrderBy(slot => slot.Key).ToArray();
        Assert.Equal(new DateTimeOffset?[] { FirstSlot, FirstSlot.AddMinutes(15) }, slots.Select(slot => slot.Key));
        Assert.All(slots, slot => Assert.Equal(105, slot.Sum(line => line.PlaceMinutes)));
    }

    [Theory]
    [InlineData(13)]
    [InlineData(int.MaxValue)]
    public void RejectsALineLargerThanAnEmptySlot(int quantity)
    {
        var result = Plan([new(3, 1), new(2, quantity)]);

        Assert.Equal(SlotPlanError.LineTooLarge, result.Error);
        Assert.Equal(2, result.LineNumber);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void RoundsUpToTheEventGridAfterMinimumPreparationTime()
    {
        var result = Plan([new(1, 1)], now: FirstSlot.AddMinutes(-8));

        var line = Assert.Single(result.Lines);
        Assert.Equal(FirstSlot.AddMinutes(15), line.SlotStart);
    }

    [Fact]
    public void CanStartFromALaterRequestedSlotWithAnOffset()
    {
        var desired = FirstSlot.AddMinutes(30).ToOffset(TimeSpan.FromHours(1));
        var result = Plan([new(1, 1)], desired: desired);

        var line = Assert.Single(result.Lines);
        Assert.Equal(desired.ToUniversalTime(), line.SlotStart);
        Assert.Equal(TimeSpan.Zero, line.SlotStart!.Value.Offset);
    }

    [Theory]
    [InlineData(-15)]
    [InlineData(1)]
    [InlineData(60)]
    public void RejectsRequestedSlotsOutsideTheUsableGrid(int offset)
    {
        var result = Plan([new(1, 1)], desired: FirstSlot.AddMinutes(offset));

        Assert.Equal(SlotPlanError.InvalidDesiredSlot, result.Error);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void TracksRemainingCapacityPerDevice()
    {
        var result = Plan([new(1, 6), new(4, 6)], bookings: new() { [(FirstSlot, 1)] = 100 });

        Assert.Null(result.Error);
        Assert.All(result.Lines, line => Assert.Equal(FirstSlot.AddMinutes(15), line.SlotStart));
        Assert.Equal(new[] { 1, 2 }, result.Lines.Select(line => line.DeviceId!.Value));
    }

    [Fact]
    public void ReturnsNoPartialPlanWhenTheLastSlotIsFull()
    {
        var settings = EventSettings();
        settings.WarmOrderingEndsAt = FirstSlot.AddMinutes(15);
        var result = Plan([new(1, 4), new(2, 5)], settings: settings);

        Assert.Equal(SlotPlanError.NoCapacity, result.Error);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void ColdItemsStayAvailableAfterWarmOrderingEnds()
    {
        var now = FirstSlot.AddHours(1);
        var cold = Assert.Single(Plan([new(3, 2)], now: now).Lines);

        Assert.Null(cold.SlotStart);
        Assert.Equal(now, cold.PickupAt);
        Assert.Equal(OrderStatus.Klaar, cold.Status);
        Assert.Equal(SlotPlanError.WarmOrderingClosed, Plan([new(1, 1)], now: now).Error);
    }

    private static SlotPlanResult Plan(SlotPlanLine[] lines,
        Dictionary<(DateTimeOffset, int), int>? bookings = null, DateTimeOffset? now = null,
        DateTimeOffset? desired = null, EventSettings? settings = null) =>
        SlotPlanner.Plan(settings ?? EventSettings(), lines, new Dictionary<int, MenuItem>
        {
            [1] = new() { Name = "Frikandel", DeviceId = 1, PlacesRequired = 2, PreparationMinutes = 10 },
            [2] = new() { Name = "Nuggets", DeviceId = 1, PlacesRequired = 1, PreparationMinutes = 10 },
            [3] = new() { Name = "Water" },
            [4] = new() { Name = "Pizza", DeviceId = 2, PlacesRequired = 2, PreparationMinutes = 10 }
        }, new Dictionary<int, Device>
        {
            [1] = new() { Name = "Airfryer", Count = 2, PlacesPerDevice = 4 },
            [2] = new() { Name = "Oven", Count = 2, PlacesPerDevice = 4 }
        }, bookings ?? [], now ?? Now, desired);

    private static EventSettings EventSettings() => new()
    {
        OrderingStartsAt = FirstSlot.AddHours(-1),
        WarmOrderingEndsAt = FirstSlot.AddHours(1),
        OrderingEndsAt = FirstSlot.AddHours(2)
    };
}
