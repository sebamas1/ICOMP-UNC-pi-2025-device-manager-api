namespace DeviceAPI.Manager.Data.Entities;

public class Device
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Status { get; set; }

    /// <summary>
    /// Último momento en que algún sensor de este device recibió un reporte real (PUT desde
    /// el device-agent). Null si nunca reportó nada. Usado para el healthcheck "¿está online?".
    /// </summary>
    public DateTime? LastSeenAt { get; set; }

    public Device(int id, string name, string status)
    {
        Id = id;
        Name = name;
        Status = status;
    }
}