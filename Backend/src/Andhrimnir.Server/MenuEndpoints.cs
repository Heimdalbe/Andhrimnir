using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Server.Realtime;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Andhrimnir.Server;

internal static class MenuEndpoints
{
    private static readonly string[] ManagementRoles = [nameof(UserRole.Keuken), nameof(UserRole.Beheer)];
    private static readonly string[] MenuRoles = [nameof(UserRole.Klant), .. ManagementRoles];

    public static void MapMenuEndpoints(this WebApplication app)
    {
        var menu = app.MapGroup("/api/menu").RequireAuthorization(policy =>
            policy.RequireRole(MenuRoles));
        var management = menu.MapGroup("").RequireAuthorization(policy => policy.RequireRole(ManagementRoles));
        app.MapHub<MenuUpdatesHub>("/hubs/menu-updates").RequireAuthorization(policy => policy.RequireRole(MenuRoles));
        menu.MapMenuOptionEndpoints();

        menu.MapGet("", GetMenu);
        menu.MapGet("/categories/{id:int}", GetCategory);
        menu.MapGet("/items/{id:int}", GetItem);
        menu.MapGet("/allergens", () => Enum.GetNames<Allergen>());

        management.MapPost("/categories", (MenuCategoryInput input, AndhrimnirDbContext db, CancellationToken ct) =>
            SaveCategory(null, input, db, ct));
        management.MapPut("/categories/{id:int}", SaveCategory);
        management.MapDelete("/categories/{id:int}", DeleteCategory);
        management.MapPost("/items", (MenuItemInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct) =>
            SaveItem(null, input, db, updates, ct));
        management.MapPut("/items/{id:int}", SaveItem);
        management.MapPut("/items/{id:int}/pause", SetPause);
        management.MapPost("/items/{id:int}/restock", Restock)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Beheer)));
        management.MapDelete("/items/{id:int}", MenuPhotoEndpoints.DeleteItem);
        menu.MapGet("/items/{id:int}/photo", MenuPhotoEndpoints.GetPhoto);
        management.MapPut("/items/{id:int}/photo", MenuPhotoEndpoints.SavePhoto);
        management.MapDelete("/items/{id:int}/photo", MenuPhotoEndpoints.DeletePhoto);
    }

    internal static bool CanManage(ClaimsPrincipal user) => ManagementRoles.Any(user.IsInRole);

    private static IQueryable<MenuCategory> Categories(AndhrimnirDbContext db, ClaimsPrincipal user)
    {
        var canManage = CanManage(user);
        return db.MenuCategories.AsNoTracking().AsSplitQuery()
            .Where(category => canManage || category.Items.Any(item => item.IsActive))
            .Include(category => category.Items.Where(item => canManage || item.IsActive)
                .OrderBy(item => item.Name).ThenBy(item => item.Id))
            .ThenInclude(item => item.Allergens)
            .Include(category => category.Items).ThenInclude(item => item.OptionGroups).ThenInclude(group => group.Options);
    }

    private static async Task<IResult> GetMenu(ClaimsPrincipal user, AndhrimnirDbContext db, CancellationToken ct)
    {
        var categories = await Categories(db, user).OrderBy(category => category.SortOrder)
            .ThenBy(category => category.Id).ToListAsync(ct);
        return Results.Ok(categories.Select(CategoryResponse));
    }

    private static async Task<IResult> GetCategory(
        int id, ClaimsPrincipal user, AndhrimnirDbContext db, CancellationToken ct)
    {
        var category = await Categories(db, user).SingleOrDefaultAsync(category => category.Id == id, ct);
        return category is null ? Results.NotFound() : Results.Ok(CategoryResponse(category));
    }

    private static async Task<IResult> GetItem(int id, ClaimsPrincipal user, AndhrimnirDbContext db, CancellationToken ct)
    {
        var canManage = CanManage(user);
        var item = await db.MenuItems.AsNoTracking().AsSplitQuery()
            .Include(item => item.Allergens)
            .Include(item => item.OptionGroups).ThenInclude(group => group.Options)
            .SingleOrDefaultAsync(item => item.Id == id && (canManage || item.IsActive), ct);
        return item is null ? Results.NotFound() : Results.Ok(ItemResponse(item));
    }

    private static async Task<IResult> SaveCategory(
        int? id, MenuCategoryInput input, AndhrimnirDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Name?.Trim() is not { Length: > 0 and <= 255 })
            errors["name"] = ["Geef een naam van maximaal 255 tekens op."];
        if (input.SortOrder < 0)
            errors["sortOrder"] = ["De volgorde mag niet negatief zijn."];
        if (errors.Count != 0)
            return Results.ValidationProblem(errors);

        var category = id is null
            ? new MenuCategory { Name = input.Name!.Trim() }
            : await db.MenuCategories.FindAsync([id.Value], ct);
        if (category is null)
            return Results.NotFound();

        category.Name = input.Name!.Trim();
        category.SortOrder = input.SortOrder;
        if (id is null)
            db.MenuCategories.Add(category);
        await db.SaveChangesAsync(ct);

        return id is null
            ? Results.Created($"/api/menu/categories/{category.Id}", new { category.Id, category.Name, category.SortOrder })
            : Results.NoContent();
    }

    private static async Task<IResult> DeleteCategory(int id, AndhrimnirDbContext db, CancellationToken ct)
    {
        try
        {
            var affected = await db.MenuCategories.Where(category => category.Id == id).ExecuteDeleteAsync(ct);
            return affected == 0 ? Results.NotFound() : Results.NoContent();
        }
        catch (MySqlException exception) when (exception.ErrorCode == MySqlErrorCode.RowIsReferenced2)
        {
            return Results.Conflict("Verplaats of verwijder eerst de items in deze categorie.");
        }
    }

    private static async Task<IResult> SaveItem(
        int? id, MenuItemInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        var item = id is null
            ? new MenuItem { Name = string.Empty }
            : await db.MenuItems.Include(item => item.Allergens).SingleOrDefaultAsync(item => item.Id == id.Value, ct);
        if (item is null)
            return Results.NotFound();

        var errors = await ValidateItem(input, db, ct);
        if (errors.Count != 0)
            return Results.ValidationProblem(errors);

        item.CategoryId = input.CategoryId;
        item.Name = input.Name!.Trim();
        item.Description = input.Description?.Trim();
        item.Price = input.Price!.Value;
        item.InitialStock = input.InitialStock;
        item.IsActive = input.IsActive;
        item.DeviceId = input.DeviceId;
        item.PlacesRequired = input.PlacesRequired;
        item.PreparationMinutes = input.PreparationMinutes;
        item.SetAllergens(input.Allergens ?? []);
        if (id is null)
            db.MenuItems.Add(item);
        await db.SaveChangesAsync(ct);
        await updates.PublishAsync();

        return id is null
            ? Results.Created($"/api/menu/items/{item.Id}", ItemResponse(item))
            : Results.NoContent();
    }

    private static async Task<IResult> SetPause(
        int id, MenuPauseInput input, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        if (input.IsPaused is not { } isPaused)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["isPaused"] = ["Kies pauzeren of hervatten."] });

        var item = await db.MenuItems.FindAsync([id], ct);
        if (item is null)
            return Results.NotFound();

        if (item.IsPaused != isPaused)
        {
            item.IsPaused = isPaused;
            await db.SaveChangesAsync(ct);
            await updates.PublishAsync();
        }

        return Results.NoContent();
    }

    private static async Task<IResult> Restock(
        int id, MenuRestockInput input, MenuStock stock, AndhrimnirDbContext db, MenuUpdates updates, CancellationToken ct)
    {
        if (input.Quantity < 1)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Geef een positief aantal op."] });

        if (!await stock.AddAsync(id, input.Quantity, ct))
            return await db.MenuItems.AnyAsync(item => item.Id == id, ct)
                ? Results.Conflict("Dit aantal past niet meer in de voorraad.")
                : Results.NotFound();

        await updates.PublishAsync();
        return Results.NoContent();
    }

    private static async Task<Dictionary<string, string[]>> ValidateItem(
        MenuItemInput input, AndhrimnirDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Name?.Trim() is not { Length: > 0 and <= 255 })
            errors["name"] = ["Geef een naam van maximaal 255 tekens op."];
        if (input.Description?.Trim().Length > 255)
            errors["description"] = ["De omschrijving mag maximaal 255 tekens bevatten."];
        if (input.Price is not { } price || !IsValidPrice(price))
            errors["price"] = ["Geef een niet-negatieve prijs in euro met maximaal twee decimalen op."];
        if (input.InitialStock < 0)
            errors["initialStock"] = ["De beginvoorraad mag niet negatief zijn."];
        if (input.Allergens?.Any(allergen => !Enum.IsDefined(allergen)) == true)
            errors["allergens"] = ["Kies uit de opgegeven allergenen."];
        if (!await db.MenuCategories.AnyAsync(category => category.Id == input.CategoryId, ct))
            errors["categoryId"] = ["Kies een bestaande categorie."];

        if (input.DeviceId is not { } deviceId)
        {
            if (input.PreparationMinutes.HasValue || input.PlacesRequired.HasValue)
                errors["deviceId"] = ["Laat de bereidingstijd en plekinname leeg voor een item zonder toestel."];
            return errors;
        }

        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(device => device.Id == deviceId, ct);
        if (device is null)
        {
            errors["deviceId"] = ["Kies een bestaand toestel."];
            return errors;
        }

        if (input.PlacesRequired is not { } places || places < 1 || places > device.PlacesPerDevice)
            errors["placesRequired"] = ["De plekinname moet positief zijn en op één toestel passen."];

        var slot = await db.EventSettings.Select(settings => settings.SlotDuration).SingleAsync(ct);
        if (input.PreparationMinutes is not { } minutes || minutes < 1 || TimeSpan.FromMinutes(minutes) > slot)
            errors["preparationMinutes"] = ["De bereidingstijd moet positief zijn en binnen één tijdslot passen."];

        return errors;
    }

    internal static bool IsValidPrice(decimal price) =>
        price is >= 0 and <= 99_999_999.99m && decimal.Round(price, 2) == price;

    private static object CategoryResponse(MenuCategory category) => new
    {
        category.Id, category.Name, category.SortOrder,
        Items = category.Items.Select(ItemResponse)
    };

    private static object ItemResponse(MenuItem item) => new
    {
        item.Id, item.CategoryId, item.Name, item.Description, item.Price, item.DeviceId,
        item.PreparationMinutes, item.PlacesRequired, item.InitialStock, item.IsActive,
        item.CurrentStock, item.IsSoldOut, item.IsPaused,
        Allergens = item.Allergens.OrderBy(entry => entry.Allergen).Select(entry => entry.Allergen),
        OptionGroups = item.OptionGroups.OrderBy(group => group.Id).Select(MenuOptionEndpoints.GroupResponse),
        PhotoUrl = item.PhotoFileName is null ? null : $"/api/menu/items/{item.Id}/photo"
    };
}
