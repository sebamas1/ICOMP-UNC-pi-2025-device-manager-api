namespace DeviceAPI.Manager.Web.Dtos;

public class DeviceStatusDto
{
    public bool Online { get; set; }
    public DateTime? LastSeen { get; set; }

    public DeviceStatusDto(bool online, DateTime? lastSeen)
    {
        Online = online;
        LastSeen = lastSeen;
    }
}
