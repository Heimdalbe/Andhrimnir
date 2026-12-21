using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Microsoft.Extensions.Options;

namespace Andhrimnir.Server;

internal static class WalletEndpoints
{
    public static void MapWalletEndpoints(this WebApplication app)
    {
        var wallet = app.MapGroup("/api/wallet").RequireAuthorization();
        wallet.MapGet("", GetWalletAsync);
        wallet.MapPost("/{userId:int:min(1)}/corrections", CorrectAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Beheer)));

        var register = wallet.MapGroup("")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Kassa), nameof(UserRole.Beheer)));
        register.MapGet("/top-up-amounts", (IOptions<WalletOptions> options) =>
            Results.Ok(new { AmountsCoins = options.Value.TopUpAmounts.Order() }));
        register.MapPost("/{userId:int:min(1)}/top-ups", TopUpAsync);
    }

    private static async Task<IResult> GetWalletAsync(HttpContext context, WalletLedger ledger, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(context, out var userId))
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

    private static Task<IResult> TopUpAsync(int userId, WalletTopUpInput input, HttpContext context,
        IOptions<WalletOptions> options, WalletLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(context, out var actorId))
            return Task.FromResult(Results.Unauthorized());

        var errors = new Dictionary<string, string[]>();
        if (!options.Value.TopUpAmounts.Contains(input.AmountCoins))
            errors["amountCoins"] = ["Kies een vast oplaadbedrag."];
        if (input.PaymentMethod is not (WalletPaymentMethod.Cash or WalletPaymentMethod.Kaart))
            errors["paymentMethod"] = ["Kies cash of kaart."];
        if (errors.Count != 0)
            return Task.FromResult(Results.ValidationProblem(errors));

        return PostAsync(new WalletTransaction(userId, input.AmountCoins, WalletTransactionType.Opladen,
            clock.GetUtcNow(), performedByUserId: actorId, paymentMethod: input.PaymentMethod), ledger, cancellationToken);
    }

    private static Task<IResult> CorrectAsync(int userId, WalletCorrectionInput input, HttpContext context,
        WalletLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(context, out var actorId))
            return Task.FromResult(Results.Unauthorized());

        var reason = input.Reason?.Trim();
        var errors = new Dictionary<string, string[]>();
        if (input.AmountCoins == 0)
            errors["amountCoins"] = ["Geef een positief of negatief bedrag op."];
        if (reason is not { Length: > 0 and <= WalletTransaction.MaxReasonLength })
            errors["reason"] = [$"Geef een reden van maximaal {WalletTransaction.MaxReasonLength} tekens op."];
        if (errors.Count != 0)
            return Task.FromResult(Results.ValidationProblem(errors));

        return PostAsync(new WalletTransaction(userId, input.AmountCoins, WalletTransactionType.Correctie,
            clock.GetUtcNow(), performedByUserId: actorId, reason: reason), ledger, cancellationToken);
    }

    private static async Task<IResult> PostAsync(WalletTransaction entry, WalletLedger ledger, CancellationToken cancellationToken) =>
        (await ledger.PostAsync(entry, cancellationToken)) switch
        {
            WalletPostResult.Posted => Results.NoContent(),
            WalletPostResult.UserNotFound => Results.NotFound(),
            WalletPostResult.InsufficientBalance => Results.Conflict("Deze correctie zou het saldo negatief maken."),
            WalletPostResult.BalanceLimitExceeded => Results.Conflict("Dit bedrag past niet meer op de wallet."),
            _ => throw new InvalidOperationException("Unknown wallet posting result.")
        };

    private static bool TryGetUserId(HttpContext context, out int userId) =>
        int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId > 0;
}

public sealed record WalletTopUpInput(int AmountCoins, WalletPaymentMethod? PaymentMethod);

public sealed record WalletCorrectionInput(int AmountCoins, string? Reason);

internal sealed class WalletOptions
{
    public int[] TopUpAmounts { get; set; } = [];
}
