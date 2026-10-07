namespace proxyProject.Tools.Zone.Records;

public record AaaaRecord : IZoneData
{
    public string Address { get; init; }
}