using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var envPath = Path.Combine(builder.Environment.ContentRootPath, ".env");
if (File.Exists(envPath))
    DotNetEnv.Env.NoClobber().Load(envPath);

var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("DB_CONNECTION is not configured.");

builder.Services.AddDbContext<AndhrimnirDbContext>(options =>
    options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 4))));
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<UserPasswords>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<AndhrimnirDbContext>().Database;
    if (!database.GetMigrations().Any())
        throw new InvalidOperationException("No EF migrations found. Generate the initial migration as described in the README.");

    await database.MigrateAsync();
}

app.MapGet("/", () => "Hello World!");

app.Run();
