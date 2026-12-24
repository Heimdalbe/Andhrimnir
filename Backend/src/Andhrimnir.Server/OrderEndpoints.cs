using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Andhrimnir.Persistence;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Server.Realtime;

namespace Andhrimnir.Server;

internal static partial class OrderEndpoints
{
    public static void MapOrderEndpoints(this WebApplication app)
    {
        var orders = app.MapGroup("/api/orders").RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Klant)));
        orders.MapGet("", ListAsync);
        orders.MapPost("", ConfirmAsync);
        orders.MapGet("/{id:long:min(1)}", GetAsync);
    }

    private static async Task<IResult> ListAsync(HttpContext context, OrderCheckout checkout, CancellationToken ct)
    {
        if (!TryCustomerId(context, out var customerId))
            return Results.Unauthorized();

        context.Response.Headers.CacheControl = "no-store";
        var orders = await checkout.ListAsync(customerId, ct);
        return Results.Ok(orders.Select(Response));
    }

    private static async Task<IResult> GetAsync(long id, HttpContext context, OrderCheckout checkout, CancellationToken ct)
    {
        if (!TryCustomerId(context, out var customerId))
            return Results.Unauthorized();

        context.Response.Headers.CacheControl = "no-store";
        var order = await checkout.GetAsync(customerId, id, ct);
        return order is null ? Results.NotFound() : Results.Ok(Response(order));
    }

    private static async Task<IResult> ConfirmAsync(CheckoutInput input, HttpContext context, OrderCheckout checkout,
        CapacityBookings capacity, MenuUpdates menuUpdates, OrderUpdates orderUpdates, TimeProvider clock, CancellationToken ct)
    {
        if (!TryCustomerId(context, out var customerId))
            return Results.Unauthorized();

        var table = input.TableNumber?.Trim().ToUpperInvariant();
        var note = input.Note?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (input.ConfirmationKey == Guid.Empty)
            errors["confirmationKey"] = ["Geef een bevestigingssleutel op."];
        if (input.ExpectedTotalCoins is null or < 0)
            errors["expectedTotalCoins"] = ["Geef het verwachte totaal in hele HMDL Coins op."];
        if (input.Lines is not { Length: > 0 } || input.Lines.Any(line => line is null || line.MenuItemId <= 0 || line.Quantity <= 0))
            errors["lines"] = ["Kies minstens één product met een positief aantal."];
        if (table is { Length: > 0 } && (table.Length > 20 || !TableNumberPattern().IsMatch(table)))
            errors["tableNumber"] = ["Geef een geldig tafelnummer op, bijvoorbeeld 12 of A12."];
        if (note?.Length > 200)
            errors["note"] = ["De opmerking mag maximaal 200 tekens bevatten."];
        if (errors.Count != 0)
            return Results.ValidationProblem(errors);

        var lines = input.Lines!.Select(line => new CheckoutLine(line.MenuItemId, line.Quantity,
            line.SlotStart?.ToUniversalTime(), (line.Options ?? []).OrderBy(option => option.GroupId)
                .ThenBy(option => option.OptionId).ToArray())).ToArray();
        var request = new CheckoutRequest(input.ConfirmationKey, input.ExpectedTotalCoins!.Value, lines,
            string.IsNullOrEmpty(table) ? null : table, string.IsNullOrEmpty(note) ? null : note);
        context.Response.Headers.CacheControl = "no-store";
        var result = await checkout.ConfirmAsync(customerId, request, ct);
        if (result.Order is { } order)
        {
            if (result.Replayed)
                return Results.Ok(Response(order));

            await Task.WhenAll(menuUpdates.PublishAsync(), orderUpdates.PublishAsync(
                customerId.ToString(CultureInfo.InvariantCulture), order.Parts.Any(part => part.Status == OrderStatus.Klaar)));
            return Results.Created($"/api/orders/{order.Id}", Response(order));
        }

        if (result.Error == CheckoutError.CustomerUnavailable)
            return Results.Unauthorized();

        object? newPlan = null;
        if (result.Error == CheckoutError.SlotUnavailable)
        {
            var plan = await capacity.PlanAsync(lines.Select(line => new SlotPlanLine(line.MenuItemId, line.Quantity)).ToArray(),
                clock.GetUtcNow(), null, ct);
            if (plan.Error is null)
                newPlan = CapacityEndpoints.PlanResponse(plan);
        }

        var message = result.Error switch
        {
            CheckoutError.ConfirmationKeyReused => "Deze bevestigingssleutel hoort al bij een andere bestelling.",
            CheckoutError.OrderingClosed => "Bestellen is nu niet mogelijk.",
            CheckoutError.ItemUnavailable => "Dit product is niet meer beschikbaar in het gevraagde aantal.",
            CheckoutError.OptionsUnavailable => "Een gekozen optie is niet meer beschikbaar.",
            CheckoutError.SlotUnavailable => "Het tijdslot is niet meer beschikbaar. Controleer de nieuwe planning.",
            CheckoutError.InvalidTotal when result.LineNumber is { } lineNumber =>
                $"Bestellijn {lineNumber} moet in hele HMDL Coins passen. Pas het aantal of de opties aan.",
            CheckoutError.InvalidTotal => "Het totaal moet in hele HMDL Coins passen. Pas je mandje aan.",
            CheckoutError.PriceChanged => "De prijs is gewijzigd. Controleer het totaal opnieuw.",
            CheckoutError.InsufficientBalance => "Je hebt onvoldoende tegoed. Laad op bij de kassa.",
            _ => throw new InvalidOperationException("Unknown order confirmation result.")
        };
        return Results.Conflict(new { Error = result.Error.ToString(), Message = message, result.LineNumber, NewPlan = newPlan });
    }

    private static object Response(Order order) => new
    {
        order.Id, order.Number, order.TotalCoins, order.PlacedAt, order.Note,
        TableNumber = order.TableCode ?? order.TableNumber?.ToString(CultureInfo.InvariantCulture),
        Parts = order.Parts.OrderBy(part => part.Sequence).Select(part => new
        {
            part.Id, part.Sequence, PickupNumber = order.PickupNumber(part.Sequence),
            part.MenuItemId, part.ItemName, part.Quantity, part.UnitPrice, part.SlotStart, part.PickupAt,
            Status = part.Status.ToString(),
            Cancellation = part.Cancellations.OrderByDescending(value => value.Id).Select(value => new
            {
                value.Id,
                value.Reason,
                Status = (value.Status == CancellationStatus.InBehandeling && part.Status != OrderStatus.Nieuw
                    ? CancellationStatus.Vervallen : value.Status).ToString()
            }).FirstOrDefault(),
            Options = part.Options.OrderBy(option => option.GroupId).ThenBy(option => option.OptionId)
        })
    };

    private static bool TryCustomerId(HttpContext context, out int customerId) =>
        int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out customerId) && customerId > 0;

    [GeneratedRegex(@"^(?:[A-Z]+[0-9]+|0*[1-9][0-9]*)$")]
    private static partial Regex TableNumberPattern();
}

public sealed record CheckoutInput(Guid ConfirmationKey, int? ExpectedTotalCoins, CheckoutLineInput[]? Lines,
    string? TableNumber, string? Note);

public sealed record CheckoutLineInput(int MenuItemId, int Quantity, DateTimeOffset? SlotStart, MenuOptionSelection[]? Options);
