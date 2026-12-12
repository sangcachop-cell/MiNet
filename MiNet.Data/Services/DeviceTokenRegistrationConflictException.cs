namespace MiNet.Data.Services;

public sealed class DeviceTokenRegistrationConflictException : Exception
{
    public DeviceTokenRegistrationConflictException()
        : base("A newer device token registration is already active.")
    {
    }
}
