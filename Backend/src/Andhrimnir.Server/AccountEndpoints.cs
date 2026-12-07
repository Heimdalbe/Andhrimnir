using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Services;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class AccountEndpoints
{
    private const int MaxPasswordLength = 128;

    public static void MapAccountEndpoints(this WebApplication app)
    {
        var account = app.MapGroup("/api/auth");
        account.MapPost("/login", LoginAsync);
        account.MapGet("/session", (Delegate)GetSessionAsync);
        account.MapDelete("/session", (Delegate)LogoutAsync);
        account.MapPut("/password", ChangePasswordAsync);
    }

    private static Task<IResult> LoginAsync(LoginInput input, HttpContext context, AndhrimnirDbContext db,
        UserPasswords passwords, LoginAttempts attempts, CancellationToken cancellationToken)
    {
        var identifier = input.Identifier?.Trim();
        if (string.IsNullOrEmpty(identifier) || identifier.Length > 255 || !ValidPassword(input.Password))
            return Task.FromResult(Results.BadRequest());

        return attempts.CheckAsync(context, async () =>
        {
            var users = db.Users.AsNoTracking().Include(user => user.Roles);
            var user = await users.SingleOrDefaultAsync(user => user.Email == identifier, cancellationToken);
            if (user is null)
            {
                var matches = await users.Where(user => user.Nickname == identifier).Take(2).ToListAsync(cancellationToken);
                user = matches.Count == 1 ? matches[0] : null;
            }

            if (user is null || !user.IsActive || !passwords.VerifyPassword(user, input.Password!))
                return Results.Unauthorized();

            await AccountCookies.SignInAccountAsync(context, user);
            return Results.Ok(new { user.RequiresPasswordChange });
        });
    }

    private static async Task<IResult> GetSessionAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        var session = await AccountCookies.AuthenticateAccountAsync(context);
        if (session.Principal is not { } principal || !TryGetUserId(principal, out var userId))
            return Results.Unauthorized();

        return Results.Ok(new
        {
            UserId = userId,
            DisplayName = principal.Identity!.Name,
            Roles = principal.FindAll(ClaimTypes.Role).Select(role => role.Value),
            RequiresPasswordChange = AccountCookies.RequiresPasswordChange(session)
        });
    }

    private static async Task<IResult> ChangePasswordAsync(PasswordInput input, HttpContext context,
        AndhrimnirDbContext db, UserPasswords passwords, CancellationToken cancellationToken)
    {
        var session = await AccountCookies.AuthenticateAccountAsync(context);
        if (session.Principal is not { } principal || !TryGetUserId(principal, out var userId))
            return Results.Unauthorized();

        if (!ValidPassword(input.CurrentPassword))
            return Results.Unauthorized();

        if (!ValidPassword(input.NewPassword) || input.NewPassword!.Length < 8 || input.NewPassword == input.CurrentPassword)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["newPassword"] = ["Kies een nieuw wachtwoord van 8 tot 128 tekens dat verschilt van je huidige wachtwoord."]
            });
        }

        var user = await db.Users.Include(user => user.Roles)
            .SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
        if (user is null || !AccountCookies.Matches(principal, user) || !passwords.VerifyPassword(user, input.CurrentPassword!))
            return Results.Unauthorized();

        var expires = AccountCookies.RequiresPasswordChange(session) ? null : session.Properties?.ExpiresUtc;
        passwords.SetPassword(user, input.NewPassword);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict();
        }

        await AccountCookies.SignInAccountAsync(context, user, expires);
        return Results.NoContent();
    }

    private static async Task<IResult> LogoutAsync(HttpContext context)
    {
        await AccountCookies.SignOutAccountAsync(context);
        return Results.NoContent();
    }

    private static bool ValidPassword(string? password) =>
        !string.IsNullOrWhiteSpace(password) && password.Length <= MaxPasswordLength;

    private static bool TryGetUserId(ClaimsPrincipal principal, out int userId) =>
        int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
}

public sealed record LoginInput(string? Identifier, string? Password);
public sealed record PasswordInput(string? CurrentPassword, string? NewPassword);
