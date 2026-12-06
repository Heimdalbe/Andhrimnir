using Andhrimnir.Domain;
using Microsoft.AspNetCore.Identity;

namespace Andhrimnir.Services;

public sealed class UserPasswords(IPasswordHasher<User> passwordHasher)
{
    public User CreateUser(
        string firstName, string lastName, UserRole role, string password, string? nickname = null, string? email = null) =>
        User.Create(firstName, lastName, role, password, nickname, email, passwordHasher.HashPassword);

    public bool VerifyPassword(User user, string password) =>
        passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;

    public void SetPassword(User user, string password, bool requiresPasswordChange = false) =>
        user.ChangePassword(password, passwordHasher.HashPassword, requiresPasswordChange);
}
