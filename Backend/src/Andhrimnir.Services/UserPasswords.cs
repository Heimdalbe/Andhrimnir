using Andhrimnir.Domain;
using Microsoft.AspNetCore.Identity;

namespace Andhrimnir.Services;

public sealed class UserPasswords(IPasswordHasher<User> passwordHasher)
{
    public User CreateUser(
        string firstName, string lastName, UserRole role, string password, string? nickname = null, string? email = null) =>
        User.Create(firstName, lastName, role, password, nickname, email, passwordHasher.HashPassword);

    public void SetPassword(User user, string password) =>
        user.ChangePassword(password, passwordHasher.HashPassword);
}
