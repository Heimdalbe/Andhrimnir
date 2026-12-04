using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class MenuItemTests
{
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
