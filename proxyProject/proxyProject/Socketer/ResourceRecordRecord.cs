namespace proxyProject.Socketer;

public record ResourceRecordRecord
{
    public string Name { get; set; } = "";
    public int NameLength { get; set; }
    public UInt16 Type { get; set; }
    public UInt16 RecordClass { get; set; }
    public UInt32 Ttl { get; set; }
    public UInt16 RdLen { get; set; }
    public byte[] Data { get; set; } = [];
}