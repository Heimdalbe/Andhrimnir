using Andhrimnir.Server.Realtime;

namespace Andhrimnir.Server;

internal static class ApplicationEndpoints
{
    internal static void MapApplicationEndpoints(this WebApplication app)
    {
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
        app.MapKitchenEndpoints();
        app.MapOrderCancellationEndpoints();
    }
}
