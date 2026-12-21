using Andhrimnir.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Andhrimnir.Persistence;

public sealed class AndhrimnirDbContext(DbContextOptions<AndhrimnirDbContext> options) : DbContext(options)
{
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<User> Users => Set<User>();
    public DbSet<EventSettings> EventSettings => Set<EventSettings>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<MenuCategory> MenuCategories => Set<MenuCategory>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<MenuOption> MenuOptions => Set<MenuOption>();
    public DbSet<MenuOptionGroup> MenuOptionGroups => Set<MenuOptionGroup>();
    public DbSet<SlotBooking> SlotBookings => Set<SlotBooking>();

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

        var bookings = modelBuilder.Entity<SlotBooking>();
        bookings.HasKey(booking => new { booking.SlotStart, booking.DeviceId });
        bookings.Property(booking => booking.SlotStart).HasConversion(utc).HasColumnType("datetime(0)");
        bookings.HasOne<Device>().WithMany().HasForeignKey(booking => booking.DeviceId).OnDelete(DeleteBehavior.Restrict);

        var categories = modelBuilder.Entity<MenuCategory>();
        categories.Property(category => category.Name).HasMaxLength(255);
        categories.HasMany(category => category.Items).WithOne()
            .HasForeignKey(item => item.CategoryId).OnDelete(DeleteBehavior.Restrict);

        var items = modelBuilder.Entity<MenuItem>();
        items.Property(item => item.Name).HasMaxLength(255);
        items.Property(item => item.Description).HasMaxLength(255);
        items.Property(item => item.Price).HasPrecision(10, 2);
        items.Property(item => item.PhotoFileName).HasMaxLength(37);
        items.HasOne<Device>().WithMany().HasForeignKey(item => item.DeviceId).OnDelete(DeleteBehavior.Restrict);
        items.HasMany(item => item.Allergens).WithOne().HasForeignKey(entry => entry.MenuItemId);
        items.HasMany(item => item.OptionGroups).WithOne().HasForeignKey(group => group.MenuItemId);

        var options = modelBuilder.Entity<MenuOption>();
        options.Property(option => option.Name).HasMaxLength(255);
        options.Property(option => option.Surcharge).HasPrecision(10, 2);

        var optionGroups = modelBuilder.Entity<MenuOptionGroup>();
        optionGroups.Property(group => group.Name).HasMaxLength(255);
        optionGroups.HasMany(group => group.Options).WithMany().UsingEntity<Dictionary<string, object>>(
            "MenuOptionGroupChoices",
            join => join.HasOne<MenuOption>().WithMany().HasForeignKey("MenuOptionId").OnDelete(DeleteBehavior.Restrict),
            join => join.HasOne<MenuOptionGroup>().WithMany().HasForeignKey("MenuOptionGroupId"));

        var allergens = modelBuilder.Entity<MenuItemAllergen>();
        allergens.ToTable("MenuItemAllergens");
        allergens.HasKey(entry => new { entry.MenuItemId, entry.Allergen });
        allergens.Property(entry => entry.Allergen).HasConversion<string>().HasMaxLength(24);

        const string caseInsensitiveCollation = "utf8mb4_0900_as_ci";
        var users = modelBuilder.Entity<User>();
        users.ToTable(table => table.HasCheckConstraint("CK_Users_Wallet_NonNegative", "Wallet >= 0"));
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

        var ledger = modelBuilder.Entity<WalletTransaction>();
        ledger.Property(entry => entry.Type).HasConversion<string>().HasMaxLength(20);
        ledger.Property(entry => entry.PaymentMethod).HasConversion<string>().HasMaxLength(8);
        ledger.Property(entry => entry.Reason).HasMaxLength(WalletTransaction.MaxReasonLength);
        ledger.Property(entry => entry.OccurredAt).HasConversion(utc).HasColumnType("datetime(6)");
        ledger.HasOne<User>().WithMany().HasForeignKey(entry => entry.UserId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasOne<User>().WithMany().HasForeignKey(entry => entry.PerformedByUserId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasIndex(entry => new { entry.UserId, entry.OccurredAt, entry.Id });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureLedgerWritesUseWalletLedger();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureLedgerWritesUseWalletLedger();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureLedgerWritesUseWalletLedger()
    {
        if (ChangeTracker.Entries<WalletTransaction>().Any(entry =>
                entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) ||
            ChangeTracker.Entries<User>().Any(entry => entry.Property(user => user.Wallet).IsModified ||
                entry.State == EntityState.Added && entry.Entity.Wallet != 0))
        {
            throw new InvalidOperationException("Use WalletLedger to append transactions and change balances.");
        }
    }
}
