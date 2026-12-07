using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class MenuItemTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(10, false)]
    public void NewItemsUseInitialStock(int initialStock, bool isSoldOut)
    {
        var item = new MenuItem { Name = "Pizza", InitialStock = initialStock, IsPaused = true };

        Assert.Equal(initialStock, item.CurrentStock);
        Assert.Equal(isSoldOut, item.IsSoldOut);
    }

    [Fact]
    public void ReplacingAllergensPreservesUnchangedEntries()
    {
        var item = new MenuItem { Name = "Pizza" };
        item.SetAllergens([Allergen.Melk, Allergen.GlutenbevattendeGranen]);
        var milk = Assert.Single(item.Allergens, entry => entry.Allergen == Allergen.Melk);

        item.SetAllergens([Allergen.Melk, Allergen.Sesam, Allergen.Sesam]);

        Assert.Same(milk, Assert.Single(item.Allergens, entry => entry.Allergen == Allergen.Melk));
        Assert.Single(item.Allergens, entry => entry.Allergen == Allergen.Sesam);
        Assert.Equal(2, item.Allergens.Count);
    }

    [Fact]
    public void EmptySelectionRemovesAllAllergens()
    {
        var item = new MenuItem { Name = "Pizza" };
        item.SetAllergens([Allergen.Melk]);
        item.SetAllergens([]);
        Assert.Empty(item.Allergens);
    }
}
