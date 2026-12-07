using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Server.Realtime;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Andhrimnir.Server;

internal static class MenuOptionEndpoints
{
    public static void MapMenuOptionEndpoints(this RouteGroupBuilder menu)
    {
        menu.MapPost("/items/{itemId:int}/option-quote", Quote);
        var admin = menu.MapGroup("").RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Beheer)));
        var options = admin.MapGroup("/options");
        options.MapGet("", GetOptions);
        options.MapGet("/{id:int}", GetOption);
        options.MapPost("", (MenuOptionInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct) =>
            SaveOption(null, input, db, updates, ct));
        options.MapPut("/{id:int}", SaveOption);
        options.MapDelete("/{id:int}", DeleteOption);
        options.MapPost("/{id:int}/restock", Restock);

        var groups = admin.MapGroup("/items/{itemId:int}/option-groups");
        groups.MapGet("/{groupId:int}", GetGroup);
        groups.MapPost("", (int itemId, MenuOptionGroupInput input, AndhrimnirDbContext db, MenuUpdates updates,
            CancellationToken ct) => SaveGroup(itemId, null, input, db, updates, ct));
        groups.MapPut("/{groupId:int}", SaveGroup);
        groups.MapDelete("/{groupId:int}", DeleteGroup);
    }

    private static async Task<IResult> GetOptions(AndhrimnirDbContext db, CancellationToken ct)
    {
        var options = await db.MenuOptions.AsNoTracking().OrderBy(option => option.Name).ThenBy(option => option.Id)
            .ToListAsync(ct);
        return Results.Ok(options.Select(OptionResponse));
    }

    private static async Task<IResult> GetOption(int id, AndhrimnirDbContext db, CancellationToken ct) =>
        await db.MenuOptions.FindAsync([id], ct) is { } option ? Results.Ok(OptionResponse(option)) : Results.NotFound();

    private static async Task<IResult> SaveOption(
        int? id, MenuOptionInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Name?.Trim() is not { Length: > 0 and <= 255 })
            errors["name"] = ["Geef een naam van maximaal 255 tekens op."];
        if (!MenuEndpoints.IsValidPrice(input.Surcharge))
            errors["surcharge"] = ["Geef een niet-negatieve meerprijs met maximaal twee decimalen op."];
        if (input.InitialStock < 0 || id is not null && input.InitialStock.HasValue)
            errors["initialStock"] = ["Geef alleen bij een nieuwe optie een niet-negatieve beginvoorraad op."];
        if (errors.Count != 0)
            return Results.ValidationProblem(errors);

        var option = id is null
            ? new MenuOption { Name = input.Name!.Trim(), StockOnHand = input.InitialStock }
            : await db.MenuOptions.FindAsync([id.Value], ct);
        if (option is null)
            return Results.NotFound();

        option.Name = input.Name!.Trim();
        option.Surcharge = input.Surcharge;
        if (id is null)
            db.MenuOptions.Add(option);
        await db.SaveChangesAsync(ct);
        await updates.PublishAsync();

        return id is null ? Results.Created($"/api/menu/options/{option.Id}", OptionResponse(option)) : Results.NoContent();
    }

    private static async Task<IResult> DeleteOption(
        int id, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        try
        {
            if (await db.MenuOptions.Where(option => option.Id == id).ExecuteDeleteAsync(ct) == 0)
                return Results.NotFound();
        }
        catch (MySqlException exception) when (exception.ErrorCode == MySqlErrorCode.RowIsReferenced2)
        {
            return Results.Conflict("Verwijder deze optie eerst uit de optiegroepen.");
        }

        await updates.PublishAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Restock(
        int id, MenuRestockInput input, MenuStock stock, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        if (input.Quantity < 1)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Geef een positief aantal op."] });
        if (!await stock.AddOptionAsync(id, input.Quantity, ct))
            return await db.MenuOptions.AnyAsync(option => option.Id == id, ct)
                ? Results.Conflict("Dit aantal past niet meer in de voorraad.")
                : Results.NotFound();

        await updates.PublishAsync();
        return Results.NoContent();
    }

    private static IQueryable<MenuOptionGroup> Groups(AndhrimnirDbContext db, int itemId) =>
        db.MenuOptionGroups.Where(group => group.MenuItemId == itemId);

    private static async Task<IResult> GetGroup(int itemId, int groupId, AndhrimnirDbContext db, CancellationToken ct)
    {
        var group = await Groups(db, itemId).AsNoTracking().Include(group => group.Options)
            .SingleOrDefaultAsync(group => group.Id == groupId, ct);
        return group is null ? Results.NotFound() : Results.Ok(GroupResponse(group));
    }

    private static async Task<IResult> SaveGroup(
        int itemId, int? groupId, MenuOptionGroupInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        var optionIds = input.OptionIds ?? [];
        var errors = new Dictionary<string, string[]>();
        if (input.Name?.Trim() is not { Length: > 0 and <= 255 })
            errors["name"] = ["Geef een naam van maximaal 255 tekens op."];
        if (input.MaxSelections < 1 || input.MaxSelections > optionIds.Length)
            errors["maxSelections"] = ["Kies een maximum van minstens één en hoogstens het aantal opties."];
        if (optionIds.Distinct().Count() != optionIds.Length)
            errors["optionIds"] = ["Een keuze mag maar één keer in dezelfde groep staan."];
        if (errors.Count != 0)
            return Results.ValidationProblem(errors);

        var options = await db.MenuOptions.Where(option => optionIds.Contains(option.Id)).ToListAsync(ct);
        if (options.Count != optionIds.Length)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["optionIds"] = ["Kies bestaande opties."] });

        if (groupId is null && !await db.MenuItems.AnyAsync(item => item.Id == itemId, ct))
            return Results.NotFound();

        var group = groupId is null
            ? new MenuOptionGroup { MenuItemId = itemId, Name = input.Name!.Trim() }
            : await Groups(db, itemId).Include(group => group.Options).SingleOrDefaultAsync(group => group.Id == groupId, ct);
        if (group is null)
            return Results.NotFound();

        group.Name = input.Name!.Trim();
        group.MaxSelections = input.MaxSelections;
        group.Options.RemoveAll(option => !optionIds.Contains(option.Id));
        group.Options.AddRange(options.Except(group.Options));
        if (groupId is null)
            db.MenuOptionGroups.Add(group);
        await db.SaveChangesAsync(ct);
        await updates.PublishAsync();

        return groupId is null
            ? Results.Created($"/api/menu/items/{itemId}/option-groups/{group.Id}", GroupResponse(group))
            : Results.NoContent();
    }

    private static async Task<IResult> DeleteGroup(
        int itemId, int groupId, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        if (await Groups(db, itemId).Where(group => group.Id == groupId).ExecuteDeleteAsync(ct) == 0)
            return Results.NotFound();

        await updates.PublishAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Quote(int itemId, MenuOptionQuoteInput input, AndhrimnirDbContext db, CancellationToken ct)
    {
        var item = await db.MenuItems.AsNoTracking().Include(item => item.OptionGroups).ThenInclude(group => group.Options)
            .SingleOrDefaultAsync(item => item.Id == itemId && item.IsActive, ct);
        if (item is null)
            return Results.NotFound();

        return item.PriceWithOptions(input.Selections ?? []) is { } price
            ? Results.Ok(new { UnitPrice = price })
            : Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["selections"] = ["Kies beschikbare opties binnen het maximum van elke groep."]
            });
    }

    internal static object GroupResponse(MenuOptionGroup group) => new
    {
        group.Id, group.Name, group.MaxSelections,
        Options = group.Options.OrderBy(option => option.Name).ThenBy(option => option.Id).Select(OptionResponse)
    };

    private static object OptionResponse(MenuOption option) => new
    {
        option.Id, option.Name, option.Surcharge, CurrentStock = option.StockOnHand, option.IsSoldOut
    };
}

public sealed record MenuOptionInput(string? Name, decimal Surcharge = 0, int? InitialStock = null);

public sealed record MenuOptionGroupInput(string? Name, int MaxSelections, int[]? OptionIds);

public sealed record MenuOptionQuoteInput(MenuOptionSelection[]? Selections);
