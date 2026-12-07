using System.Globalization;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;

namespace Andhrimnir.Server;

internal static class CapacityEndpoints
{
    public static void MapCapacityEndpoints(this WebApplication app)
    {
        app.MapGet("/api/capacity", GetCapacity)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Keuken), nameof(UserRole.Beheer)));
    }

    private static async Task<IResult> GetCapacity(string slotStart, CapacityBookings bookings, CancellationToken ct)
    {
        if (DateTimeOffset.TryParse(slotStart, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var startsAt) &&
            await bookings.GetSlotAsync(startsAt, ct) is { } capacity)
            return Results.Ok(capacity);

        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["slotStart"] = ["Geef de starttijd van een geldig warm tijdslot op."]
        });
    }
}
