namespace Andhrimnir.Domain;

public static class PlaceMinutes
{
    public static int ForDevice(Device device, TimeSpan slotDuration)
    {
        if (!device.IsActive)
            return 0;

        var minutes = slotDuration.Ticks / TimeSpan.TicksPerMinute;
        var capacity = (decimal)device.Count * device.PlacesPerDevice * minutes;
        return (int)Math.Min(capacity, int.MaxValue);
    }

    public static int ForItem(MenuItem item, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        if (item.DeviceId is null)
            return 0;

        if (item.PlacesRequired is not > 0 || item.PreparationMinutes is not > 0)
            throw new InvalidOperationException("An item with a device must have positive space and preparation time.");

        return checked(item.PlacesRequired.Value * item.PreparationMinutes.Value * quantity);
    }
}
