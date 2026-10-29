using System.Net;

namespace proxyProject.Tools.Zone.Records;

public record ARecord : IZoneData
{
    public required IPAddress Address { get; set; } = null;
}