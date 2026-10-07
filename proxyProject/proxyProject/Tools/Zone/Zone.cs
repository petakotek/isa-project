using proxyProject.Tools.Zone.Records;

namespace proxyProject.Tools.Zone;

public struct ZoneFileArguments
{
    public string Origin { get; init; }
    // if not specified, origin TTL is used for every rdata
    public int OriginTtl { get; init; }
    public ZoneFileRowStruct[] Rows { get; init; }
}

public class Zone : IZone
{
    public LinkedList<string> LoadZoneFile(string fileUrl)
    {
        return [];
    }
}