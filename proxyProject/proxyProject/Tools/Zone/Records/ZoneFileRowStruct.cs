namespace proxyProject.Tools.Zone.Records;

public struct ZoneFileRowStruct
{
    public string Owner { get; init; }
    public int Ttl { get; init; }
    public bool InIncluded { get; init; }
    public IZoneData Data { get; init; }
}