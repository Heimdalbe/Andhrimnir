using System.Globalization;

namespace Andhrimnir.Domain;

public sealed class User
{
    private readonly List<UserRoleAssignment> _roles = [];

    private User()
    {
    }

    private User(string firstName, string lastName, UserRole role, string? nickname, string? email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);

        FirstName = firstName.Trim();
        LastName = lastName.Trim();
        Nickname = string.IsNullOrWhiteSpace(nickname) ? FirstName : nickname.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        AddRole(role);
    }

    public int Id { get; private set; }
    public string FirstName { get; private set; } = null!;
    public string LastName { get; private set; } = null!;
    public string Nickname { get; private set; } = null!;
    public string? Email { get; private set; }
    public int? HeimdalId { get; set; }
    public ulong? DiscordId { get; set; }
    public string PasswordHash { get; private set; } = null!;
    public bool RequiresPasswordChange { get; private set; } = true;
    public Guid SecurityStamp { get; private set; }
    public int Wallet { get; set; }
    public bool IsActive { get; set; } = true;
    public IReadOnlyCollection<UserRoleAssignment> Roles => _roles;
    public string DisplayName =>
        $"{FirstName} {StringInfo.GetNextTextElement(LastName).ToUpperInvariant()}.";

    public void AddRole(UserRole role)
    {
        if (!_roles.Any(assignment => assignment.Role == role))
            _roles.Add(new UserRoleAssignment(role));
    }

    internal static User Create(
        string firstName, string lastName, UserRole role, string password,
        string? nickname, string? email, Func<User, string, string> hashPassword)
    {
        var user = new User(firstName, lastName, role, nickname, email);
        user.ChangePassword(password, hashPassword, requiresPasswordChange: true);
        return user;
    }

    internal void ChangePassword(string password, Func<User, string, string> hashPassword, bool requiresPasswordChange)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var passwordHash = hashPassword(this, password);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        RequiresPasswordChange = requiresPasswordChange;
        SecurityStamp = Guid.NewGuid();
    }
}
