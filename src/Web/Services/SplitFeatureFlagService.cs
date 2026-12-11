using DeviceAPI.Manager.Business.Interfaces;
using Splitio.Services.Client.Classes;
using Splitio.Services.Client.Interfaces;

namespace DeviceAPI.Manager.Web.Services;

/// <summary>
/// Evalúa feature flags contra Split (Harness FME). Si falta la API key o el SDK no puede
/// inicializarse, se degrada a "apagado": nunca bloquea el arranque ni rompe la API por un
/// problema de Split. Ver docs/split-feature-flags.md para cómo configurar la cuenta.
/// </summary>
public class SplitFeatureFlagService : IFeatureFlagService, IDisposable
{
    private readonly ISplitClient? _client;
    private readonly ILogger<SplitFeatureFlagService> _logger;

    public SplitFeatureFlagService(IConfiguration configuration, ILogger<SplitFeatureFlagService> logger)
    {
        _logger = logger;

        var apiKey = configuration["FeatureFlags:Split:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning(
                "FeatureFlags:Split:ApiKey no configurado; los feature flags quedan deshabilitados (fail-safe).");
            return;
        }

        try
        {
            var factory = new SplitFactory(apiKey, new ConfigurationOptions());
            _client = factory.Client();
            _client.BlockUntilReady(10_000);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo inicializar el cliente de Split; feature flags deshabilitados.");
            _client = null;
        }
    }

    public bool IsEnabled(string flagName)
    {
        if (_client is null) return false;

        // Key aleatoria por request (no un ID de usuario/dispositivo), a propósito: así el
        // porcentaje de rollout configurado en Split se nota en cada refresh en vez de
        // "pegarse" siempre al mismo tratamiento para la misma persona.
        var key = Guid.NewGuid().ToString();
        try
        {
            return _client.GetTreatment(key, flagName) == "on";
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error evaluando el flag '{Flag}' en Split", flagName);
            return false;
        }
    }

    public void Dispose() => _client?.Destroy();
}
