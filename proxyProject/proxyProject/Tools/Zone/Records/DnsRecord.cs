namespace proxyProject.Tools.Zone.Records;

public record DnsRecord : IZoneData
{
    public required string? DnsName { get; set; } = null;
}