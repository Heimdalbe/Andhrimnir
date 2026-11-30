using Andhrimnir.Domain;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class UserTests
{
    [Fact]
    public void UserKeepsMultipleDistinctRoles()
    {
        var user = new User("Sander", "De Smet", UserRole.Klant);

        user.AddRole(UserRole.Keuken);
        user.AddRole(UserRole.Klant);

        Assert.Equal([UserRole.Klant, UserRole.Keuken], user.Roles.Select(role => role.Role));
    }

    [Fact]
    public void UserWithoutRegistrationUsesNameAndEmptyOptionalFields()
    {
        var user = new User(" Sander ", " De Smet ", UserRole.Klant);

        Assert.Equal("Sander D.", user.DisplayName);
        Assert.Equal("Sander", user.Nickname);
        Assert.Null(user.Email);
        Assert.Null(user.HeimdalId);
        Assert.Null(user.DiscordId);
        Assert.Equal(0, user.Wallet);
        Assert.True(user.IsActive);
    }

    [Fact]
    public void SettingPasswordStoresAVerifiableSaltedHash()
    {
        const string password = "TESTCODE9";
        var user = new User("Sander", "De Smet", UserRole.Klant);
        var hasher = new PasswordHasher<User>();
        var passwords = new UserPasswords(hasher);

        passwords.SetPassword(user, password);
        var firstHash = user.PasswordHash;
        passwords.SetPassword(user, password);

        Assert.NotEqual(password, user.PasswordHash);
        Assert.NotEqual(firstHash, user.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, user.PasswordHash, password));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, user.PasswordHash, "testcode9"));
    }
}
