namespace proxyProject.Tools.Zone.Records;

public record MxRecord : IZoneData
{
    public string Preference { get; init; }
    public string Exchange { get; init; }
}