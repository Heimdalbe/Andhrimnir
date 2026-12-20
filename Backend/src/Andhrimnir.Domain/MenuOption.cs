namespace Andhrimnir.Domain;

public sealed class MenuOption
{
    public int Id { get; private set; }
    public required string Name { get; set; }
    public decimal Surcharge { get; set; }
    public int? StockOnHand { get; init; }
    public bool IsSoldOut => StockOnHand == 0;
}

public sealed class MenuOptionGroup
{
    public int Id { get; private set; }
    public int MenuItemId { get; set; }
    public required string Name { get; set; }
    public int MaxSelections { get; set; }
    public List<MenuOption> Options { get; } = [];
}

public readonly record struct MenuOptionSelection(int GroupId, int OptionId);
