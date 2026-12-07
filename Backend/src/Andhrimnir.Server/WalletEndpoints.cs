using System.Security.Claims;
using Andhrimnir.Persistence;

namespace Andhrimnir.Server;

internal static class WalletEndpoints
{
    public static void MapWalletEndpoints(this WebApplication app) =>
        app.MapGet("/api/wallet", GetWalletAsync).RequireAuthorization();

    private static async Task<IResult> GetWalletAsync(HttpContext context, WalletLedger ledger, CancellationToken cancellationToken)
    {
        if (!int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var wallet = await ledger.GetAsync(userId, cancellationToken);
        if (wallet is null)
            return Results.NotFound();

        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            wallet.BalanceCoins,
            Transactions = wallet.Transactions.Select(entry => new
            {
                entry.Id,
                Type = entry.Type.ToString(),
                entry.AmountCoins,
                entry.OccurredAt,
                entry.OrderId
            })
        });
    }
}
