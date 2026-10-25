namespace proxyProject.Tools.Zone.Records;

public record ZoneFileRowStruct
{
    public string? Owner { get; set; }
    public int Ttl { get; set; }
    public bool InIncluded { get; set; }
    public string? Type { get; set; }
    public IZoneData? RData { get; set; }
}