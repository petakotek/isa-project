namespace proxyProject.Tools.Zone.Records;

public record MxRecord : IZoneData
{
    public required string? Preference { get; set; } = null;
    public required string? Exchange { get; set; } = null;
}