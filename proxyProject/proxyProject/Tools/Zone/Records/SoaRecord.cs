
namespace proxyProject.Tools.Zone.Records;

public record SoaRecord : IZoneData
{
    public required string? MName { get; set; } = null;
    public required string? Rname { get; set; } = null;
    public required string? Serial { get; set; } = null;
    public required string? Refresh { get; set; } = null;
    public required string? Retry { get; set; } = null;
    public required string? Expire  { get; set; } = null;
    public required string? Minimum  { get; set; } = null;
}