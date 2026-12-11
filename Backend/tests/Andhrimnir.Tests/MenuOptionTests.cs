using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class MenuOptionTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void AddsSurchargeOnlyWhenOptionHasStock(int? stock, bool available)
    {
        var item = new MenuItem { Name = "Frieten", Price = 3.50m };
        var group = new MenuOptionGroup { Name = "Saus", MaxSelections = 1 };
        group.Options.Add(new MenuOption { Name = "Mayo", Surcharge = 0.75m, StockOnHand = stock });
        item.OptionGroups.Add(group);

        Assert.Equal(3.50m, item.PriceWithOptions([]));
        Assert.Equal(available ? 4.25m : (decimal?)null, item.PriceWithOptions([new(group.Id, group.Options[0].Id)]));
    }

    [Fact]
    public void RejectsChoicesOutsideTheItemAndDuplicateChoices()
    {
        var item = new MenuItem { Name = "Frieten" };
        var group = new MenuOptionGroup { Name = "Sauzen", MaxSelections = 2 };
        var option = new MenuOption { Name = "Mayo" };
        group.Options.Add(option);
        item.OptionGroups.Add(group);
        var selection = new MenuOptionSelection(group.Id, option.Id);

        Assert.Null(item.PriceWithOptions([new(group.Id + 1, option.Id)]));
        Assert.Null(item.PriceWithOptions([new(group.Id, option.Id + 1)]));
        Assert.Null(item.PriceWithOptions([selection, selection]));
    }
}
