using Andhrimnir.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Andhrimnir.Persistence.Orders;

public static class OrderModel
{
    public static void ConfigureOrders(this ModelBuilder modelBuilder)
    {
        var utc = new ValueConverter<DateTimeOffset, DateTime>(
            value => value.UtcDateTime,
            value => new DateTimeOffset(value.Ticks, TimeSpan.Zero));

        var order = modelBuilder.Entity<Order>();
        order.ToTable("Orders");
        order.HasIndex(value => new { value.EventId, value.Number }).IsUnique();
        order.HasIndex(value => new { value.CustomerId, value.ConfirmationKey }).IsUnique();
        order.Property(value => value.ConfirmationHash).HasMaxLength(64).IsFixedLength();
        order.Property(value => value.TableCode).HasMaxLength(20);
        order.Property(value => value.Note).HasMaxLength(200);
        order.Property(value => value.PlacedAt).HasConversion(utc).HasColumnType("datetime(6)");
        order.HasMany(value => value.Parts).WithOne().HasForeignKey(value => value.OrderId);
        order.Navigation(value => value.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);

        var part = modelBuilder.Entity<OrderPart>();
        part.ToTable("OrderParts");
        part.HasIndex(value => new { value.OrderId, value.Sequence }).IsUnique();
        part.Property(value => value.SlotStart).HasConversion(utc).HasColumnType("datetime(6)");
        part.Property(value => value.PickupAt).HasConversion(utc).HasColumnType("datetime(6)");
        part.Property(value => value.ItemName).HasMaxLength(255);
        part.Property(value => value.UnitPrice).HasPrecision(18, 2);
        part.Property(value => value.StatusChangedAt).HasConversion(utc).HasColumnType("datetime(6)");
        part.Property(value => value.Revision).IsConcurrencyToken();
        part.HasMany(value => value.StatusChanges).WithOne().HasForeignKey("OrderPartId");
        part.Navigation(value => value.StatusChanges).UsePropertyAccessMode(PropertyAccessMode.Field);
        part.HasMany(value => value.Options).WithOne().HasForeignKey("OrderPartId");
        part.Navigation(value => value.Options).UsePropertyAccessMode(PropertyAccessMode.Field);

        part.HasMany(value => value.Cancellations).WithOne().HasForeignKey(value => value.OrderPartId);
        part.Navigation(value => value.Cancellations).UsePropertyAccessMode(PropertyAccessMode.Field);

        var cancellation = modelBuilder.Entity<OrderCancellation>();
        cancellation.ToTable("OrderCancellations");
        cancellation.HasIndex(value => new { value.OrderPartId, value.Status });
        cancellation.Property(value => value.Reason).HasMaxLength(200);
        cancellation.Property(value => value.RequestedAt).HasConversion(utc).HasColumnType("datetime(6)");
        cancellation.Property(value => value.DecidedAt).HasConversion(utc).HasColumnType("datetime(6)");

        var choice = modelBuilder.Entity<OrderPartOption>();
        choice.ToTable("OrderPartOptions");
        choice.HasKey("OrderPartId", nameof(OrderPartOption.GroupId), nameof(OrderPartOption.OptionId));
        choice.Property(option => option.Name).HasMaxLength(255);
        choice.Property(option => option.Surcharge).HasPrecision(10, 2);

        var change = modelBuilder.Entity<OrderStatusChange>();
        change.ToTable("OrderStatusChanges");
        change.HasKey("OrderPartId", nameof(OrderStatusChange.Revision));
        change.Property(value => value.ChangedAt).HasConversion(utc).HasColumnType("datetime(6)");

        var counter = modelBuilder.Entity<OrderNumberCounter>();
        counter.ToTable("OrderNumberCounters");
        counter.HasKey(value => value.EventId);
        counter.Property(value => value.EventId).ValueGeneratedNever();
    }
}

internal sealed class OrderNumberCounter
{
    public int EventId { get; private set; }
    public int LastNumber { get; private set; }
}
