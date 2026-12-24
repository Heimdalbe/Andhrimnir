using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence.Orders;

public sealed class OrderCheckout(AndhrimnirDbContext db, MenuStock stock, CapacityBookings capacity,
    WalletLedger wallet, TimeProvider clock)
{
    public Task<List<Order>> ListAsync(int customerId, CancellationToken ct) =>
        CustomerOrders(customerId).OrderByDescending(order => order.PlacedAt)
            .ThenByDescending(order => order.Id).ToListAsync(ct);

    public Task<Order?> GetAsync(int customerId, long orderId, CancellationToken ct) =>
        CustomerOrders(customerId).SingleOrDefaultAsync(order => order.Id == orderId, ct);

    public async Task<CheckoutResult> ConfirmAsync(int customerId, CheckoutRequest request, CancellationToken ct)
    {
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var customer = await db.Database.SqlQuery<int>($"""
            SELECT Id AS Value FROM Users WHERE Id = {customerId} AND IsActive = 1 FOR UPDATE
            """).ToListAsync(ct);
        if (customer.Count == 0)
            return new(Error: CheckoutError.CustomerUnavailable);

        var previous = await CustomerOrders(customerId)
            .SingleOrDefaultAsync(order => order.ConfirmationKey == request.ConfirmationKey, ct);
        if (previous is not null)
            return previous.ConfirmationHash == hash
                ? new(previous, Replayed: true)
                : new(Error: CheckoutError.ConfirmationKeyReused);

        var settings = await capacity.LockScheduleAsync(ct);
        var itemIds = request.Lines.Select(line => line.MenuItemId).Distinct().Order().ToArray();
        var optionIds = request.Lines.SelectMany(line => line.Options).Select(option => option.OptionId).Distinct().Order().ToArray();
        await LockMenuRowsAsync("MenuItems", itemIds, ct);
        if (optionIds.Length > 0)
            await LockMenuRowsAsync("MenuOptions", optionIds, ct);

        var items = await db.MenuItems.AsNoTracking().Where(item => itemIds.Contains(item.Id))
            .Include(item => item.OptionGroups).ThenInclude(group => group.Options).ToDictionaryAsync(item => item.Id, ct);
        var devices = new Dictionary<int, Device>();
        foreach (var deviceId in items.Values.Select(item => item.DeviceId).OfType<int>().Distinct().Order())
        {
            if (await capacity.LockDeviceAsync(deviceId, ct) is { } device)
                devices.Add(deviceId, device);
        }

        var now = clock.GetUtcNow();
        if (!settings.CanPlaceOrder(now))
            return new(Error: CheckoutError.OrderingClosed);

        var lines = new List<ConfirmedOrderLine>();
        foreach (var line in request.Lines)
        {
            var lineNumber = lines.Count + 1;
            if (!items.TryGetValue(line.MenuItemId, out var item) || !item.IsActive || item.IsPaused)
                return new(Error: CheckoutError.ItemUnavailable, LineNumber: lineNumber);
            if (item.PriceWithOptions(line.Options) is not { } unitPrice)
                return new(Error: CheckoutError.OptionsUnavailable, LineNumber: lineNumber);

            var lineTotal = unitPrice * line.Quantity;
            if (lineTotal != decimal.Truncate(lineTotal) || lineTotal > int.MaxValue)
                return new(Error: CheckoutError.InvalidTotal, LineNumber: lineNumber);

            var pickupAt = now;
            var placeMinutes = 0;
            if (item.DeviceId is { } deviceId)
            {
                if (!devices.TryGetValue(deviceId, out var device) || !device.IsActive ||
                    item.PlacesRequired is not > 0 || item.PlacesRequired > device.PlacesPerDevice ||
                    item.PreparationMinutes is not > 0 || item.PreparationMinutes > settings.SlotDuration.TotalMinutes)
                    return new(Error: CheckoutError.ItemUnavailable, LineNumber: lineNumber);
                if (!settings.CanPlaceOrder(now, includesWarmFood: true) || line.SlotStart is not { } startsAt ||
                    CapacitySlot.FromStart(settings, startsAt) is not { } slot ||
                    startsAt - now < settings.MinimumPreparationTime ||
                    (long)item.PlacesRequired.Value * item.PreparationMinutes.Value >
                        PlaceMinutes.ForDevice(device, settings.SlotDuration) / line.Quantity)
                    return new(Error: CheckoutError.SlotUnavailable, LineNumber: lineNumber);

                pickupAt = slot.EndsAt;
                placeMinutes = PlaceMinutes.ForItem(item, line.Quantity);
            }
            else if (line.SlotStart.HasValue)
            {
                return new(Error: CheckoutError.SlotUnavailable, LineNumber: lineNumber);
            }

            var options = line.Options.Select(selection =>
            {
                var group = item.OptionGroups.Single(value => value.Id == selection.GroupId);
                var option = group.Options.Single(value => value.Id == selection.OptionId);
                return new OrderPartOption(group.Id, option.Id, option.Name, option.Surcharge);
            }).ToArray();
            lines.Add(new(item.Id, item.Name, line.Quantity, unitPrice, item.DeviceId, placeMinutes, line.SlotStart, pickupAt, options));
        }

        var total = lines.Sum(line => line.UnitPrice * line.Quantity);
        if (total > int.MaxValue)
            return new(Error: CheckoutError.InvalidTotal);
        if (total != request.ExpectedTotalCoins)
            return new(Error: CheckoutError.PriceChanged);

        foreach (var item in lines.GroupBy(line => line.MenuItemId).OrderBy(group => group.Key))
        {
            var quantity = item.Sum(line => (long)line.Quantity);
            if (quantity > int.MaxValue || !await stock.ReserveAsync(item.Key, (int)quantity, ct))
                return new(Error: CheckoutError.ItemUnavailable, LineNumber: lines.IndexOf(item.First()) + 1);
        }

        var selectedStock = lines.SelectMany(line => line.Options.Select(option => (option.OptionId, line.Quantity)));
        foreach (var option in selectedStock.GroupBy(choice => choice.OptionId).OrderBy(group => group.Key))
        {
            var quantity = option.Sum(choice => (long)choice.Quantity);
            if (quantity > int.MaxValue || !await stock.ReserveOptionAsync(option.Key, (int)quantity, ct))
                return new(Error: CheckoutError.OptionsUnavailable);
        }

        var warmLines = lines.Where(line => line.DeviceId.HasValue)
            .GroupBy(line => (Slot: line.SlotStart!.Value, Device: line.DeviceId!.Value))
            .OrderBy(group => group.Key.Slot).ThenBy(group => group.Key.Device);
        foreach (var group in warmLines)
        {
            var demand = group.Sum(line => (long)line.PlaceMinutes);
            if (demand > int.MaxValue ||
                !await capacity.TryReserveAsync(group.Key.Device, group.Key.Slot, (int)demand, now, ct))
                return new(Error: CheckoutError.SlotUnavailable, LineNumber: lines.IndexOf(group.First()) + 1);
        }

        var number = await OrderNumberAllocator.AllocateAsync(db, settings.Id, ct);
        var order = Order.Confirm(settings.Id, number, customerId, (int)total, now, lines, request.ConfirmationKey,
            hash, request.TableCode, request.Note);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        if (order.TotalCoins > 0 && await wallet.PostAsync(new(customerId, -order.TotalCoins,
                WalletTransactionType.Bestelling, now, performedByUserId: customerId, orderId: order.Id), ct) != WalletPostResult.Posted)
            return new(Error: CheckoutError.InsufficientBalance);

        await transaction.CommitAsync(ct);
        return new(order);
    }

    private Task<List<int>> LockMenuRowsAsync(string table, int[] ids, CancellationToken ct)
    {
        var parameters = string.Join(", ", ids.Select((_, index) => "{" + index + "}"));
        return db.Database.SqlQueryRaw<int>(
            "SELECT Id AS Value FROM " + table + " WHERE Id IN (" + parameters + ") ORDER BY Id FOR UPDATE",
            ids.Cast<object>().ToArray()).ToListAsync(ct);
    }

    private IQueryable<Order> CustomerOrders(int customerId) => db.Orders.AsNoTracking()
        .Where(order => order.CustomerId == customerId).AsSplitQuery()
        .Include(order => order.Parts).ThenInclude(part => part.Options)
        .Include(order => order.Parts).ThenInclude(part => part.Cancellations);
}

public sealed record CheckoutRequest(Guid ConfirmationKey, int ExpectedTotalCoins, CheckoutLine[] Lines,
    string? TableCode, string? Note);

public sealed record CheckoutLine(int MenuItemId, int Quantity, DateTimeOffset? SlotStart, MenuOptionSelection[] Options);

public sealed record CheckoutResult(Order? Order = null, CheckoutError? Error = null, int? LineNumber = null, bool Replayed = false);

public enum CheckoutError
{
    CustomerUnavailable,
    ConfirmationKeyReused,
    OrderingClosed,
    ItemUnavailable,
    OptionsUnavailable,
    SlotUnavailable,
    InvalidTotal,
    PriceChanged,
    InsufficientBalance
}
