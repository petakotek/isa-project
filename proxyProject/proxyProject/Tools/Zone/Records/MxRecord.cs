namespace proxyProject.Tools.Zone.Records;

public record MxRecord : IZoneData
{
    /// <summary>
    ///  2 byte length
    /// </summary>
    public required int? Preference { get; set; } = null;
    /// domain name
    public required string? Exchange { get; set; } = null;
}