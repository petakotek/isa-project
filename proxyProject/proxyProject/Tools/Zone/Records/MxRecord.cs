namespace proxyProject.Tools.Zone.Records;

public record MxRecord : IZoneData
{
    /// <summary>
    ///  2 byte length
    /// </summary>
    public required ushort Preference { get; set; }
    /// domain name
    public required string Exchange { get; set; }
}