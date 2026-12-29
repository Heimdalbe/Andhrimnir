using Andhrimnir.Domain.Orders;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class OrderTests
{
    private static readonly DateTimeOffset PlacedAt = new(2027, 2, 27, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SplitPartsShareOrderNumberAndFollowSlotOrder()
    {
        var order = new Order(1, 42, 7, 18, PlacedAt, [PlacedAt.AddHours(2), PlacedAt.AddHours(1)], 12, "Geen noten");

        Assert.Equal(["042-1", "042-2"], order.Parts.Select(part => order.PickupNumber(part.Sequence)));
        Assert.Equal(PlacedAt.AddHours(1), order.Parts[0].SlotStart);
        Assert.All(order.Parts, part =>
        {
            Assert.Equal(OrderStatus.Nieuw, part.Status);
            Assert.Equal(order.CustomerId, Assert.Single(part.StatusChanges).ActorId);
        });
        Assert.Equal(18, order.TotalCoins);
        Assert.Equal(12, order.TableNumber);
        Assert.Equal("Geen noten", order.Note);
    }

    [Fact]
    public void OrderWithoutSlotKeepsTheBaseNumberAndStartsReady()
    {
        var order = new Order(1, 42, 7, 5, PlacedAt, [null]);

        Assert.Equal("042", order.PickupNumber(1));
        var part = Assert.Single(order.Parts);
        Assert.Equal(OrderStatus.Klaar, part.Status);
        Assert.Equal(order.CustomerId, Assert.Single(part.StatusChanges).ActorId);
    }

    [Fact]
    public void ConfirmedOrderKeepsEachLineEvenWhenSlotsAreShared()
    {
        var hotSlot = PlacedAt.AddHours(1);
        var sauce = new OrderPartOption(1, 2, "Saus", .50m);
        var order = Order.Confirm(1, 42, 7, 9, PlacedAt, [
            new(1, "Frieten", 2, 3.50m, 1, 60, hotSlot, hotSlot.AddMinutes(15), [sauce]),
            new(2, "Water", 1, 1m, null, 0, null, PlacedAt, []),
            new(3, "Snack", 1, 1m, 1, 15, hotSlot, hotSlot.AddMinutes(15), [])
        ], Guid.NewGuid(), new string('A', 64), "A12", "Geen noten");

        Assert.Equal([OrderStatus.Nieuw, OrderStatus.Klaar, OrderStatus.Nieuw], order.Parts.Select(part => part.Status));
        Assert.Equal(["042-1", "042-2", "042-3"], order.Parts.Select(part => order.PickupNumber(part.Sequence)));
        Assert.Equal("A12", order.TableCode);
        Assert.Equal(PlacedAt, order.Parts[1].PickupAt);
        Assert.Equal(sauce, Assert.Single(order.Parts[0].Options));
    }

    [Fact]
    public void InvalidTransitionLeavesStatusAndHistoryIntact()
    {
        var part = ScheduledPart();

        Assert.False(part.TryChangeStatus(OrderStatus.Afgehaald, 8, PlacedAt.AddMinutes(1)));
        Assert.Equal(OrderStatus.Nieuw, part.Status);
        Assert.Single(part.StatusChanges);
    }

    [Fact]
    public void PreparationRejectsStaleActionsAndCannotBypassCancellationOrPickup()
    {
        var part = ScheduledPart();
        Assert.False(part.TryChangePreparation(OrderStatus.Geannuleerd, 1, 8, PlacedAt));
        Assert.True(part.TryChangePreparation(OrderStatus.Bezig, 1, 8, PlacedAt));
        Assert.False(part.TryChangePreparation(OrderStatus.Klaar, 1, 9, PlacedAt));
        Assert.True(part.TryChangePreparation(OrderStatus.Klaar, 2, 9, PlacedAt));
        Assert.False(part.TryChangePreparation(OrderStatus.Afgehaald, 3, 9, PlacedAt));
        Assert.True(part.TryChangePreparation(OrderStatus.Bezig, 3, 9, PlacedAt));
        Assert.True(part.TryChangePreparation(OrderStatus.Nieuw, 4, 9, PlacedAt));
        Assert.True(part.RequestCancellation(7, PlacedAt));
        Assert.False(part.TryChangePreparation(OrderStatus.Bezig, 5, 8, PlacedAt));
        Assert.Equal(CancellationStatus.InBehandeling, Assert.Single(part.Cancellations).Status);
    }

    [Fact]
    public void StatusChangesRecordTheActorAndUtcTime()
    {
        var part = ScheduledPart();
        var startedAt = PlacedAt.AddMinutes(1).ToOffset(TimeSpan.FromHours(1));

        Assert.True(part.TryChangeStatus(OrderStatus.Bezig, 8, startedAt));
        Assert.True(part.TryChangeStatus(OrderStatus.Klaar, 9, startedAt.AddMinutes(8)));
        Assert.True(part.TryChangeStatus(OrderStatus.Bezig, 10, startedAt.AddMinutes(9)));

        Assert.Equal([1, 2, 3, 4], part.StatusChanges.Select(change => change.Revision));
        var change = part.StatusChanges[1];
        Assert.Equal(8, change.ActorId);
        Assert.Equal(PlacedAt.AddMinutes(1), change.ChangedAt);
        Assert.Equal(TimeSpan.Zero, change.ChangedAt.Offset);
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void PickupCanOnlyBeUndoneWithinTwoMinutes(int seconds, bool allowed)
    {
        var part = Assert.Single(new Order(1, 42, 7, 5, PlacedAt, [null]).Parts);
        var pickedUpAt = PlacedAt.AddMinutes(1);
        Assert.True(part.TryChangeStatus(OrderStatus.Afgehaald, 8, pickedUpAt));

        Assert.Equal(allowed, part.TryChangeStatus(OrderStatus.Klaar, 8, pickedUpAt.AddSeconds(seconds)));
    }

    private static OrderPart ScheduledPart() =>
        Assert.Single(new Order(1, 42, 7, 10, PlacedAt, [PlacedAt.AddHours(1)]).Parts);
}
