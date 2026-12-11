using System.Data;
using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence.Orders;

public sealed class OrderCancellations(AndhrimnirDbContext db, WalletLedger wallet, MenuStock stock, TimeProvider clock)
{
    public Task<List<PendingCancellation>> ListAsync(CancellationToken ct) =>
        (from request in db.Set<OrderCancellation>().AsNoTracking()
         join part in db.Set<OrderPart>() on request.OrderPartId equals part.Id
         join order in db.Orders on part.OrderId equals order.Id
         where request.Status == CancellationStatus.InBehandeling && part.Status == OrderStatus.Nieuw
         orderby request.RequestedAt, request.Id
         select new PendingCancellation(request.Id, order.Id, order.Number, part.Id,
             part.Sequence, part.ItemName, part.Quantity, request.RequestedAt)).ToListAsync(ct);

    public async Task<CancellationResult> RequestAsync(long orderId, int customerId, long[] partIds, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (!await db.Orders.AnyAsync(order => order.Id == orderId && order.CustomerId == customerId, ct))
            return new(CancellationOutcome.NotFound);

        foreach (var partId in partIds.Order())
            await LockPartAsync(orderId, partId, ct);

        var parts = await db.Set<OrderPart>().Include(part => part.Cancellations)
            .Where(part => part.OrderId == orderId && partIds.Contains(part.Id)).ToListAsync(ct);
        if (parts.Count != partIds.Length) return new(CancellationOutcome.NotFound);

        var now = clock.GetUtcNow();
        if (parts.Any(part => !part.RequestCancellation(customerId, now)))
            return new(CancellationOutcome.Unavailable);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(CancellationOutcome.Saved, customerId);
    }

    public async Task<CancellationResult> DecideAsync(long partId, long? requestId, bool approve, int actorId,
        string? reason, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(value => value.Parts.Any(part => part.Id == partId), ct);
        if (order is null) return new(CancellationOutcome.NotFound);

        await db.Database.SqlQuery<int>($"""
            SELECT Id AS Value FROM Users WHERE Id = {order.CustomerId} FOR UPDATE
            """).ToListAsync(ct);
        await LockPartAsync(order.Id, partId, ct);
        var part = await db.Set<OrderPart>().Include(value => value.Cancellations).Include(value => value.Options)
            .SingleOrDefaultAsync(value => value.Id == partId, ct);
        if (part is null || requestId.HasValue && part.Cancellations.All(request => request.Id != requestId))
            return new(CancellationOutcome.NotFound);

        var now = clock.GetUtcNow();
        if (!part.DecideCancellation(requestId, approve, actorId, now, reason))
            return new(CancellationOutcome.Unavailable);

        if (approve && !await RestoreAsync(order, part, actorId, now, ct))
            return new(CancellationOutcome.RestoreFailed);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(CancellationOutcome.Saved, order.CustomerId);
    }

    private async Task<bool> RestoreAsync(Order order, OrderPart part, int actorId, DateTimeOffset now, CancellationToken ct)
    {
        var refund = part.UnitPrice * part.Quantity;
        if (part.MenuItemId is not { } itemId || refund < 0 || refund > int.MaxValue || refund != decimal.Truncate(refund))
            return false;

        if (!await stock.AddAsync(itemId, part.Quantity, ct) && await db.MenuItems.AnyAsync(item => item.Id == itemId, ct))
            return false;

        foreach (var option in part.Options.GroupBy(option => option.OptionId).OrderBy(group => group.Key))
        {
            var quantity = (long)option.Count() * part.Quantity;
            if (quantity > int.MaxValue ||
                !await stock.AddOptionAsync(option.Key, (int)quantity, ct) && await db.MenuOptions.AnyAsync(value => value.Id == option.Key, ct))
                return false;
        }

        if (part.DeviceId is { } deviceId && part.SlotStart is { } slot && part.PlaceMinutes > 0 &&
            await db.SlotBookings.Where(value => value.DeviceId == deviceId && value.SlotStart == slot &&
                    value.BookedPlaceMinutes >= part.PlaceMinutes)
                .ExecuteUpdateAsync(set => set.SetProperty(value => value.BookedPlaceMinutes,
                    value => value.BookedPlaceMinutes - part.PlaceMinutes), ct) != 1)
            return false;

        return refund == 0 || await wallet.PostAsync(new(order.CustomerId, (int)refund, WalletTransactionType.Terugbetaling,
            now, performedByUserId: actorId, orderId: order.Id), ct) == WalletPostResult.Posted;
    }

    private Task<List<long>> LockPartAsync(long orderId, long partId, CancellationToken ct) =>
        db.Database.SqlQuery<long>($"""
            SELECT Id AS Value FROM OrderParts WHERE OrderId = {orderId} AND Id = {partId} FOR UPDATE
            """).ToListAsync(ct);
}

public enum CancellationOutcome { Saved, NotFound, Unavailable, RestoreFailed }
public sealed record CancellationResult(CancellationOutcome Outcome, int CustomerId = 0);
public sealed record PendingCancellation(long Id, long OrderId, int OrderNumber, long PartId, int Sequence,
    string? ItemName, int Quantity, DateTimeOffset RequestedAt);
