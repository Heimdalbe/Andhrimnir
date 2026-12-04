using Andhrimnir.Domain;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class UserTests
{
    private const string Password = "TESTCODE9";
    private readonly PasswordHasher<User> _hasher = new();
    private UserPasswords Passwords => new(_hasher);

    [Fact]
    public void UserKeepsMultipleDistinctRoles()
    {
        var user = Passwords.CreateUser("Sander", "De Smet", UserRole.Klant, Password);

        user.AddRole(UserRole.Keuken);
        user.AddRole(UserRole.Klant);

        Assert.Equal([UserRole.Klant, UserRole.Keuken], user.Roles.Select(role => role.Role));
    }

    [Fact]
    public void UserWithoutRegistrationUsesNameAndEmptyOptionalFields()
    {
        var user = Passwords.CreateUser(" Sander ", " De Smet ", UserRole.Klant, Password);

        Assert.Equal("Sander D.", user.DisplayName);
        Assert.Equal("Sander", user.Nickname);
        Assert.Null(user.Email);
        Assert.Null(user.HeimdalId);
        Assert.Null(user.DiscordId);
        Assert.Equal(0, user.Wallet);
        Assert.True(user.IsActive);
    }

    [Theory]
    [InlineData("de Bruyker")]
    [InlineData("De Bruyker")]
    public void CreatingUserPreservesNameCasing(string lastName)
    {
        var user = Passwords.CreateUser(" WoUT ", $" {lastName} ", UserRole.Klant, Password, nickname: " NiCK ");

        Assert.Equal("WoUT", user.FirstName);
        Assert.Equal(lastName, user.LastName);
        Assert.Equal("NiCK", user.Nickname);
        Assert.Equal("WoUT D.", user.DisplayName);
    }

    [Fact]
    public void CreatingUserStoresAVerifiableHashImmediately()
    {
        var user = Passwords.CreateUser("Sander", "De Smet", UserRole.Klant, Password);

        Assert.NotEqual(Password, user.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.VerifyHashedPassword(user, user.PasswordHash, Password));
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.VerifyHashedPassword(user, user.PasswordHash, "testcode9"));
    }

    [Fact]
    public void SettingPasswordStoresAVerifiableSaltedHash()
    {
        var user = Passwords.CreateUser("Sander", "De Smet", UserRole.Klant, Password);
        var firstHash = user.PasswordHash;
        const string newPassword = "TESTCODE8";

        Passwords.SetPassword(user, Password);
        Assert.NotEqual(firstHash, user.PasswordHash);

        Passwords.SetPassword(user, newPassword);
        Assert.NotEqual(newPassword, user.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.VerifyHashedPassword(user, user.PasswordHash, newPassword));
        Assert.Equal(PasswordVerificationResult.Failed, _hasher.VerifyHashedPassword(user, user.PasswordHash, Password));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void CreatingUserRequiresPassword(string password)
    {
        Assert.Throws<ArgumentException>(() => Passwords.CreateUser("Sander", "De Smet", UserRole.Klant, password));
    }
}
