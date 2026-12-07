using System.Data;
using Andhrimnir.Domain;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence;

public sealed class WalletLedger(AndhrimnirDbContext db)
{
    private const string PostSavepoint = "WalletLedgerPost";

    public Task<WalletSnapshot?> GetAsync(int userId, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().AsSingleQuery()
            .Where(user => user.Id == userId)
            .Select(user => new WalletSnapshot(user.Wallet,
                db.WalletTransactions.Where(entry => entry.UserId == user.Id)
                    .OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => entry.Id).ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<WalletPostResult> PostAsync(WalletTransaction entry, CancellationToken cancellationToken = default)
    {
        if (entry.Id != 0)
            throw new ArgumentException("Only a new wallet transaction can be posted.", nameof(entry));

        var callerTransaction = db.Database.CurrentTransaction;
        if (callerTransaction is null)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await PostCoreAsync(entry, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        await callerTransaction.CreateSavepointAsync(PostSavepoint, cancellationToken);
        try
        {
            var result = await PostCoreAsync(entry, cancellationToken);
            await callerTransaction.ReleaseSavepointAsync(PostSavepoint, cancellationToken);
            return result;
        }
        catch
        {
            await callerTransaction.RollbackToSavepointAsync(PostSavepoint, CancellationToken.None);
            throw;
        }
    }

    public async Task BackfillOpeningBalancesAsync(CancellationToken cancellationToken = default)
    {
        if (!await db.Users.AnyAsync(user => user.Wallet > 0 &&
                !db.WalletTransactions.Any(entry => entry.UserId == user.Id), cancellationToken))
            return;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await db.Database.SqlQueryRaw<int>("SELECT Id AS Value FROM Users WHERE Wallet > 0 ORDER BY Id FOR UPDATE")
            .ToListAsync(cancellationToken);
        await InsertMissingOpeningBalancesAsync(null, 0, DateTime.UtcNow, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<WalletPostResult> PostCoreAsync(WalletTransaction entry, CancellationToken cancellationToken)
    {
        var minBalance = Math.Max(0L, -(long)entry.AmountCoins);
        var maxBalance = int.MaxValue - Math.Max(0, entry.AmountCoins);
        var updated = await db.Users
            .Where(user => user.Id == entry.UserId && user.Wallet >= minBalance && user.Wallet <= maxBalance)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.Wallet, user => user.Wallet + entry.AmountCoins),
                cancellationToken);
        if (updated == 0)
        {
            if (!await db.Users.AnyAsync(user => user.Id == entry.UserId, cancellationToken))
                return WalletPostResult.UserNotFound;

            return entry.AmountCoins < 0 ? WalletPostResult.InsufficientBalance : WalletPostResult.BalanceLimitExceeded;
        }

        await InsertMissingOpeningBalancesAsync(entry.UserId, entry.AmountCoins, entry.OccurredAt.UtcDateTime,
            cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO WalletTransactions (UserId, AmountCoins, Type, OccurredAt, PerformedByUserId, OrderId, PaymentMethod, Reason)
            VALUES ({entry.UserId}, {entry.AmountCoins}, {entry.Type.ToString()}, {entry.OccurredAt.UtcDateTime},
                {entry.PerformedByUserId}, {entry.OrderId}, {entry.PaymentMethod?.ToString()}, {entry.Reason})
            """, cancellationToken);
        return WalletPostResult.Posted;
    }

    private Task InsertMissingOpeningBalancesAsync(int? userId, int pendingAmount, DateTime occurredAt,
        CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO WalletTransactions (UserId, AmountCoins, Type, OccurredAt)
            SELECT users.Id, users.Wallet - {pendingAmount}, {nameof(WalletTransactionType.Startkrediet)}, {occurredAt}
            FROM Users AS users
            WHERE ({userId} IS NULL OR users.Id = {userId})
                AND users.Wallet - {pendingAmount} > 0
                AND NOT EXISTS (
                    SELECT 1 FROM WalletTransactions AS entries WHERE entries.UserId = users.Id FOR SHARE
                )
            """, cancellationToken);
}

public sealed record WalletSnapshot(int BalanceCoins, IReadOnlyList<WalletTransaction> Transactions);

public enum WalletPostResult
{
    Posted,
    UserNotFound,
    InsufficientBalance,
    BalanceLimitExceeded
}
