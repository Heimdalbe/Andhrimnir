using System.Net.Mail;
using Andhrimnir.Domain;
using Andhrimnir.Domain.Orders;
using Andhrimnir.Persistence;
using Andhrimnir.Services;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Andhrimnir.Server;

internal static class CustomerAccountEndpoints
{
    public static void MapCustomerAccountEndpoints(this WebApplication app)
    {
        var accounts = app.MapGroup("/api/accounts")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Kassa), nameof(UserRole.Beheer)));

        accounts.MapGet("", SearchAsync);
        accounts.MapGet("/{userId:int}", DetailAsync);
        accounts.MapPost("", CreateAccountAsync);
        accounts.MapPost("/{userId:int}/code", ReissueCodeAsync);
    }

    private static async Task<IResult> SearchAsync(string? q, HttpContext context, AndhrimnirDbContext db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var term = q?.Trim();
        if (string.IsNullOrEmpty(term) || term.Length > 511)
            return Results.BadRequest();

        var matches = await db.Users
            .Where(user => (user.FirstName + " " + user.LastName).Contains(term) || user.Nickname.Contains(term))
            .OrderBy(user => user.FirstName).ThenBy(user => user.LastName).ThenBy(user => user.Id)
            .Select(user => new { user.Id, Name = user.FirstName + " " + user.LastName, user.Nickname })
            .ToListAsync(ct);
        return Results.Ok(matches);
    }

    private static async Task<IResult> DetailAsync(int userId, HttpContext context, AndhrimnirDbContext db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var account = await db.Users.Where(user => user.Id == userId)
            .Select(user => new
            {
                user.Id, Name = user.FirstName + " " + user.LastName, user.Nickname, user.IsActive,
                BalanceCoins = user.Wallet,
                Transactions = db.WalletTransactions.Where(entry => entry.UserId == user.Id)
                    .OrderByDescending(entry => entry.OccurredAt).ThenByDescending(entry => entry.Id).Take(5)
                    .Select(entry => new { entry.Id, Type = entry.Type.ToString(), entry.AmountCoins, entry.OccurredAt }).ToList()
            }).SingleOrDefaultAsync(ct);
        if (account is null)
            return Results.NotFound();

        var orders = await (from order in db.Orders
                            from part in order.Parts
                            where order.CustomerId == userId &&
                                  part.Status != OrderStatus.Afgehaald && part.Status != OrderStatus.Geannuleerd
                            orderby order.PlacedAt descending, order.Id descending, part.Sequence
                            select new
                            {
                                part.Id, order.Number, part.Sequence, PartCount = order.Parts.Count,
                                part.ItemName, part.Quantity, Status = part.Status.ToString()
                            }).ToListAsync(ct);
        return Results.Ok(new { account, orders });
    }

    private static Task<IResult> CreateAccountAsync(CustomerAccountInput input, HttpContext context,
        AndhrimnirDbContext db, UserPasswords passwords, CancellationToken cancellationToken)
    {
        var email = input.Email?.Trim();
        var nickname = input.Nickname?.Trim();
        var errors = new Dictionary<string, string[]>();
        ValidateName(input.FirstName, "firstName", "voornaam", errors);
        ValidateName(input.LastName, "lastName", "achternaam", errors);
        ValidateName(nickname, "nickname", "nickname", errors);
        if (email is null || email.Length > 255 || !MailAddress.TryCreate(email, out var address) || address.Address != email)
            errors["email"] = ["Geef een geldig e-mailadres op."];
        if (errors.Count != 0)
            return Task.FromResult(Results.ValidationProblem(errors));

        return AccountCodeIssuance.RunAsync(db, async () =>
        {
            if (await db.Users.AnyAsync(user => user.Email == email, cancellationToken))
                return EmailInUse();

            if (await db.Users.AnyAsync(user => user.Nickname == nickname, cancellationToken))
                return Results.Conflict("Deze nickname is al in gebruik.");

            var code = await AccountCodeIssuance.GenerateAsync(db, passwords, cancellationToken);
            var user = passwords.CreateUser(input.FirstName!, input.LastName!, UserRole.Klant, code, nickname, email);
            db.Users.Add(user);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
            {
                return EmailInUse();
            }

            return CodeResponse(context, user, code, StatusCodes.Status201Created);
        }, cancellationToken);
    }

    private static Task<IResult> ReissueCodeAsync(int userId, HttpContext context, AndhrimnirDbContext db,
        UserPasswords passwords, CancellationToken cancellationToken) =>
        AccountCodeIssuance.RunAsync(db, async () =>
        {
            var user = await db.Users.Include(user => user.Roles)
                .SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
            if (user is null)
                return Results.NotFound();

            if (!context.User.IsInRole(nameof(UserRole.Beheer)) && user.Roles.Any(role => role.Role != UserRole.Klant))
                return Results.Forbid();

            var code = await AccountCodeIssuance.GenerateAsync(db, passwords, cancellationToken, user);
            passwords.SetPassword(user, code, requiresPasswordChange: true);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict("Dit account is ondertussen gewijzigd. Probeer opnieuw.");
            }

            return CodeResponse(context, user, code, StatusCodes.Status200OK);
        }, cancellationToken);

    private static void ValidateName(string? value, string field, string label, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 255)
            errors[field] = [$"Geef een {label} van maximaal 255 tekens op."];
    }

    private static IResult EmailInUse() => Results.Conflict("Dit e-mailadres is al in gebruik.");

    private static IResult CodeResponse(HttpContext context, User user, string code, int statusCode)
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Json(new { UserId = user.Id, Code = code }, statusCode: statusCode);
    }
}

public sealed record CustomerAccountInput(string? FirstName, string? LastName, string? Nickname, string? Email);
