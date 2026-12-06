using Andhrimnir.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Andhrimnir.Persistence;

public sealed class AndhrimnirDbContext(DbContextOptions<AndhrimnirDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<EventSettings> EventSettings => Set<EventSettings>();
    public DbSet<Device> Devices => Set<Device>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var settings = modelBuilder.Entity<EventSettings>();
        settings.ToTable("EventSettings");
        settings.Property(value => value.Id).ValueGeneratedNever();
        var utc = new ValueConverter<DateTimeOffset, DateTime>(
            value => value.UtcDateTime,
            value => new DateTimeOffset(value, TimeSpan.Zero));
        settings.Property(value => value.OrderingStartsAt).HasConversion(utc).HasColumnType("datetime(0)");
        settings.Property(value => value.WarmOrderingEndsAt).HasConversion(utc).HasColumnType("datetime(0)");
        settings.Property(value => value.OrderingEndsAt).HasConversion(utc).HasColumnType("datetime(0)");
        settings.Property(value => value.SlotDuration).HasColumnType("time(0)");
        settings.Property(value => value.MinimumPreparationTime).HasColumnType("time(0)");
        settings.HasData(new EventSettings());

        modelBuilder.Entity<Device>().Property(device => device.Name).HasMaxLength(255);

        const string caseInsensitiveCollation = "utf8mb4_0900_as_ci";
        var users = modelBuilder.Entity<User>();
        users.Property(user => user.FirstName).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.LastName).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.Nickname).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.Email).HasMaxLength(255).UseCollation(caseInsensitiveCollation);
        users.Property(user => user.PasswordHash).HasMaxLength(255);
        users.Property(user => user.RequiresPasswordChange).HasDefaultValue(true);
        users.Property(user => user.SecurityStamp).IsConcurrencyToken();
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
