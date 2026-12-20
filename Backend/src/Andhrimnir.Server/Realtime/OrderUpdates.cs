using Microsoft.AspNetCore.SignalR;

namespace Andhrimnir.Server.Realtime;

public sealed class OrderUpdates(IHubContext<OrderUpdatesHub, IOrderUpdatesClient> hub)
{
    public Task PublishAsync(string customerId, bool pickupChanged)
    {
        var updates = new List<Task>
        {
            hub.Clients.Group(OrderUpdatesHub.CustomerGroup(customerId)).OrdersChanged(),
            hub.Clients.Group(OrderUpdatesHub.KitchenGroup).KitchenChanged()
        };

        if (pickupChanged)
            updates.Add(hub.Clients.Group(OrderUpdatesHub.PickupGroup).PickupChanged());

        return Task.WhenAll(updates);
    }
}
