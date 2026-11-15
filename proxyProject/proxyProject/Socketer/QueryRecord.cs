using proxyProject.Enums;

namespace proxyProject.Socketer;

// this record contains entire Query after message check
public record QueryRecord()
{
    public byte[] OriginalData { get; set; } = [];
    public bool GenerateOpt { get; set; } = false;
    public RCodes ErrorNumber { get; set; } = 0; // error where query was returned
    /// <summary>
    /// Specifies Header record structure
    /// </summary>
    public HeaderRecord? HeaderRecord { get; set; }
    /// <summary>
    /// Specifies Question record structure
    /// </summary>
    public QuestionRecord? QuestionRecord { get; set; }
    /// <summary>
    /// Specifies List of Answer record structures
    /// </summary>
    public List<ResourceRecordRecord>? AnswerRecords { get; set; }
    /// <summary>
    /// Specifies List of Authority record structures
    /// </summary>
    public List<ResourceRecordRecord>? AuthorityRecords { get; set; }
    /// <summary>
    /// Specifies List of Additional record structures
    /// </summary>
    public List<ResourceRecordRecord>? AdditionalRecords { get; set; }
}
public record HeaderRecord
{
    public UInt16 HeaderId { get; set; }
    public int QrFlag { get; set; }
    public int OpCode { get; set; }
    public int AaFlag { get; set; }
    public int TcFlag { get; set; }
    public int RdFlag { get; set; }
    public int RaFlag { get; set; }
    public int ZFlag { get; set; }
    public int AdFlag { get; set; }
    public int CdFlag { get; set; }
    public int RCode { get; set; }
    public UInt16 QdCount { get; set; }
    public UInt16 AnCount { get; set; }
    public UInt16 NsCount { get; set; }
    public UInt16 ArCount { get; set; }
}

public record QuestionRecord
{
    /// <summary>
    /// Question name
    /// </summary>
    public string Qname { get; set; } = "";
    /// <summary>
    /// Question type
    /// </summary>
    public ushort Qtype { get; set; }
    /// <summary>
    /// Question class
    /// </summary>
    public int Qclass { get; set; }

    /// <summary>
    /// Data byte-to-byte of <c>Question record</c>
    /// </summary>
    public byte[]? QuestionData { get; set; }
    
    public byte[]? QuestionNameData { get; set; }
}