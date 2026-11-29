using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IDeviceTokensService
    {
        Task<DeviceToken> RegisterOrUpdateAsync(int userId, string token, string platform, string? deviceName);
        Task<bool> UnregisterAsync(int userId, string token);
        Task<List<DeviceToken>> GetUserTokensAsync(int userId);
        Task RemoveTokensAsync(IEnumerable<string> tokens);
    }
}
