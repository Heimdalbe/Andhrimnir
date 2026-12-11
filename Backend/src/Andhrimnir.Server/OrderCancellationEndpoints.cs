using System.Globalization;
using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Server.Realtime;

namespace Andhrimnir.Server;

internal static class OrderCancellationEndpoints
{
    public static void MapOrderCancellationEndpoints(this WebApplication app)
    {
        app.MapPost("/api/orders/{orderId:long}/cancellation-requests", RequestAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Klant)));

        var staff = app.MapGroup("/api/order-cancellations")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Keuken), nameof(UserRole.Beheer)));
        staff.MapGet("", (OrderCancellations orders, CancellationToken ct) => orders.ListAsync(ct));
        staff.MapPost("/{partId:long}/decision", DecideAsync);
    }

    private static async Task<IResult> RequestAsync(long orderId, RequestInput input, ClaimsPrincipal user,
        OrderCancellations orders, OrderUpdates updates, CancellationToken ct)
    {
        if (input.PartIds is not { Length: > 0 } ids || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            return Results.BadRequest(new { Message = "Kies één of meer geldige deelbestellingen." });
        if (!TryActor(user, out var actor)) return Results.Unauthorized();

        var result = await orders.RequestAsync(orderId, actor, ids, ct);
        if (result.Outcome == CancellationOutcome.Saved)
            await updates.PublishAsync(result.CustomerId.ToString(CultureInfo.InvariantCulture), false);
        return Reply(result);
    }

    private static async Task<IResult> DecideAsync(long partId, DecisionInput input, ClaimsPrincipal user,
        OrderCancellations orders, OrderUpdates updates, MenuUpdates menu, CancellationToken ct)
    {
        var reason = input.Reason?.Trim();
        if (input.Approve is null || input.RequestId is <= 0 || reason?.Length > 200 ||
            input.Approve.Value && string.IsNullOrEmpty(reason) || !input.Approve.Value && input.RequestId is null)
            return Results.BadRequest(new { Message = "Kies een geldige beslissing en geef bij annuleren een reden op (max. 200 tekens)." });
        if (!TryActor(user, out var actor)) return Results.Unauthorized();

        var result = await orders.DecideAsync(partId, input.RequestId, input.Approve.Value, actor, reason, ct);
        if (result.Outcome == CancellationOutcome.Saved)
        {
            await updates.PublishAsync(result.CustomerId.ToString(CultureInfo.InvariantCulture), false);
            if (input.Approve.Value) await menu.PublishAsync();
        }

        return Reply(result);
    }

    private static IResult Reply(CancellationResult result) => result.Outcome switch
    {
        CancellationOutcome.Saved => Results.NoContent(),
        CancellationOutcome.NotFound => Results.NotFound(),
        CancellationOutcome.Unavailable => Results.Conflict(new { Message = "Deze deelbestelling of aanvraag kan niet meer worden geannuleerd." }),
        _ => Results.Conflict(new { Message = "De terugbetaling is niet gelukt. De bestelling is ongewijzigd." })
    };

    private static bool TryActor(ClaimsPrincipal user, out int id) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out id) && id > 0;

    public sealed record RequestInput(long[]? PartIds);
    public sealed record DecisionInput(long? RequestId, bool? Approve, string? Reason);
}
