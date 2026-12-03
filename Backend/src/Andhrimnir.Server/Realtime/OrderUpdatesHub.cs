using Microsoft.AspNetCore.SignalR;

namespace Andhrimnir.Server.Realtime;

public sealed class OrderUpdatesHub : Hub<IOrderUpdatesClient>
{
    internal const string KitchenGroup = "kitchen";
    internal const string PickupGroup = "pickup";

    internal static string CustomerGroup(string customerId) => $"customer:{customerId}";

    public override async Task OnConnectedAsync()
    {
        if (Context.GetHttpContext()?.Request.Query["view"].ToString() == "pickup")
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, PickupGroup, Context.ConnectionAborted);
            await Clients.Caller.PickupChanged();
            return;
        }

        var user = Context.User;
        var userId = Context.UserIdentifier;
        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(userId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, CustomerGroup(userId), Context.ConnectionAborted);
        if (user.IsInRole("Keuken") || user.IsInRole("Beheer"))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, KitchenGroup, Context.ConnectionAborted);
            await Clients.Caller.KitchenChanged();
        }

        await Clients.Caller.OrdersChanged();
    }
}

public interface IOrderUpdatesClient
{
    Task OrdersChanged();
    Task KitchenChanged();
    Task PickupChanged();
}
