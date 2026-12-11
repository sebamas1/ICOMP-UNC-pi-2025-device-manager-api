using DeviceAPI.Manager.Business.Interfaces;
using Microsoft.AspNetCore.Mvc;
using DeviceAPI.Manager.Web.Dtos;
using DeviceAPI.Manager.Data.Entities;

namespace DeviceAPI.Manager.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DevicesController(IDeviceService service, IFeatureFlagService featureFlags, IConfiguration configuration) : ControllerBase
{
    private readonly IDeviceService _service = service;
    private readonly IFeatureFlagService _featureFlags = featureFlags;
    private readonly IConfiguration _configuration = configuration;

    [HttpGet]
    public ActionResult<IEnumerable<DeviceDto>> GetAll()
    {
        var items = _service.GetAll()
            .Select(d => new DeviceDto(d.Id, d.Name, d.Status, new List<SensorDto>()));
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public ActionResult<DeviceDto> GetById(int id)
    {
        var d = _service.GetById(id);
        if (d is null) return NotFound();
        return Ok(new DeviceDto(d.Id, d.Name, d.Status, new List<SensorDto>()));
    }

    // Umbral de "online": el device-agent reporta DOOR1 cada report_interval (2s por defecto)
    // aunque no cambie nada, así que esto funciona como heartbeat. 10s tolera algún hueco de red
    // sin parpadear a offline, pero detecta en pocos segundos si el agente realmente se cayó.
    private static readonly TimeSpan OnlineThreshold = TimeSpan.FromSeconds(10);

    [HttpGet("{id:int}/status")]
    public ActionResult<DeviceStatusDto> GetStatus(int id)
    {
        var device = _service.GetById(id);
        if (device is null) return NotFound();
        var online = device.LastSeenAt is { } lastSeen && DateTime.UtcNow - lastSeen < OnlineThreshold;
        return Ok(new DeviceStatusDto(online, device.LastSeenAt));
    }

    [HttpGet("{deviceId:int}/sensors")]
    public ActionResult<IEnumerable<SensorDto>> GetSensors(int deviceId)
    {
        var sensors = _service.GetSensors(deviceId);
        if (sensors is null || !sensors.Any()) return NotFound();
        return Ok(sensors.Select(s => new SensorDto(s.Id, s.Name, s.Type, s.Value, s.Status, IsThresholdAlertActive(s))));
    }

    [HttpGet("{deviceId:int}/sensors/{sensorId:int}")]
    public ActionResult<SensorDto> GetSensor(int deviceId, int sensorId)
    {
        var sensor = _service.GetSensor(deviceId, sensorId);
        if (sensor is null) return NotFound();
        return Ok(new SensorDto(sensor.Id, sensor.Name, sensor.Type, sensor.Value, sensor.Status, IsThresholdAlertActive(sensor)));
    }

    [HttpGet("{deviceId:int}/sensors/{sensorId:int}/status")]
    public ActionResult<string> GetSensorStatus(int deviceId, int sensorId)
    {
        var sensor = _service.GetSensor(deviceId, sensorId);
        if (sensor is null) return NotFound();
        return Ok(sensor.Status);
    }

    [HttpPost]
    public ActionResult<DeviceDto> CreateDevice([FromBody] DeviceDto dto)
    {
        var device = new Device(dto.Id, dto.Name, dto.Status);
        if (device is null) return BadRequest("Invalid device data");
        var created = _service.Create(device);
        return CreatedAtAction(nameof(GetById), new { id = created.Id },
            new DeviceDto(created.Id, created.Name, created.Status, new List<SensorDto>()));
    }

    [HttpPost("{deviceId:int}/sensors")]
    public ActionResult<SensorDto> CreateSensor(int deviceId, [FromBody] SensorDto dto)
    {
        var sensor = new Sensor(dto.Id, dto.Name, dto.Type, dto.Value, deviceId);
        if (sensor is null) return BadRequest("Invalid sensor data");

        var created = _service.AddSensor(deviceId, sensor);
        if (created is null) return NotFound(); // Device inexistente
        return CreatedAtAction(nameof(GetSensor),
            new { deviceId, sensorId = created.Id },
            new SensorDto(created.Id, created.Name, created.Type, created.Value, created.Status));
    }

    [HttpPut("{id:int}")]
    public ActionResult<DeviceDto> UpdateDevice(int id, [FromBody] DeviceDto dto)
    {
        var existing = _service.GetById(id);
        if (existing is null) return NotFound($"Device with ID {id} not found.");

        existing.Name = dto.Name;
        existing.Status = dto.Status;

        _service.Update(id, existing);
        return Ok(new DeviceDto(existing.Id, existing.Name, existing.Status, new List<SensorDto>()));
    }

    [HttpPut("{deviceId:int}/sensors/{sensorId:int}")]
    public ActionResult<SensorDto> UpdateSensor(int deviceId, int sensorId, [FromBody] SensorDto dto)
    {
        var existing = _service.GetSensor(deviceId, sensorId);
        if (existing is null) return NotFound($"Sensor with ID {sensorId} not found for device {deviceId}.");

        existing.Name = dto.Name;
        existing.Type = dto.Type;
        existing.Value = dto.Value;

        _service.UpdateSensor(deviceId, sensorId, existing);
        return Ok(new SensorDto(existing.Id, existing.Name, existing.Type, existing.Value, existing.Status));
    }

    [HttpDelete("{id:int}")]
    public void DeleteDevice(int id)
    {
        _service.Delete(id);
    }

    [HttpDelete("{deviceId:int}/sensors/{sensorId:int}")]
    public void DeleteSensor(int deviceId, int sensorId)
    {
        _service.DeleteSensor(deviceId, sensorId); // No se devuelve nada, pero se podría retornar un status code específico si se desea
    }

    [HttpGet("health")]
    public ActionResult GetHealth() => Ok(new { status = "healthy" });
    
    [HttpGet("{deviceId:int}/sensors/{sensorId:int}/history")]
    public ActionResult<IEnumerable<SensorReading>> GetSensorHistory(int deviceId, int sensorId, [FromQuery] int limit = 50)
    {
        var sensor = _service.GetSensor(deviceId, sensorId);
        if (sensor is null) return NotFound(); // Verificar que el sensor exista antes de obtener su historial

        var history = _service.GetSensorHistory(deviceId, sensorId, limit);
        return Ok(history);
    }

    // Lab 5 (Split, feature flag básico): el umbral decide SI hay algo para alertar (dato real
    // del sensor); el flag decide si la funcionalidad de mostrar esa alerta está habilitada para
    // este request. Se evalúa con key aleatoria por request (ver SplitFeatureFlagService) para que
    // el % de rollout configurado en Split se note en cada refresh, en vez de pegarse siempre al
    // mismo resultado. Ver docs/split-feature-flags.md.
    private bool IsThresholdAlertActive(Sensor sensor)
    {
        double? max = sensor.Type switch
        {
            "Temperature" => _configuration.GetValue<double?>("FeatureFlags:ThresholdAlert:TemperatureMax"),
            "Humidity" => _configuration.GetValue<double?>("FeatureFlags:ThresholdAlert:HumidityMax"),
            _ => null
        };

        if (max is null || sensor.Value <= max) return false;

        var flagName = _configuration["FeatureFlags:ThresholdAlert:FlagName"] ?? "threshold-alert";
        return _featureFlags.IsEnabled(flagName);
    }
}