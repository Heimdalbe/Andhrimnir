namespace Andhrimnir.Domain;

public sealed class SlotBooking
{
    public DateTimeOffset SlotStart { get; private set; }
    public int DeviceId { get; private set; }
    public int BookedPlaceMinutes { get; private set; }
}
