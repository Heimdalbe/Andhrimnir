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

    public Task<bool> ReserveOptionAsync(int optionId, int quantity, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        return ChangeOptionStockAsync(optionId, -quantity, ct);
    }

    public Task<bool> AddOptionAsync(int optionId, int quantity, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        return ChangeOptionStockAsync(optionId, quantity, ct);
    }

    private async Task<bool> ChangeOptionStockAsync(int optionId, int delta, CancellationToken ct)
    {
        var options = db.MenuOptions.Where(option => option.Id == optionId);
        var tracked = delta < 0
            ? options.Where(option => option.StockOnHand >= -delta)
            : options.Where(option => option.StockOnHand <= int.MaxValue - delta);

        return await tracked.ExecuteUpdateAsync(setters => setters.SetProperty(option => option.StockOnHand,
                   option => option.StockOnHand + delta), ct) == 1 ||
               await options.AnyAsync(option => option.StockOnHand == null, ct);
    }
}
