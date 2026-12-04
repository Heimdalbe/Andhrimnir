namespace Andhrimnir.Domain;

public sealed class MenuCategory
{
    public int Id { get; private set; }
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public List<MenuItem> Items { get; } = [];
}
