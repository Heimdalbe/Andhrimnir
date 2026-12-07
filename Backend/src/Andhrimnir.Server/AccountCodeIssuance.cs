using System.Security.Cryptography;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Services;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class AccountCodeIssuance
{
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const string LockName = "CONCAT('andhrimnir:code:', LEFT(SHA2(DATABASE(), 256), 48))";

    public static async Task<IResult> RunAsync(AndhrimnirDbContext db, Func<Task<IResult>> issue,
        CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var acquired = await db.Database
                .SqlQueryRaw<int?>("SELECT GET_LOCK(" + LockName + ", 5) AS Value")
                .SingleAsync(cancellationToken);
            if (acquired != 1)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

            try
            {
                return await issue();
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("DO RELEASE_LOCK(" + LockName + ")");
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    public static async Task<string> GenerateAsync(AndhrimnirDbContext db, UserPasswords passwords,
        CancellationToken cancellationToken, User? target = null)
    {
        var usersWithStartCodes = await db.Users.AsNoTracking().Where(user => user.RequiresPasswordChange)
            .ToListAsync(cancellationToken);
        if (target is { RequiresPasswordChange: false })
            usersWithStartCodes.Add(target);

        string code;
        do
        {
            code = RandomNumberGenerator.GetString(Alphabet, 8);
        }
        while (MatchesExistingPassword(code, usersWithStartCodes, passwords, cancellationToken));

        return code;
    }

    private static bool MatchesExistingPassword(string code, List<User> users, UserPasswords passwords,
        CancellationToken cancellationToken)
    {
        foreach (var user in users)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (passwords.VerifyPassword(user, code))
                return true;
        }

        return false;
    }
}
