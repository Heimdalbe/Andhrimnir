using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Channels;
using Andhrimnir.Server.Realtime;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Andhrimnir.Tests;

public sealed class OrderUpdatesTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task PublishesOnlyToTheRelevantScreens()
    {
        await using var app = await StartServerAsync();
        await using var customer = new Subscriber(app, "7");
        await using var otherCustomer = new Subscriber(app, "8");
        await using var kitchen = new Subscriber(app, "9", "Keuken");
        await using var admin = new Subscriber(app, "10", "Beheer");
        await using var pickup = new Subscriber(app, pickup: true);

        await customer.StartAsync(nameof(IOrderUpdatesClient.OrdersChanged));
        await otherCustomer.StartAsync(nameof(IOrderUpdatesClient.OrdersChanged));
        await kitchen.StartAsync(nameof(IOrderUpdatesClient.KitchenChanged), nameof(IOrderUpdatesClient.OrdersChanged));
        await admin.StartAsync(nameof(IOrderUpdatesClient.KitchenChanged), nameof(IOrderUpdatesClient.OrdersChanged));
        await pickup.StartAsync(nameof(IOrderUpdatesClient.PickupChanged));

        var updates = app.Services.GetRequiredService<OrderUpdates>();
        await updates.PublishAsync("7", pickupChanged: false);
        await customer.ExpectAsync(nameof(IOrderUpdatesClient.OrdersChanged));
        await kitchen.ExpectAsync(nameof(IOrderUpdatesClient.KitchenChanged));
        await admin.ExpectAsync(nameof(IOrderUpdatesClient.KitchenChanged));
        await Task.WhenAll(otherCustomer.ExpectNoUpdateAsync(), pickup.ExpectNoUpdateAsync());

        await updates.PublishAsync("7", pickupChanged: true);
        await customer.ExpectAsync(nameof(IOrderUpdatesClient.OrdersChanged));
        await kitchen.ExpectAsync(nameof(IOrderUpdatesClient.KitchenChanged));
        await admin.ExpectAsync(nameof(IOrderUpdatesClient.KitchenChanged));
        await pickup.ExpectAsync(nameof(IOrderUpdatesClient.PickupChanged));
        await otherCustomer.ExpectNoUpdateAsync();
    }

    [Fact]
    public async Task ReconnectingRefreshesAndResubscribesTheScreen()
    {
        await using var app = await StartServerAsync();
        await using var kitchen = new Subscriber(app, "9", "Keuken");
        await kitchen.StartAsync(nameof(IOrderUpdatesClient.KitchenChanged), nameof(IOrderUpdatesClient.OrdersChanged));
        await kitchen.Connection.StopAsync().WaitAsync(Timeout);
        var updates = app.Services.GetRequiredService<OrderUpdates>();
        await updates.PublishAsync("7", pickupChanged: true);

        await kitchen.StartAsync(nameof(IOrderUpdatesClient.KitchenChanged), nameof(IOrderUpdatesClient.OrdersChanged));
        await updates.PublishAsync("7", pickupChanged: false);
        await kitchen.ExpectAsync(nameof(IOrderUpdatesClient.KitchenChanged));
    }

    private static async Task<WebApplication> StartServerAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("Test", null);
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<OrderUpdates>();

        var app = builder.Build();
        app.MapHub<OrderUpdatesHub>("/hubs/order-updates");
        using var timeout = new CancellationTokenSource(Timeout);
        await app.StartAsync(timeout.Token);
        return app;
    }

    private sealed class Subscriber : IAsyncDisposable
    {
        private readonly Channel<string> _messages = Channel.CreateUnbounded<string>();

        public Subscriber(WebApplication app, string? userId = null, string? role = null, bool pickup = false)
        {
            var path = pickup ? "/hubs/order-updates?view=pickup" : "/hubs/order-updates";
            Connection = new HubConnectionBuilder().WithUrl(new Uri(new Uri(app.Urls.Single()), path), options =>
            {
                if (userId is not null)
                    options.Headers["X-Test-User"] = userId;
                if (role is not null)
                    options.Headers["X-Test-Role"] = role;
            }).Build();

            foreach (var method in new[]
            {
                nameof(IOrderUpdatesClient.OrdersChanged),
                nameof(IOrderUpdatesClient.KitchenChanged),
                nameof(IOrderUpdatesClient.PickupChanged)
            })
                Connection.On(method, () => { _messages.Writer.TryWrite(method); });
        }

        public HubConnection Connection { get; }

        public async Task StartAsync(params string[] refreshSignals)
        {
            using var timeout = new CancellationTokenSource(Timeout);
            await Connection.StartAsync(timeout.Token);
            foreach (var signal in refreshSignals)
                await ExpectAsync(signal);
        }

        public async Task ExpectAsync(string message)
        {
            using var timeout = new CancellationTokenSource(Timeout);
            Assert.Equal(message, await _messages.Reader.ReadAsync(timeout.Token));
        }

        public async Task ExpectNoUpdateAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                async () => { await _messages.Reader.ReadAsync(timeout.Token); });
        }

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private sealed class TestAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var userId))
                return Task.FromResult(AuthenticateResult.NoResult());

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], Scheme.Name);
            if (Request.Headers.TryGetValue("X-Test-Role", out var role))
                identity.AddClaim(new Claim(ClaimTypes.Role, role.ToString()));

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
