using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Andhrimnir.Persistence;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Andhrimnir.IntegrationTests;

[Collection("MySQL")]
public sealed class CancellationTests(MySqlFixture mysql)
{
    [Fact]
    public async Task OnlyTheApprovedPartIsRefundedAndReleased()
    {
        var database = $"andhrimnir_{Guid.NewGuid():N}_test";
        await using var db = mysql.CreateContext(database);
        await db.Database.EnsureCreatedAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var ct = timeout.Token;
            var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var slot = now.AddMinutes(30);
            var clock = new FixedClock(now);
            var settings = await db.EventSettings.SingleAsync(ct);
            settings.OrderingStartsAt = now.AddMinutes(-15);
            settings.WarmOrderingEndsAt = now.AddHours(2);
            settings.OrderingEndsAt = now.AddHours(3);
            var device = new Device { Name = "Oven", Count = 2, PlacesPerDevice = 2 };
            db.Devices.Add(device);
            var passwords = new UserPasswords(new PasswordHasher<User>());
            var customer = passwords.CreateUser("Test", "Klant", UserRole.Klant, "Local-test-fixture");
            var staff = passwords.CreateUser("Test", "Keuken", UserRole.Keuken, "Local-test-fixture");
            db.Users.AddRange(customer, staff);
            await db.SaveChangesAsync(ct);

            var sauce = new MenuOption { Name = "Saus", Surcharge = 1, StockOnHand = 2 };
            var group = new MenuOptionGroup { Name = "Sauzen", MaxSelections = 1 };
            group.Options.Add(sauce);
            var hot = new MenuItem { Name = "Pizza", Price = 4, InitialStock = 2,
                DeviceId = device.Id, PreparationMinutes = 15, PlacesRequired = 1 };
            hot.OptionGroups.Add(group);
            var cold = new MenuItem { Name = "Cola", Price = 2, InitialStock = 3 };
            var category = new MenuCategory { Name = "Testmenu" };
            category.Items.AddRange([hot, cold]);
            db.MenuCategories.Add(category);
            await db.SaveChangesAsync(ct);
            Assert.Equal(WalletPostResult.Posted, await new WalletLedger(db).PostAsync(
                new(customer.Id, 20, WalletTransactionType.Startkrediet, now), ct));

            long orderId;
            long hotId;
            long coldId;
            await using (var context = mysql.CreateContext(database))
            {
                var checkout = new OrderCheckout(context, new MenuStock(context), new CapacityBookings(context),
                    new WalletLedger(context), clock);
                var result = await checkout.ConfirmAsync(customer.Id, new(Guid.NewGuid(), 7, [
                    new(hot.Id, 1, slot, [new(group.Id, sauce.Id)]),
                    new(cold.Id, 1, null, [])
                ], null, null), ct);
                var order = Assert.IsType<Order>(result.Order);
                orderId = order.Id;
                hotId = order.Parts[0].Id;
                coldId = order.Parts[1].Id;
            }

            await using (var context = mysql.CreateContext(database))
            {
                var checkout = new OrderCheckout(context, new MenuStock(context), new CapacityBookings(context),
                    new WalletLedger(context), clock);
                Assert.NotNull(await checkout.GetAsync(customer.Id, orderId, ct));
                Assert.Null(await checkout.GetAsync(staff.Id, orderId, ct));
            }

            Assert.Equal(CancellationOutcome.NotFound, await Request(staff.Id, [hotId]));
            Assert.Equal(CancellationOutcome.Unavailable, await Request(customer.Id, [hotId, coldId]));
            Assert.Equal(CancellationOutcome.Saved, await Request(customer.Id, [hotId]));
            Assert.Equal(CancellationOutcome.Unavailable, await Request(customer.Id, [hotId]));

            var first = await Pending();
            Assert.Equal(CancellationOutcome.Saved, await Decide(first, false));
            Assert.Equal(13, (await new WalletLedger(db).GetAsync(customer.Id, ct))!.BalanceCoins);
            Assert.Equal(CancellationOutcome.Saved, await Request(customer.Id, [hotId]));
            var second = await Pending();
            var approvals = await Task.WhenAll(Decide(second, true), Decide(second, true));
            Assert.Single(approvals, outcome => outcome == CancellationOutcome.Saved);
            Assert.Single(approvals, outcome => outcome == CancellationOutcome.Unavailable);

            var parts = await db.Set<OrderPart>().AsNoTracking().ToDictionaryAsync(part => part.Id, ct);
            Assert.Equal(OrderStatus.Geannuleerd, parts[hotId].Status);
            Assert.Equal(OrderStatus.Klaar, parts[coldId].Status);
            var wallet = (await new WalletLedger(db).GetAsync(customer.Id, ct))!;
            Assert.Equal(18, wallet.BalanceCoins);
            Assert.Equal(5, Assert.Single(wallet.Transactions, entry => entry.Type == WalletTransactionType.Terugbetaling).AmountCoins);
            Assert.Equal(2, await db.MenuItems.Where(item => item.Id == hot.Id).Select(item => item.StockOnHand).SingleAsync(ct));
            Assert.Equal(2, await db.MenuOptions.Select(option => option.StockOnHand).SingleAsync(ct));
            Assert.Equal(0, await db.SlotBookings.Select(booking => booking.BookedPlaceMinutes).SingleAsync(ct));

            async Task<CancellationOutcome> Request(int customerId, long[] partIds)
            {
                await using var context = mysql.CreateContext(database);
                return (await new OrderCancellations(context, new WalletLedger(context), new MenuStock(context), clock)
                    .RequestAsync(orderId, customerId, partIds, ct)).Outcome;
            }

            async Task<long> Pending()
            {
                await using var context = mysql.CreateContext(database);
                var requests = await new OrderCancellations(context, new WalletLedger(context), new MenuStock(context), clock).ListAsync(ct);
                return Assert.Single(requests).Id;
            }

            async Task<CancellationOutcome> Decide(long requestId, bool approve)
            {
                await using var context = mysql.CreateContext(database);
                return (await new OrderCancellations(context, new WalletLedger(context), new MenuStock(context), clock)
                    .DecideAsync(hotId, requestId, approve, staff.Id, "Testbeslissing", ct)).Outcome;
            }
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
