namespace proxyProject.Tools.Zone.Records;

public record ZoneFileArguments
{
    public string? Origin { get; set; }
    // if not specified, origin TTL is used for every rdata
    public uint OriginTtl { get; set; }
    
    public ILookup<string, ZoneFileRowStruct> Rows { get; set; } = null!;
    public void Load(List<ZoneFileRowStruct> rows) => Rows = rows.ToLookup(r => r.Owner,
        StringComparer.OrdinalIgnoreCase);
}

public record ZoneFileRowStruct
{
    public string Owner { get; set; } = "";
    public uint Ttl { get; set; }
    public bool InIncluded { get; set; }
    public int Type { get; set; }
    public IZoneData? RData { get; set; }
}

