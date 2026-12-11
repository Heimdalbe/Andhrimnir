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
        app.MapPost("/api/capacity/plan", Plan)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Klant), nameof(UserRole.Beheer)));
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

    private static async Task<IResult> Plan(SlotPlanInput input, CapacityBookings bookings, TimeProvider clock, CancellationToken ct)
    {
        if (input.Lines is not { Length: > 0 } lines || lines.Any(line => line.MenuItemId <= 0 || line.Quantity <= 0))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["lines"] = ["Kies minstens één product met een positief aantal."]
            });

        var plan = await bookings.PlanAsync(lines, clock.GetUtcNow(), input.DesiredSlotStart, ct);
        if (plan.Error is not { } error)
            return Results.Ok(PlanResponse(plan));

        var message = error switch
        {
            SlotPlanError.OrderingClosed => "Bestellen is nu niet mogelijk.",
            SlotPlanError.WarmOrderingClosed => "Warm eten bestellen is nu niet mogelijk.",
            SlotPlanError.UnavailableItem => "Dit product is momenteel niet beschikbaar.",
            SlotPlanError.LineTooLarge => "Deze bestellijn past niet in één slot. Verlaag het aantal.",
            SlotPlanError.InvalidDesiredSlot => "Kies een geldig tijdslot na de minimale voorbereidingstijd.",
            SlotPlanError.InvalidLines => "Kies minstens één product met een positief aantal.",
            SlotPlanError.SearchLimitReached => "Deze combinatie kon niet automatisch worden ingedeeld. Probeer minder bestellijnen of kies een ander tijdslot.",
            _ => "Er is onvoldoende vrije capaciteit. Kies een ander tijdslot of verlaag het aantal."
        };
        var detail = new { Error = error.ToString(), Message = message, plan.LineNumber };
        return error is SlotPlanError.InvalidDesiredSlot or SlotPlanError.InvalidLines
            ? Results.BadRequest(detail)
            : Results.Conflict(detail);
    }

    internal static object PlanResponse(SlotPlanResult plan) => new
    {
        Lines = plan.Lines.Select(line => new
        {
            line.LineNumber, line.MenuItemId, line.Quantity, line.SlotStart, line.PickupAt,
            Status = line.Status.ToString()
        })
    };
}

public sealed record SlotPlanInput(SlotPlanLine[]? Lines, DateTimeOffset? DesiredSlotStart = null);
