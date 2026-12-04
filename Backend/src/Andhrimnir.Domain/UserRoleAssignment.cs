namespace Andhrimnir.Domain;

public sealed class UserRoleAssignment
{
    internal UserRoleAssignment(UserRole role)
    {
        Role = role;
    }

    public int UserId { get; private set; }
    public UserRole Role { get; private set; }
}
