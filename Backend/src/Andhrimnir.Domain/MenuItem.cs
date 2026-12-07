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
    public int? StockOnHand { get; private set; }
    public bool IsPaused { get; set; }
    public bool IsActive { get; set; } = true;
    public List<MenuItemAllergen> Allergens { get; } = [];
    public List<MenuOptionGroup> OptionGroups { get; } = [];
    public int CurrentStock => StockOnHand ?? InitialStock;
    public bool IsSoldOut => CurrentStock == 0;

    public decimal? PriceWithOptions(IEnumerable<MenuOptionSelection> selections)
    {
        var price = Price;
        var quantities = new Dictionary<int, int>();
        foreach (var selectionGroup in selections.GroupBy(selection => selection.GroupId))
        {
            var group = OptionGroups.Find(group => group.Id == selectionGroup.Key);
            var optionIds = selectionGroup.Select(selection => selection.OptionId).ToArray();
            if (group is null || optionIds.Length > group.MaxSelections ||
                optionIds.Distinct().Count() != optionIds.Length)
                return null;

            foreach (var optionId in optionIds)
            {
                var option = group.Options.Find(option => option.Id == optionId);
                var quantity = quantities.GetValueOrDefault(optionId) + 1;
                if (option is null || option.StockOnHand < quantity)
                    return null;

                quantities[optionId] = quantity;
                price += option.Surcharge;
            }
        }

        return price;
    }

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
