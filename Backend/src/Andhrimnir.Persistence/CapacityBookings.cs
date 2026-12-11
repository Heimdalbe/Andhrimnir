using Andhrimnir.Domain;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence;

public sealed class CapacityBookings(AndhrimnirDbContext db)
{
    public async Task<SlotPlanResult> PlanAsync(IReadOnlyList<SlotPlanLine> lines, DateTimeOffset now,
        DateTimeOffset? desiredSlotStart, CancellationToken ct = default)
    {
        var settings = await db.EventSettings.AsNoTracking().SingleAsync(ct);
        var itemIds = lines.Select(line => line.MenuItemId).Distinct().ToArray();
        var items = await db.MenuItems.AsNoTracking().Where(item => itemIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, ct);
        var deviceIds = items.Values.Where(item => item.DeviceId.HasValue)
            .Select(item => item.DeviceId!.Value).Distinct().ToArray();
        var devices = await db.Devices.AsNoTracking().Where(device => deviceIds.Contains(device.Id))
            .ToDictionaryAsync(device => device.Id, ct);
        var bookings = await db.SlotBookings.AsNoTracking().Where(booking => deviceIds.Contains(booking.DeviceId) &&
                booking.SlotStart >= now && booking.SlotStart < settings.WarmOrderingEndsAt)
            .ToDictionaryAsync(booking => (booking.SlotStart, booking.DeviceId), booking => booking.BookedPlaceMinutes, ct);

        return SlotPlanner.Plan(settings, lines, items, devices, bookings, now, desiredSlotStart);
    }

    public async Task<SlotCapacity?> GetSlotAsync(DateTimeOffset startsAt, CancellationToken ct = default)
    {
        var settings = await db.EventSettings.AsNoTracking().SingleAsync(ct);
        if (CapacitySlot.FromStart(settings, startsAt) is not { } slot)
            return null;

        var devices = await db.Devices.AsNoTracking().OrderBy(device => device.Name).ThenBy(device => device.Id)
            .ToListAsync(ct);
        var booked = await db.SlotBookings.AsNoTracking().Where(booking => booking.SlotStart == slot.StartsAt)
            .ToDictionaryAsync(booking => booking.DeviceId, booking => booking.BookedPlaceMinutes, ct);

        var capacity = devices.Select(device => new DeviceCapacity(device.Id, device.Name,
            PlaceMinutes.ForDevice(device, settings.SlotDuration), booked.GetValueOrDefault(device.Id))).ToArray();
        return new SlotCapacity(slot.StartsAt, slot.EndsAt, capacity);
    }

    public async Task<bool> TryReserveAsync(int deviceId, DateTimeOffset startsAt, int placeMinutes,
        DateTimeOffset now, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(placeMinutes);
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Reserve capacity inside the order confirmation transaction.");

        var settings = await LockScheduleAsync(ct);
        if (CapacitySlot.FromStart(settings, startsAt) is not { } slot ||
            !settings.CanPlaceOrder(now, includesWarmFood: true) ||
            slot.StartsAt - now < settings.MinimumPreparationTime)
            return false;

        var device = await LockDeviceAsync(deviceId, ct);
        if (device is null)
            return false;

        var capacity = PlaceMinutes.ForDevice(device, settings.SlotDuration);
        if (placeMinutes > capacity)
            return false;

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO SlotBookings (SlotStart, DeviceId, BookedPlaceMinutes)
            VALUES ({slot.StartsAt.UtcDateTime}, {deviceId}, 0)
            ON DUPLICATE KEY UPDATE BookedPlaceMinutes = BookedPlaceMinutes
            """, ct);

        var updated = await db.SlotBookings
            .Where(booking => booking.SlotStart == slot.StartsAt && booking.DeviceId == deviceId &&
                booking.BookedPlaceMinutes <= capacity - placeMinutes)
            .ExecuteUpdateAsync(setters => setters.SetProperty(booking => booking.BookedPlaceMinutes,
                booking => booking.BookedPlaceMinutes + placeMinutes), ct);
        return updated == 1;
    }

    internal async Task<EventSettings> LockScheduleAsync(CancellationToken ct) =>
        (await db.EventSettings.FromSqlRaw("SELECT * FROM EventSettings WHERE Id = 1 FOR SHARE")
            .AsNoTracking().ToListAsync(ct)).Single();

    internal async Task<Device?> LockDeviceAsync(int deviceId, CancellationToken ct) =>
        (await db.Devices.FromSqlInterpolated($"SELECT * FROM Devices WHERE Id = {deviceId} FOR SHARE")
            .AsNoTracking().ToListAsync(ct)).SingleOrDefault();
}

public sealed record SlotCapacity(DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<DeviceCapacity> Devices);

public sealed record DeviceCapacity(int DeviceId, string Name, int TotalPlaceMinutes, int BookedPlaceMinutes)
{
    public int AvailablePlaceMinutes => Math.Max(0, TotalPlaceMinutes - BookedPlaceMinutes);
    public bool IsOverbooked => BookedPlaceMinutes > TotalPlaceMinutes;
}
