using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Andhrimnir.IntegrationTests;

[Collection("MySQL")]
public sealed class CheckoutConcurrencyTests(MySqlFixture mysql)
{
    [Theory]
    [InlineData(CheckoutError.ItemUnavailable)]
    [InlineData(CheckoutError.SlotUnavailable)]
    [InlineData(CheckoutError.InsufficientBalance)]
    public async Task OnlyOneCheckoutWinsTheLastAvailableResource(CheckoutError losingError)
    {
        const int count = 50;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        var name = $"andhrimnir_{Guid.NewGuid():N}_test";
        await using var db = mysql.CreateContext(name);
        await db.Database.EnsureCreatedAsync(ct);
        try
        {
            var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var slot = now.AddMinutes(30);
            var settings = await db.EventSettings.SingleAsync(ct);
            settings.OrderingStartsAt = now.AddMinutes(-15);
            settings.WarmOrderingEndsAt = now.AddHours(2);
            settings.OrderingEndsAt = now.AddHours(3);
            var device = new Device { Name = "Oven", Count = 1, PlacesPerDevice = 1 };
            db.Devices.Add(device);
            await db.SaveChangesAsync(ct);

            var item = new MenuItem
            {
                Name = "Testitem", Price = 4,
                InitialStock = losingError == CheckoutError.ItemUnavailable ? 1 : count,
                DeviceId = losingError == CheckoutError.SlotUnavailable ? device.Id : null,
                PreparationMinutes = losingError == CheckoutError.SlotUnavailable ? 15 : null,
                PlacesRequired = losingError == CheckoutError.SlotUnavailable ? 1 : null,
            };
            var category = new MenuCategory { Name = "Testmenu" };
            category.Items.Add(item);
            db.MenuCategories.Add(category);

            var hasher = new UserPasswords(new PasswordHasher<User>());
            var customerCount = losingError == CheckoutError.InsufficientBalance ? 1 : count;
            var users = Enumerable.Range(1, customerCount)
                .Select(index => hasher.CreateUser("Test", $"Klant {index}", UserRole.Klant, "Local-test-fixture")).ToArray();
            db.Users.AddRange(users);
            await db.SaveChangesAsync(ct);
            var ledger = new WalletLedger(db);
            foreach (var user in users)
                Assert.Equal(WalletPostResult.Posted, await ledger.PostAsync(new(user.Id, 4, WalletTransactionType.Startkrediet, now), ct));

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var purchases = Enumerable.Range(0, count).Select(async index =>
            {
                await using var context = mysql.CreateContext(name);
                var checkout = new OrderCheckout(context, new MenuStock(context), new CapacityBookings(context),
                    new WalletLedger(context), new FixedClock(now));
                await start.Task.WaitAsync(ct);
                return await checkout.ConfirmAsync(users[index % users.Length].Id,
                    new(Guid.NewGuid(), 4, [new(item.Id, 1, item.DeviceId.HasValue ? slot : null, [])], null, null), ct);
            }).ToArray();

            start.SetResult();
            var results = await Task.WhenAll(purchases);
            Assert.Single(results, result => result.Order is not null);
            Assert.Equal(count - 1, results.Count(result => result.Error == losingError));
            Assert.Equal(1, await db.Orders.CountAsync(ct));
            Assert.Equal(1, await db.WalletTransactions.CountAsync(entry => entry.Type == WalletTransactionType.Bestelling, ct));
            Assert.Equal(customerCount * 4 - 4, await db.Users.SumAsync(user => user.Wallet, ct));
            Assert.Equal(item.InitialStock - 1, await db.MenuItems.AsNoTracking().Select(value => value.StockOnHand).SingleAsync(ct));
            Assert.Equal(item.DeviceId.HasValue ? 15 : 0, await db.SlotBookings.SumAsync(value => value.BookedPlaceMinutes, ct));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
