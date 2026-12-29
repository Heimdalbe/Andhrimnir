using System.Globalization;
using System.Security.Claims;
using Andhrimnir.Server.Realtime;
using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Andhrimnir.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class KitchenEndpoints
{
    public static void MapKitchenEndpoints(this WebApplication app)
    {
        var kitchen = app.MapGroup("/api/kitchen/orders")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Keuken), nameof(UserRole.Beheer)));
        kitchen.MapGet("", ListAsync);
        kitchen.MapPost("/{partId:long}/status", ChangeStatusAsync);
    }

    private static async Task<IResult> ListAsync(AndhrimnirDbContext db, HttpContext context, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var parts = await (from order in db.Orders
                           join customer in db.Users on order.CustomerId equals customer.Id
                           from part in order.Parts
                           join product in db.MenuItems on part.MenuItemId equals product.Id into products
                           from item in products.DefaultIfEmpty()
                           where part.Status != OrderStatus.Geannuleerd
                           orderby part.SlotStart ?? order.PlacedAt, order.PlacedAt, order.Id, part.Sequence
                           select new
                           {
                               part.Id, part.OrderId, part.Revision,
                               RequestId = part.Cancellations.Where(c => c.Status == CancellationStatus.InBehandeling)
                                   .Select(c => (long?)c.Id).FirstOrDefault(),
                               order.Number, part.Sequence, PartCount = order.Parts.Count,
                               customer.Nickname, TableNumber = order.TableCode ?? order.TableNumber.ToString(),
                               order.Note, order.PlacedAt, part.SlotStart, part.PickupAt,
                               Status = part.Status.ToString(), part.ItemName, part.Quantity,
                               HasDevice = part.DeviceId != null, PreparationMinutes = item.PreparationMinutes,
                               Options = part.Options.OrderBy(option => option.GroupId).ThenBy(option => option.OptionId)
                                   .Select(option => option.Name).ToList()
                           }).ToListAsync(ct);
        return Results.Ok(parts);
    }

    private static async Task<IResult> ChangeStatusAsync(long partId, StatusInput input, ClaimsPrincipal user,
        AndhrimnirDbContext db, TimeProvider clock, OrderUpdates updates, CancellationToken ct)
    {
        if (!int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor <= 0)
            return Results.Unauthorized();
        if (input.Status is not ("Nieuw" or "Bezig" or "Klaar") || input.Revision < 1)
            return Results.BadRequest();

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.SqlQuery<long>($"SELECT Id AS Value FROM OrderParts WHERE Id = {partId} FOR UPDATE")
            .ToListAsync(ct);
        var part = await db.Set<OrderPart>().Include(p => p.Cancellations).SingleOrDefaultAsync(p => p.Id == partId, ct);
        if (part is null) return Results.NotFound();

        var previous = part.Status;
        if (part.Revision != input.Revision || previous == OrderStatus.Afgehaald ||
            part.Cancellations.Any(c => c.Status == CancellationStatus.InBehandeling) ||
            !part.TryChangeStatus(Enum.Parse<OrderStatus>(input.Status), actor, clock.GetUtcNow()))
            return Results.Conflict(new { Message = "Controleer de actuele status en eventuele annulatieaanvraag." });

        var customer = await db.Orders.Where(o => o.Id == part.OrderId).Select(o => o.CustomerId).SingleAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await updates.PublishAsync(customer.ToString(CultureInfo.InvariantCulture),
            previous == OrderStatus.Klaar || part.Status == OrderStatus.Klaar);
        return Results.NoContent();
    }

    public sealed record StatusInput(string? Status, int Revision);
}
