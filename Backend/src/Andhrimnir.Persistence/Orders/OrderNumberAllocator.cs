using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence.Orders;

public static class OrderNumberAllocator
{
    public static async Task<int> AllocateAsync(DbContext db, int eventId, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eventId);
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Allocate the order number in the transaction that saves the order.");

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO OrderNumberCounters (EventId, LastNumber) VALUES ({eventId}, 1)
            ON DUPLICATE KEY UPDATE LastNumber = LastNumber + 1
            """, cancellationToken);

        return await db.Set<OrderNumberCounter>().AsNoTracking()
            .Where(counter => counter.EventId == eventId)
            .Select(counter => counter.LastNumber)
            .SingleAsync(cancellationToken);
    }
}
