using Andhrimnir.Domain;
using Microsoft.AspNetCore.Identity;

namespace Andhrimnir.Services;

public sealed class UserPasswords(IPasswordHasher<User> passwordHasher)
{
    public void SetPassword(User user, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        user.SetPasswordHash(passwordHasher.HashPassword(user, password));
    }
}
