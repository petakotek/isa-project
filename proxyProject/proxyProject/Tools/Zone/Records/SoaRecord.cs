namespace proxyProject.Tools.Zone.Records;

public record SoaRecord : IZoneData
{
    public string MName { get; init; }
    public string Rname { get; init; }
    public string Serial { get; init; }
    public string Refresh { get; init; }
    public int Retry { get; init; }
    public int Expire  { get; init; }
    public int Minimum  { get; init; }
}