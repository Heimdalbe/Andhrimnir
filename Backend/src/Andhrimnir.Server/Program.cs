using System.Text.Json.Serialization;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Server;
using Andhrimnir.Server.Realtime;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<OrderUpdates>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LoginAttempts>();

var allowedOrigins = builder.Configuration.GetSection("Authentication:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var connectionString = DatabaseConfiguration.LoadConnectionString(builder.Environment.ContentRootPath);
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("DB_CONNECTION is not configured.");

builder.Services.AddDbContext<AndhrimnirDbContext>(options =>
    DatabaseConfiguration.Configure(options, connectionString));
builder.Services.AddScoped<WalletLedger>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<UserPasswords>();
builder.Services.AddScoped<CapacityBookings>();
builder.Services.AddScoped<OrderCheckout>();
builder.Services.AddScoped<OrderCancellations>();
builder.Services.AddSingleton<MenuPhotos>();
builder.Services.AddScoped<MenuStock>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<MenuUpdates>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<Allergen>()));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddAccountCookies(builder.Configuration, builder.Environment);
builder.Services.AddAuthorization();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<AndhrimnirDbContext>().Database;
    if (!database.GetMigrations().Any())
        throw new InvalidOperationException("No EF migrations found. Generate the initial migration as described in the README.");

    await database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<WalletLedger>().BackfillOpeningBalancesAsync();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapHub<OrderUpdatesHub>("/hubs/order-updates",
    options => options.CloseOnAuthenticationExpiration = true);
app.MapAccountEndpoints();
app.MapCustomerAccountEndpoints();
app.MapGet("/", () => "Hello World!");
app.MapWalletEndpoints();
app.MapEventEndpoints();
app.MapMenuEndpoints();
app.MapCapacityEndpoints();
app.MapOrderEndpoints();
app.MapOrderCancellationEndpoints();

app.Run();
