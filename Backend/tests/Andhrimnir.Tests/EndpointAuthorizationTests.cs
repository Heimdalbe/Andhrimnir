using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Andhrimnir.Persistence.Orders;
using Andhrimnir.Server;
using Andhrimnir.Server.Realtime;
using Andhrimnir.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Andhrimnir.Domain.UserRole;

namespace Andhrimnir.Tests;

public sealed class EndpointAuthorizationTests
{
    [Fact]
    public async Task ProductionApiRoutesMatchTheRoleMatrix()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddSignalR();
        builder.Services.AddDbContext<AndhrimnirDbContext>();
        builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        builder.Services.AddScoped<UserPasswords>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LoginAttempts>();
        builder.Services.AddSingleton<MenuPhotos>();
        builder.Services.AddSingleton<MenuUpdates>();
        builder.Services.AddSingleton<OrderUpdates>();
        builder.Services.AddScoped<WalletLedger>();
        builder.Services.AddScoped<MenuStock>();
        builder.Services.AddScoped<CapacityBookings>();
        builder.Services.AddScoped<OrderCheckout>();
        builder.Services.AddScoped<OrderCancellations>();

        await using var app = builder.Build();
        app.MapApplicationEndpoints();

        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/api/", StringComparison.Ordinal))
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(method =>
                (Key: method + " " + endpoint.RoutePattern.RawText!.TrimEnd('/'), Endpoint: endpoint)))
            .ToDictionary(route => route.Key, route => route.Endpoint);

        var expected = new Dictionary<string, UserRole[]?>();
        void Expect(UserRole[]? roles, params string[] paths)
        {
            foreach (var path in paths) expected.Add(path, roles);
        }

        Expect(null, "POST /api/auth/login", "GET /api/auth/session", "DELETE /api/auth/session", "PUT /api/auth/password");
        Expect([Klant, Keuken, Kassa, Beheer], "GET /api/wallet");
        Expect([Kassa, Beheer], "POST /api/accounts", "POST /api/accounts/{userId:int}/code",
            "GET /api/event-settings", "PUT /api/event-settings", "PUT /api/event-settings/ordering-paused");
        Expect([Keuken, Beheer], "GET /api/kitchen/orders", "POST /api/kitchen/orders/{partId:long}/status",
            "GET /api/devices", "GET /api/devices/{id:int}", "POST /api/devices", "PUT /api/devices/{id:int}",
            "GET /api/capacity", "GET /api/order-cancellations", "POST /api/order-cancellations/{partId:long}/decision",
            "POST /api/menu/categories", "PUT /api/menu/categories/{id:int}", "DELETE /api/menu/categories/{id:int}",
            "POST /api/menu/items", "PUT /api/menu/items/{id:int}", "DELETE /api/menu/items/{id:int}",
            "PUT /api/menu/items/{id:int}/pause", "PUT /api/menu/items/{id:int}/photo", "DELETE /api/menu/items/{id:int}/photo");
        Expect([Klant, Keuken, Beheer], "GET /api/menu", "GET /api/menu/categories/{id:int}", "GET /api/menu/items/{id:int}",
            "GET /api/menu/allergens", "GET /api/menu/items/{id:int}/photo", "POST /api/menu/items/{itemId:int}/option-quote");
        Expect([Beheer], "POST /api/menu/items/{id:int}/restock", "GET /api/menu/options", "GET /api/menu/options/{id:int}",
            "POST /api/menu/options", "PUT /api/menu/options/{id:int}", "DELETE /api/menu/options/{id:int}",
            "POST /api/menu/options/{id:int}/restock", "GET /api/menu/items/{itemId:int}/option-groups/{groupId:int}",
            "POST /api/menu/items/{itemId:int}/option-groups", "PUT /api/menu/items/{itemId:int}/option-groups/{groupId:int}",
            "DELETE /api/menu/items/{itemId:int}/option-groups/{groupId:int}");
        Expect([Klant, Beheer], "POST /api/capacity/plan");
        Expect([Klant], "GET /api/orders", "POST /api/orders", "GET /api/orders/{id:long:min(1)}", "POST /api/orders/{orderId:long}/cancellation-requests");

        Assert.Equal(expected.Keys.Order(), routes.Keys.Order());
        var policies = app.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = app.Services.GetRequiredService<IAuthorizationService>();
        foreach (var (route, roles) in expected)
        {
            var endpoint = routes[route];
            var policy = await AuthorizationPolicy.CombineAsync(policies,
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());

            if (roles is null)
            {
                Assert.Null(policy);
                continue;
            }

            Assert.NotNull(policy);
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            await CheckAsync(false);
            foreach (var role in Enum.GetValues<UserRole>())
                await CheckAsync(roles.Contains(role), role);
            await CheckAsync(roles.Contains(Klant) || roles.Contains(Kassa), Klant, Kassa);

            async Task CheckAsync(bool allowed, params UserRole[] assigned)
            {
                var claims = assigned.Select(role => new Claim(ClaimTypes.Role, role.ToString()));
                var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, assigned.Length == 0 ? null : "RoleMatrix"));
                var decision = await authorization.AuthorizeAsync(principal, endpoint, policy);
                Assert.True(decision.Succeeded == allowed, $"{route} / {string.Join(", ", assigned)}: expected access {allowed}.");
            }
        }
    }
}
