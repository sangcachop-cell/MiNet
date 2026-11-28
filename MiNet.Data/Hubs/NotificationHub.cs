using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MiNet.Data.Hubs
{
    [Authorize]
    public class NotificationHub : Hub
    {

    }
}
