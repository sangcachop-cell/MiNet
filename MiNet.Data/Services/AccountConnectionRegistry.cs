namespace MiNet.Data.Services;

public sealed class AccountConnectionRegistry : IAccountConnectionRegistry
{
    private readonly Dictionary<string, ActiveAccountConnection> _connections = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public void Register(string connectionId, int userId, bool isBearer, string credentialStamp, Action abort)
    {
        lock (_gate)
        {
            _connections[connectionId] = new ActiveAccountConnection(
                connectionId, userId, isBearer, credentialStamp, abort);
        }
    }

    public void Unregister(string connectionId)
    {
        lock (_gate)
        {
            _connections.Remove(connectionId);
        }
    }

    public void AbortUserConnections(int userId, Func<ActiveAccountConnection, bool>? predicate = null)
    {
        List<ActiveAccountConnection> targets;
        lock (_gate)
        {
            targets = _connections.Values
                .Where(c => c.UserId == userId && (predicate == null || predicate(c)))
                .ToList();
        }

        foreach (var target in targets)
        {
            try
            {
                target.Abort();
            }
            catch
            {
                // Best-effort abort for connections closing concurrently.
            }
        }
    }

    public IReadOnlyList<ActiveAccountConnection> SnapshotConnections()
    {
        lock (_gate)
        {
            return _connections.Values.ToList();
        }
    }
}
