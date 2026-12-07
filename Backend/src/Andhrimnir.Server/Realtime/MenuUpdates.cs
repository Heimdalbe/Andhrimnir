using Microsoft.AspNetCore.SignalR;

namespace Andhrimnir.Server.Realtime;

public sealed class MenuUpdatesHub : Hub<IMenuUpdatesClient> { }

public interface IMenuUpdatesClient
{
    Task MenuChanged();
}

public sealed class MenuUpdates(IHubContext<MenuUpdatesHub, IMenuUpdatesClient> hub)
{
    public Task PublishAsync() => hub.Clients.All.MenuChanged();
}
