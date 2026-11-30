using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Server;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connectionString = DatabaseConfiguration.LoadConnectionString(builder.Environment.ContentRootPath);
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("DB_CONNECTION is not configured.");

builder.Services.AddDbContext<AndhrimnirDbContext>(options =>
    DatabaseConfiguration.Configure(options, connectionString));
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<UserPasswords>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<AndhrimnirDbContext>().Database.MigrateAsync();
}

app.MapGet("/", () => "Hello World!");

app.Run();
