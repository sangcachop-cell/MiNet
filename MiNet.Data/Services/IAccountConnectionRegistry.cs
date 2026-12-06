namespace MiNet.Data.Services;

public sealed record ActiveAccountConnection(
    string ConnectionId,
    int UserId,
    bool IsBearer,
    string CredentialStamp,
    Action Abort);

public interface IAccountConnectionRegistry
{
    void Register(string connectionId, int userId, bool isBearer, string credentialStamp, Action abort);
    void Unregister(string connectionId);
    void AbortUserConnections(int userId, Func<ActiveAccountConnection, bool>? predicate = null);
    IReadOnlyList<ActiveAccountConnection> SnapshotConnections();
}
