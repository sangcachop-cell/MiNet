using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IDeviceTokensService
    {
        Task<DeviceToken> RegisterOrUpdateAsync(int userId, string token, string platform, string? deviceName, long registrationSequence);
        Task<bool> UnregisterAsync(int userId, string token, long registrationSequence);
        Task<bool> UnregisterByIdAsync(int userId, int deviceId);
        Task<List<DeviceToken>> GetUserTokensAsync(int userId);
        Task RemoveTokensAsync(IEnumerable<string> tokens);
    }
}
