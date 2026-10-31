
namespace proxyProject.Tools.Zone.Records;

public record SoaRecord : IZoneData
{
    public required string MName { get; set; }
    public required string Rname { get; set; }
    public required uint Serial { get; set; }
    public required uint Refresh { get; set; }
    public required uint Retry { get; set; }
    public required uint Expire  { get; set; }
    public required uint Minimum  { get; set; }
}