namespace DeviceAPI.Manager.Business.Interfaces;

public interface IFeatureFlagService
{
    bool IsEnabled(string flagName);
}
