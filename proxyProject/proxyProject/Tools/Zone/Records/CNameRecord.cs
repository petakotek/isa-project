namespace proxyProject.Tools.Zone.Records;

public record CNameRecord : IZoneData
{
    public required string? CName { get; set; } = null;
}