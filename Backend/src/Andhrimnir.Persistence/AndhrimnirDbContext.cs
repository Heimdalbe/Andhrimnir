using Andhrimnir.Domain;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Persistence;

public sealed class AndhrimnirDbContext(DbContextOptions<AndhrimnirDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        const string caseInsensitiveCollation = "utf8mb4_0900_as_ci";
        var users = modelBuilder.Entity<User>();
        users.Property(user => user.FirstName).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.LastName).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.Nickname).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.Email).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.PasswordHash).HasMaxLength(255);
        users.HasIndex(user => user.Email).IsUnique();

        users.HasMany(user => user.Roles)
            .WithOne()
            .HasForeignKey(assignment => assignment.UserId);

        var roles = modelBuilder.Entity<UserRoleAssignment>();
        roles.ToTable("UserRoles");
        roles.HasKey(assignment => new { assignment.UserId, assignment.Role });
        roles.Property(assignment => assignment.Role).HasConversion<string>().HasMaxLength(16);
    }
}
