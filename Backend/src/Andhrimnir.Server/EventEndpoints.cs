using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class EventEndpoints
{
    private const int MaxDurationMinutes = 838 * 60 + 59;

    public static void MapEventEndpoints(this WebApplication app)
    {
        var settings = app.MapGroup("/api/event-settings")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Kassa), nameof(UserRole.Beheer)));

        settings.MapGet("", GetSettings);
        settings.MapPut("", SaveSchedule);
        settings.MapPut("/ordering-paused", SetOrderingPaused);

        var devices = app.MapGroup("/api/devices")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Keuken), nameof(UserRole.Beheer)));

        devices.MapGet("", GetDevices);
        devices.MapGet("/{id:int}", GetDevice);
        devices.MapPost("", AddDevice);
        devices.MapPut("/{id:int}", SaveDevice);
    }

    private static async Task<IResult> GetSettings(AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        var settings = await db.EventSettings.AsNoTracking().SingleAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        return Results.Ok(new
        {
            settings.OrderingStartsAt,
            settings.WarmOrderingEndsAt,
            settings.OrderingEndsAt,
            SlotDurationMinutes = (int)settings.SlotDuration.TotalMinutes,
            MinimumPreparationMinutes = (int)settings.MinimumPreparationTime.TotalMinutes,
            settings.OrderingPaused,
            AcceptingOrders = settings.CanPlaceOrder(now),
            AcceptingWarmOrders = settings.CanPlaceOrder(now, includesWarmFood: true)
        });
    }

    private static async Task<IResult> SaveSchedule(EventScheduleInput input, AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        if (input.OrderingStartsAt is not { } start || input.WarmOrderingEndsAt is not { } warmEnd ||
            input.OrderingEndsAt is not { } end || start.ToUnixTimeSeconds() >= warmEnd.ToUnixTimeSeconds() ||
            warmEnd.ToUnixTimeSeconds() > end.ToUnixTimeSeconds())
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["orderingWindow"] = ["Geef een start, einde warm eten en einde bestellen in chronologische volgorde op."]
            });
        }

        if (input.SlotDurationMinutes is < 1 or > MaxDurationMinutes ||
            input.MinimumPreparationMinutes is < 0 or > MaxDurationMinutes)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["duration"] = ["De slotduur moet positief zijn en de voorbereidingstijd mag niet negatief zijn. Beide moeten binnen het TIME-bereik vallen."]
            });
        }

        var startsAt = DateTimeOffset.FromUnixTimeSeconds(start.ToUnixTimeSeconds());
        var warmEndsAt = DateTimeOffset.FromUnixTimeSeconds(warmEnd.ToUnixTimeSeconds());
        var endsAt = DateTimeOffset.FromUnixTimeSeconds(end.ToUnixTimeSeconds());
        var slotDuration = TimeSpan.FromMinutes(input.SlotDurationMinutes);
        var preparationTime = TimeSpan.FromMinutes(input.MinimumPreparationMinutes);

        await db.EventSettings.ExecuteUpdateAsync(update => update
            .SetProperty(settings => settings.OrderingStartsAt, startsAt)
            .SetProperty(settings => settings.WarmOrderingEndsAt, warmEndsAt)
            .SetProperty(settings => settings.OrderingEndsAt, endsAt)
            .SetProperty(settings => settings.SlotDuration, slotDuration)
            .SetProperty(settings => settings.MinimumPreparationTime, preparationTime), cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> SetOrderingPaused(OrderingPauseInput input, AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        if (input.Paused is not { } paused)
            return Results.BadRequest("Geef op of bestellen gepauzeerd is.");

        await db.EventSettings.ExecuteUpdateAsync(update =>
            update.SetProperty(settings => settings.OrderingPaused, paused), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetDevices(AndhrimnirDbContext db, CancellationToken cancellationToken) =>
        Results.Ok(await db.Devices.AsNoTracking().OrderBy(device => device.Name).ThenBy(device => device.Id)
            .ToListAsync(cancellationToken));

    private static async Task<IResult> GetDevice(int id, AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(device => device.Id == id, cancellationToken);
        return device is null ? Results.NotFound() : Results.Ok(device);
    }

    private static async Task<IResult> AddDevice(DeviceInput input, AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        if (ValidateDevice(input) is { } validationError)
            return validationError;

        var device = new Device { Name = input.Name!.Trim() };
        ApplyDeviceInput(device, input);
        db.Devices.Add(device);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/devices/{device.Id}", device);
    }

    private static async Task<IResult> SaveDevice(int id, DeviceInput input, AndhrimnirDbContext db, CancellationToken cancellationToken)
    {
        if (ValidateDevice(input) is { } validationError)
            return validationError;

        var device = await db.Devices.FindAsync([id], cancellationToken);
        if (device is null)
            return Results.NotFound();

        ApplyDeviceInput(device, input);
        await db.SaveChangesAsync(cancellationToken);
        return Results.NoContent();
    }

    private static IResult? ValidateDevice(DeviceInput input)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 255)
            errors["name"] = ["Geef een naam van maximaal 255 tekens op."];
        if (input.Count < 0)
            errors["count"] = ["Het aantal toestellen mag niet negatief zijn."];
        if (input.PlacesPerDevice < 1)
            errors["placesPerDevice"] = ["Een toestel moet minstens één plaats hebben."];

        return errors.Count == 0 ? null : Results.ValidationProblem(errors);
    }

    private static void ApplyDeviceInput(Device device, DeviceInput input)
    {
        device.Name = input.Name!.Trim();
        device.Count = input.Count;
        device.PlacesPerDevice = input.PlacesPerDevice;
        device.IsActive = input.IsActive;
    }

    private sealed record EventScheduleInput(
        DateTimeOffset? OrderingStartsAt, DateTimeOffset? WarmOrderingEndsAt, DateTimeOffset? OrderingEndsAt,
        int SlotDurationMinutes = 15, int MinimumPreparationMinutes = 15);

    private sealed record OrderingPauseInput(bool? Paused);
    private sealed record DeviceInput(string? Name, int Count, int PlacesPerDevice, bool IsActive = true);
}
