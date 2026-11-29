using System.Collections.Generic;

namespace MiNet.Data.Services
{
    public interface IChatConnectionTracker
    {
        void AddConnection(int userId, string connectionId);
        void RemoveConnection(int userId, string connectionId);
        IReadOnlyCollection<string> GetConnections(int userId);
    }
}
