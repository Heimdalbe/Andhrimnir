using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence;

public sealed class MenuStock(AndhrimnirDbContext db)
{
    public async Task<bool> ReserveAsync(int itemId, int quantity, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        return await db.MenuItems
            .Where(item => item.Id == itemId && item.IsActive && !item.IsPaused &&
                (item.StockOnHand ?? item.InitialStock) >= quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.StockOnHand,
                item => (item.StockOnHand ?? item.InitialStock) - quantity), ct) == 1;
    }

    public async Task<bool> AddAsync(int itemId, int quantity, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        return await db.MenuItems
            .Where(item => item.Id == itemId && (item.StockOnHand ?? item.InitialStock) <= int.MaxValue - quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.StockOnHand,
                item => (item.StockOnHand ?? item.InitialStock) + quantity), ct) == 1;
    }
}
