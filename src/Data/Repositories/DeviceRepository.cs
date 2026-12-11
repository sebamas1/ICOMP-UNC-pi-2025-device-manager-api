using DeviceAPI.Manager.Data.Entities;
using DeviceAPI.Manager.Data.Interfaces;

namespace DeviceAPI.Manager.Data.Repositories;

public class DeviceRepository : IDeviceRepository
{
    private static readonly List<Device> _devices =
    [
        new Device(1, "Raspberry Pi", "online"),
        new Device(2, "ESP32", "offline"),
        new Device(3, "Arduino Mega", "online"),
    ];

    private static readonly List<Sensor> _sensors =
    [
        // Device 1 - Raspberry Pi
        new Sensor(1, "T1", "Temperature", 22.5, 1),
        new Sensor(2, "H1", "Humidity", 45.0, 1),
        new Sensor(5, "P1", "Pressure", 1012.8, 1),
        new Sensor(6, "L1", "Light", 280.0, 1),
        // Lazo HIL: DOOR1 lo reporta el device-agent (entrada GPIO), RELAY1 es el comando que el agente aplica (salida GPIO)
        new Sensor(11, "DOOR1", "Door", 0, 1),
        new Sensor(12, "RELAY1", "Relay", 0, 1),

        // Device 2 - ESP32
        new Sensor(3, "P2", "Pressure", 1013.25, 2),
        new Sensor(7, "T2", "Temperature", 24.0, 2),
        new Sensor(8, "H2", "Humidity", 50.5, 2),

        // Device 3 - Arduino Mega
        new Sensor(4, "P3", "Light", 300.0, 3),
        new Sensor(9, "S1", "Sound", 65.2, 3),
        new Sensor(10, "CO2", "CO₂", 415.0, 3),
    ];

    // Historial real de lecturas por sensor, poblado a medida que llegan PUTs (típicamente del
    // device-agent). Vacío hasta que alguien reporte algo: no se inventan datos "simulated".
    private static readonly Dictionary<int, List<SensorReading>> _history = [];
    private static readonly object _historyLock = new();
    private const int MaxHistoryPerSensor = 200;

    // El device-agent reporta cada ~2-3s (heartbeat), mucho más seguido de lo que tiene sentido
    // mostrar como historial: con ese ritmo, la ventana de 200 lecturas cubriría apenas ~7 minutos
    // y la UI se llena de filas casi idénticas. Muestreamos el historial a este intervalo mínimo;
    // LastSeenAt se sigue actualizando en cada reporte real, sin este throttle.
    private static readonly TimeSpan MinHistorySampleInterval = TimeSpan.FromSeconds(10);

    public IEnumerable<Device> GetAll() => _devices;
    public Device? GetById(int id) => _devices.FirstOrDefault(d => d.Id == id);
    public IEnumerable<Sensor> GetSensors(int deviceId) => _sensors.Where(s => s.DeviceId == deviceId);
    public Sensor? GetSensor(int deviceId, int sensorId) =>
        _sensors.FirstOrDefault(s => s.DeviceId == deviceId && s.Id == sensorId);
    public void Add(Device device) => _devices.Add(device);
    public void Update(Device device)
    {
        var existing = GetById(device.Id);
        if (existing is not null)
        {
            existing.Name = device.Name;
            existing.Status = device.Status;
        }
    }
    public void Delete(Device device) => _devices.Remove(device);
    public void AddSensor(Sensor sensor) => _sensors.Add(sensor);
    public void UpdateSensor(Sensor sensor)
    {
        var existing = GetSensor(sensor.DeviceId, sensor.Id);
        if (existing is not null)
        {
            existing.Type = sensor.Type;
            existing.Value = sensor.Value;
        }

        var device = GetById(sensor.DeviceId);
        if (device is not null) device.LastSeenAt = DateTime.UtcNow;

        lock (_historyLock)
        {
            if (!_history.TryGetValue(sensor.Id, out var readings))
            {
                readings = [];
                _history[sensor.Id] = readings;
            }
            var now = DateTime.UtcNow;
            if (readings.Count == 0 || now - readings[^1].Timestamp >= MinHistorySampleInterval)
            {
                readings.Add(new SensorReading(now, sensor.Value, "sensor"));
                if (readings.Count > MaxHistoryPerSensor) readings.RemoveAt(0);
            }
        }
    }
    public void DeleteSensor(Sensor sensor) => _sensors.Remove(sensor);

    public IEnumerable<SensorReading> GetSensorHistory(int sensorId, int limit)
    {
        lock (_historyLock)
        {
            if (!_history.TryGetValue(sensorId, out var readings)) return [];
            return readings.AsEnumerable().Reverse().Take(limit).ToList();
        }
    }
}
