namespace DeviceAPI.Manager.Web.Dtos;

public class SensorDto
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Type { get; set; }
    public double Value { get; set; }
    public string Status { get; set; }

    /// <summary>
    /// true si el valor está fuera del umbral configurado Y el feature flag de Split que
    /// habilita esta alerta está activo para este request (ver DevicesController.IsThresholdAlertActive).
    /// </summary>
    public bool ThresholdAlertActive { get; set; }

    public SensorDto(int id, string name, string type, double value, string status, bool thresholdAlertActive = false)
    {
        Id = id;
        Name = name;
        Type = type;
        Value = value;
        Status = status;
        ThresholdAlertActive = thresholdAlertActive;
    }
}