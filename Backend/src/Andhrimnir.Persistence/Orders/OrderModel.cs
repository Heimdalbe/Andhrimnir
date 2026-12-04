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
        order.Property(value => value.Note).HasMaxLength(200);
        order.Property(value => value.PlacedAt).HasConversion(utc).HasColumnType("datetime(6)");
        order.HasMany(value => value.Parts).WithOne().HasForeignKey(value => value.OrderId);
        order.Navigation(value => value.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);

        var part = modelBuilder.Entity<OrderPart>();
        part.ToTable("OrderParts");
        part.HasIndex(value => new { value.OrderId, value.Sequence }).IsUnique();
        part.Property(value => value.SlotStart).HasConversion(utc).HasColumnType("datetime(6)");
        part.Property(value => value.StatusChangedAt).HasConversion(utc).HasColumnType("datetime(6)");
        part.Property(value => value.Revision).IsConcurrencyToken();
        part.HasMany(value => value.StatusChanges).WithOne().HasForeignKey("OrderPartId");
        part.Navigation(value => value.StatusChanges).UsePropertyAccessMode(PropertyAccessMode.Field);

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
