using Andhrimnir.Domain;

namespace Andhrimnir.Server;

public sealed record MenuCategoryInput(string? Name, int SortOrder);

public sealed record MenuItemInput(
    string? Name, int CategoryId, string? Description, decimal? Price, Allergen[]? Allergens,
    int? DeviceId, int? PreparationMinutes, int? PlacesRequired, int InitialStock, bool IsActive = true);

public sealed record MenuRestockInput(int Quantity);

public sealed record MenuPauseInput(bool? IsPaused);
