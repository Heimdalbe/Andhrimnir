using Andhrimnir.Domain.Orders;

namespace Andhrimnir.Domain;

public static class SlotPlanner
{
    public static SlotPlanResult Plan(EventSettings settings, IReadOnlyList<SlotPlanLine> lines,
        IReadOnlyDictionary<int, MenuItem> items, IReadOnlyDictionary<int, Device> devices,
        IReadOnlyDictionary<(DateTimeOffset SlotStart, int DeviceId), int> bookings, DateTimeOffset now,
        DateTimeOffset? desiredSlotStart = null)
    {
        if (lines.Count == 0 || lines.Any(line => line.MenuItemId <= 0 || line.Quantity <= 0))
            return new([], SlotPlanError.InvalidLines);
        if (!settings.CanPlaceOrder(now))
            return new([], SlotPlanError.OrderingClosed);

        now = now.ToUniversalTime();
        var planned = new PlannedOrderLine[lines.Count];
        var warm = new List<WarmLine>();
        var capacities = new Dictionary<int, int>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var number = index + 1;
            if (!items.TryGetValue(line.MenuItemId, out var item) || !item.IsActive || item.IsPaused)
                return new([], SlotPlanError.UnavailableItem, number);

            planned[index] = new(number, line.MenuItemId, line.Quantity, null, now, null, 0);
            if (item.DeviceId is not { } deviceId)
                continue;

            if (!settings.CanPlaceOrder(now, includesWarmFood: true))
                return new([], SlotPlanError.WarmOrderingClosed);
            if (!devices.TryGetValue(deviceId, out var device) || !device.IsActive || device.Count <= 0 ||
                item.PlacesRequired is not > 0 || item.PlacesRequired > device.PlacesPerDevice ||
                item.PreparationMinutes is not > 0 || item.PreparationMinutes > settings.SlotDuration.TotalMinutes)
                return new([], SlotPlanError.UnavailableItem, number);

            var capacity = PlaceMinutes.ForDevice(device, settings.SlotDuration);
            if (!TryGetDemand(item, line.Quantity, capacity, out var demand))
                return new([], SlotPlanError.LineTooLarge, number);
            capacities[deviceId] = capacity;
            warm.Add(new(index, deviceId, demand));
        }

        if (warm.Count == 0)
            return new(planned);

        if (settings.MinimumPreparationTime > DateTimeOffset.MaxValue - now)
            return new([], SlotPlanError.NoCapacity);
        var earliest = now + settings.MinimumPreparationTime;
        if (desiredSlotStart is { } desired &&
            (desired < earliest || CapacitySlot.FromStart(settings, desired) is null))
            return new([], SlotPlanError.InvalidDesiredSlot);

        var slots = CapacitySlot.FromEarliest(settings, desiredSlotStart ?? earliest);
        var byDevice = warm.GroupBy(line => line.DeviceId).ToArray();
        var totals = byDevice
            .ToDictionary(group => group.Key, group => group.Sum(line => (long)line.Demand));
        if (totals.All(total => total.Value <= capacities[total.Key]))
        {
            foreach (var slot in slots)
            {
                if (!totals.All(total => total.Value <= Available(slot, total.Key)))
                    continue;

                foreach (var line in warm)
                    Assign(line, slot);
                return new(planned);
            }
        }

        var checksLeft = SlotPacking.SearchLimit;
        foreach (var group in byDevice)
        {
            var deviceLines = group.OrderByDescending(line => line.Demand).ToArray();
            var demands = deviceLines.Select(line => line.Demand).ToArray();
            var availability = slots.Select(slot => (slot, Available(slot, group.Key)));
            var assignment = SlotPacking.Find(demands, availability, ref checksLeft);
            if (assignment is null)
                return new([], checksLeft == 0 ? SlotPlanError.SearchLimitReached : SlotPlanError.NoCapacity);

            for (var index = 0; index < deviceLines.Length; index++)
                Assign(deviceLines[index], assignment[index]);
        }

        return new(planned);

        int Available(CapacitySlot slot, int deviceId) =>
            Math.Max(0, capacities[deviceId] - bookings.GetValueOrDefault((slot.StartsAt, deviceId)));

        void Assign(WarmLine line, CapacitySlot slot) => planned[line.Index] = planned[line.Index] with
        {
            SlotStart = slot.StartsAt,
            PickupAt = slot.EndsAt,
            DeviceId = line.DeviceId,
            PlaceMinutes = line.Demand
        };
    }

    private static bool TryGetDemand(MenuItem item, int quantity, int capacity, out int demand)
    {
        var perUnit = (long)item.PlacesRequired!.Value * item.PreparationMinutes!.Value;
        if (perUnit > capacity / quantity)
        {
            demand = 0;
            return false;
        }

        demand = PlaceMinutes.ForItem(item, quantity);
        return true;
    }

    private readonly record struct WarmLine(int Index, int DeviceId, int Demand);
}

public readonly record struct SlotPlanLine(int MenuItemId, int Quantity);

public sealed record PlannedOrderLine(int LineNumber, int MenuItemId, int Quantity, DateTimeOffset? SlotStart,
    DateTimeOffset PickupAt, int? DeviceId, int PlaceMinutes)
{
    public OrderStatus Status => SlotStart.HasValue ? OrderStatus.Nieuw : OrderStatus.Klaar;
}

public sealed record SlotPlanResult(IReadOnlyList<PlannedOrderLine> Lines, SlotPlanError? Error = null, int? LineNumber = null);

public enum SlotPlanError
{
    InvalidLines,
    OrderingClosed,
    WarmOrderingClosed,
    UnavailableItem,
    LineTooLarge,
    InvalidDesiredSlot,
    NoCapacity,
    SearchLimitReached
}
