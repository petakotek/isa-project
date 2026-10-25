namespace proxyProject.Tools.Zone.Records;

public record ARecord : IZoneData
{
    public required string? Address { get; set; } = null;
}