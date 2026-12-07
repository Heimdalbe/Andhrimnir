using Andhrimnir.Domain;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class WalletTransactionTests
{
    [Theory]
    [InlineData(WalletTransactionType.Startkrediet, -1)]
    [InlineData(WalletTransactionType.Opladen, -1)]
    [InlineData(WalletTransactionType.Bestelling, 1)]
    [InlineData(WalletTransactionType.Terugbetaling, -1)]
    [InlineData(WalletTransactionType.Correctie, 0)]
    [InlineData(WalletTransactionType.Uitbetaling, 1)]
    public void RejectsAmountsWithTheWrongSign(WalletTransactionType type, int amount)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WalletTransaction(1, amount, type, DateTimeOffset.UtcNow, performedByUserId: 2, orderId: 3));

        Assert.Equal("amountCoins", exception.ParamName);
    }

    [Theory]
    [InlineData(WalletTransactionType.Bestelling, -8)]
    [InlineData(WalletTransactionType.Terugbetaling, 8)]
    public void RequiresAnOrderReferenceForOrderEntries(WalletTransactionType type, int amount)
    {
        var exception = Assert.Throws<ArgumentNullException>(() =>
            new WalletTransaction(1, amount, type, DateTimeOffset.UtcNow));

        Assert.Equal("orderId", exception.ParamName);
    }

    [Fact]
    public void RecordsTheActorAndNormalizesTheTimestampToUtc()
    {
        var time = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(1));
        var entry = new WalletTransaction(1, -3, WalletTransactionType.Correctie, time, performedByUserId: 2);

        Assert.Equal(1, entry.UserId);
        Assert.Equal(2, entry.PerformedByUserId);
        Assert.Equal(-3, entry.AmountCoins);
        Assert.Equal(TimeSpan.Zero, entry.OccurredAt.Offset);
        Assert.Equal(time.UtcDateTime, entry.OccurredAt.UtcDateTime);
    }
}
