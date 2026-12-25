using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Andhrimnir.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class KitchenEndpoints
{
    public static void MapKitchenEndpoints(this WebApplication app)
    {
        app.MapGet("/api/kitchen/orders", ListAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Keuken), nameof(UserRole.Beheer)));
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
                               part.Id, part.OrderId, order.Number, part.Sequence, PartCount = order.Parts.Count,
                               customer.Nickname, TableNumber = order.TableCode ?? order.TableNumber.ToString(),
                               order.Note, order.PlacedAt, part.SlotStart, part.PickupAt,
                               Status = part.Status.ToString(), part.ItemName, part.Quantity,
                               HasDevice = part.DeviceId != null, PreparationMinutes = item.PreparationMinutes,
                               Options = part.Options.OrderBy(option => option.GroupId).ThenBy(option => option.OptionId)
                                   .Select(option => option.Name).ToList()
                           }).ToListAsync(ct);
        return Results.Ok(parts);
    }
}
