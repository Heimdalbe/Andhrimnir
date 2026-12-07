namespace Andhrimnir.Domain;

public enum WalletTransactionType
{
    Startkrediet,
    Opladen,
    Bestelling,
    Terugbetaling,
    Correctie,
    Uitbetaling
}

public sealed class WalletTransaction
{
    private WalletTransaction()
    {
    }

    public WalletTransaction(int userId, int amountCoins, WalletTransactionType type, DateTimeOffset occurredAt,
        int? performedByUserId = null, long? orderId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        if (performedByUserId is <= 0)
            throw new ArgumentOutOfRangeException(nameof(performedByUserId));
        if (orderId is <= 0)
            throw new ArgumentOutOfRangeException(nameof(orderId));
        if (type is WalletTransactionType.Bestelling or WalletTransactionType.Terugbetaling && orderId is null)
            throw new ArgumentNullException(nameof(orderId));
        if (type is WalletTransactionType.Opladen or WalletTransactionType.Correctie or WalletTransactionType.Uitbetaling &&
            performedByUserId is null)
            throw new ArgumentNullException(nameof(performedByUserId));

        var validAmount = type switch
        {
            WalletTransactionType.Startkrediet or WalletTransactionType.Opladen or WalletTransactionType.Terugbetaling => amountCoins > 0,
            WalletTransactionType.Bestelling or WalletTransactionType.Uitbetaling => amountCoins < 0,
            WalletTransactionType.Correctie => amountCoins != 0,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        if (!validAmount)
            throw new ArgumentOutOfRangeException(nameof(amountCoins));

        UserId = userId;
        AmountCoins = amountCoins;
        Type = type;
        OccurredAt = occurredAt.ToUniversalTime();
        PerformedByUserId = performedByUserId;
        OrderId = orderId;
    }

    public long Id { get; private set; }
    public int UserId { get; private set; }
    public int AmountCoins { get; private set; }
    public WalletTransactionType Type { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public int? PerformedByUserId { get; private set; }
    public long? OrderId { get; private set; }
}
