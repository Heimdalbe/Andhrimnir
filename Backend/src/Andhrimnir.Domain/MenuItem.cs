namespace Andhrimnir.Domain;

public sealed class MenuItem
{
    public int Id { get; private set; }
    public int CategoryId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string? PhotoFileName { get; set; }
    public int? DeviceId { get; set; }
    public int? PreparationMinutes { get; set; }
    public int? PlacesRequired { get; set; }
    public int InitialStock { get; set; }
    public bool IsActive { get; set; } = true;
    public List<MenuItemAllergen> Allergens { get; } = [];

    public void SetAllergens(IEnumerable<Allergen> allergens)
    {
        var selected = allergens.ToHashSet();
        Allergens.RemoveAll(entry => !selected.Remove(entry.Allergen));
        Allergens.AddRange(selected.Select(allergen => new MenuItemAllergen { Allergen = allergen }));
    }
}

public sealed class MenuItemAllergen
{
    public int MenuItemId { get; private set; }
    public required Allergen Allergen { get; init; }
}
