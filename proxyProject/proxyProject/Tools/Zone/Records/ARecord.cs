namespace proxyProject.Tools.Zone.Records;

public record ARecord : IZoneData
{
    public string Address { get; init; }
}