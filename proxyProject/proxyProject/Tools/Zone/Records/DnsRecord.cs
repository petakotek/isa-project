namespace proxyProject.Tools.Zone.Records;

public record DnsRecord : IZoneData
{
    public string DnsName { get; init; }
}