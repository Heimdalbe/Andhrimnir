using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
var connection = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DB_CONNECTION") ?? "");
var password = Environment.GetEnvironmentVariable("ANDHRIMNIR_SEED_CODE");
if (environment != "Testing" || !connection.Database.EndsWith("_test", StringComparison.OrdinalIgnoreCase) ||
    !string.Equals(connection.Server, "localhost", StringComparison.OrdinalIgnoreCase) && connection.Server != "127.0.0.1" ||
    password is not { Length: >= 8 and <= 128 } || string.IsNullOrWhiteSpace(password))
{
    Console.Error.WriteLine("Gebruik Testing, een lokale database met suffix _test en ANDHRIMNIR_SEED_CODE (8–128 tekens).");
    return 1;
}

var options = new DbContextOptionsBuilder<AndhrimnirDbContext>()
    .UseMySql(connection.ConnectionString, new MySqlServerVersion(new Version(8, 4))).Options;
await using var db = new AndhrimnirDbContext(options);
await using var transaction = await db.Database.BeginTransactionAsync();
var now = DateTimeOffset.UtcNow;
var settings = await db.EventSettings.SingleAsync();
if (settings.OrderingStartsAt is null || settings.OrderingEndsAt <= now)
{
    settings.OrderingStartsAt = now.AddMinutes(-15);
    settings.WarmOrderingEndsAt = now.AddHours(8);
    settings.OrderingEndsAt = now.AddHours(10);
}

var oven = await db.Devices.FirstOrDefaultAsync(device => device.Name == "Testoven");
if (oven is null)
{
    oven = new Device { Name = "Testoven", Count = 2, PlacesPerDevice = 4 };
    db.Devices.Add(oven);
    await db.SaveChangesAsync();
}

foreach (var entry in new[]
{
    (Category: "Warme items", Name: "Pizza Margherita", Description: "Tomaat, mozzarella en basilicum", Price: 7, Warm: true),
    (Category: "Drank", Name: "Cola", Description: "33 cl", Price: 2, Warm: false),
    (Category: "Snacks", Name: "Brownie", Description: "Chocoladebrownie", Price: 3, Warm: false),
})
{
    var category = await db.MenuCategories.Include(value => value.Items).FirstOrDefaultAsync(value => value.Name == entry.Category);
    if (category is null)
    {
        category = new MenuCategory { Name = entry.Category };
        db.MenuCategories.Add(category);
    }

    if (category.Items.Any(item => item.Name == entry.Name)) continue;
    var item = new MenuItem
    {
        Name = entry.Name, Description = entry.Description, Price = entry.Price, InitialStock = 50,
        DeviceId = entry.Warm ? oven.Id : null, PreparationMinutes = entry.Warm ? 10 : null,
        PlacesRequired = entry.Warm ? 2 : null,
    };
    if (entry.Warm) item.SetAllergens([Allergen.GlutenbevattendeGranen, Allergen.Melk]);
    category.Items.Add(item);
}

var passwords = new UserPasswords(new PasswordHasher<User>());
var ledger = new WalletLedger(db);
foreach (var (name, role) in new[] { ("Klant", UserRole.Klant), ("Keuken", UserRole.Keuken),
    ("Kassa", UserRole.Kassa), ("Beheer", UserRole.Beheer) })
{
    var email = name.ToLowerInvariant() + "@andhrimnir.test";
    if (await db.Users.AnyAsync(user => user.Email == email)) continue;
    var user = passwords.CreateUser("Test", name, role, password, email: email);
    db.Users.Add(user);
    await db.SaveChangesAsync();
    if (role == UserRole.Klant &&
        await ledger.PostAsync(new(user.Id, 25, WalletTransactionType.Startkrediet, now)) != WalletPostResult.Posted)
        throw new InvalidOperationException("Het starttegoed kon niet worden geboekt.");
}

await db.SaveChangesAsync();
await transaction.CommitAsync();
Console.WriteLine("Testdata beschikbaar voor klant, keuken, kassa en beheer op @andhrimnir.test.");
return 0;
