namespace Andhrimnir.Server;

public sealed record EventScheduleInput(
    DateTimeOffset? OrderingStartsAt, DateTimeOffset? WarmOrderingEndsAt, DateTimeOffset? OrderingEndsAt,
    int SlotDurationMinutes = 15, int MinimumPreparationMinutes = 15);

public sealed record OrderingPauseInput(bool? Paused);

public sealed record DeviceInput(string? Name, int Count, int PlacesPerDevice, bool IsActive = true);
