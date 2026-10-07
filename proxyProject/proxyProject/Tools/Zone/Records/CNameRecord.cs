namespace proxyProject.Tools.Zone.Records;

public record CNameRecord : IZoneData
{
    public string CName { get; init; }
}