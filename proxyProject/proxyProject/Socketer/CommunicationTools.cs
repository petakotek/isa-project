using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using proxyProject.Debug;
using proxyProject.Enums;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Socketer;

public class CommunicationTools
{
    private readonly Logger _logger;
    
    private readonly Dictionary<string, int> _dictionaryRev = new()
    {
        {"A", 1}, {"AAAA", 28}, {"MX", 15}, {"SOA", 6}, {"CNAME", 5}, {"NS", 5}, {"ANY", 255}
    };
    
    public CommunicationTools()
    {
        _logger = new Logger();
    }
    
    public byte[] ParseResponse(QueryRecord query)
    {
        byte[] response = [];
        switch (query.ErrorNumber)
        {
            case RCodes.NOTIMP: // NOTIMP
                response = GenerateErrorResponse(RCodes.NOTIMP, query);
                break;
            case RCodes.FORMERR: // FORMERR
                response = GenerateErrorResponse(RCodes.FORMERR, query);
                break;
            case RCodes.REFUSED: // REFUSED
                response = GenerateErrorResponse(RCodes.REFUSED, query);
                break;
        }

        return response;
    }
    
    public byte[] CheckLoadedZones(EndPoint client, QueryRecord query,
        List<ZoneFileArguments> zoneArguments)
    {
        byte[] response = [];
        string questionName = query.QuestionRecord!.Qname;
        
        var zoneFile = zoneArguments
            .Where(zone => questionName.Equals(zone.Origin, StringComparison.OrdinalIgnoreCase) ||
                           questionName.EndsWith("." + zone.Origin, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(zone => zone.Origin!.Length)
            .FirstOrDefault();

        if (zoneFile is not null)
        {
            response = GenerateLocalResponse(query, client, zoneFile, zoneArguments);
        }
        
        return response;
    }
    
    public byte[] GenerateLocalResponse(QueryRecord query, EndPoint client, ZoneFileArguments zoneFile,
        List<ZoneFileArguments> zoneArguments)
    {
        bool nameExists = false;
        bool addSoa = false;
        bool answerEveryType = false;
        
        ZoneFileRowStruct? row = zoneFile.Rows[query.QuestionRecord!.Qname].FirstOrDefault();
        
        // headerID + flags
        byte[] header;
        if (row != null)
        {
            if (query.QuestionRecord.Qtype == _dictionaryRev["ANY"])
            {
                answerEveryType = true;
            }
            nameExists = true;
            // name exists
            header = BuildHeaderAndFlags(rCode: 0, isLocal: true, query);
        }
        else // I know I should add SOA
        {
            addSoa = true;
            header = BuildHeaderAndFlags(rCode: (int)RCodes.NXDOMAIN, isLocal: true, query);
        }

        IEnumerable<ZoneFileRowStruct>? records = zoneFile.Rows[query.QuestionRecord.Qname]
            .Where(type => type.Type == query.QuestionRecord.Qtype);
        
        if (answerEveryType) // ANY included in question
        {
            records = zoneFile.Rows[query.QuestionRecord.Qname];
        }

        byte[] optRecord = [];
        if (query.GenerateOpt)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10, 2),
                query.HeaderRecord!.ArCount); // Additional count
            optRecord = CreateOptRecord();
        }

        byte[] answers = [];
        int answersCount = 0;
        byte[] authorities = [];
        int authoritiesCount = 0;
        
        if (!answerEveryType && nameExists && row!.Type == _dictionaryRev["CNAME"] && query.QuestionRecord.Qtype != _dictionaryRev["CNAME"])
        {
            answers = answers.Concat(GetCNameAnswers(row, query, zoneFile, ref answersCount, 1,
                zoneArguments, ref nameExists, ref addSoa)).ToArray();
        }
        
        foreach (var record in records)
        {
            row = record;
            if (nameExists && row.Type == _dictionaryRev["CNAME"] && query.QuestionRecord.Qtype != _dictionaryRev["CNAME"])
            {
                answers = answers.Concat(GetCNameAnswers(row, query, zoneFile, ref answersCount, 1,
                    zoneArguments, ref nameExists, ref addSoa)).ToArray();
            }
            else
            {
                var currentRecord = GenerateRRecords(row, ref answersCount);
                if (currentRecord.Length == 0) // is length is 0 it means, its unsupported type what i was asking about
                {
                    addSoa = true;
                }
                else
                {
                    answers = answers.Concat(currentRecord).ToArray();
                }
            }
        }
        
        if (addSoa || answers.Length == 0)
        {
            var soaRow = zoneFile.Rows[zoneFile.Origin!].FirstOrDefault(type => type.Type == _dictionaryRev["SOA"]);
            authorities = GenerateRRecords(soaRow!, ref authoritiesCount, isSoa: true);
        }
        
        if (nameExists)
        {
            _logger.LogMessage(client, query.QuestionRecord.Qname, query.QuestionRecord.Qtype,
                nameof(Verdicts.local), "NOERROR");
        }
        else
        {
            _logger.LogMessage(client, query.QuestionRecord.Qname, query.QuestionRecord.Qtype,
                nameof(Verdicts.local), "NXDOMAIN");
        }
        
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6, 2), (ushort)answersCount); // Answer count
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8, 2), (ushort)authoritiesCount); // Authority count
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), query.HeaderRecord!.QdCount); // Question count
        
        byte[] response = header
            .Concat(query.QuestionRecord!.QuestionData!)
            .Concat(answers)
            .Concat(authorities)
            .Concat(optRecord)
            .ToArray();
        
        return response;
    }
    
    
    public byte[] GetCNameAnswers(ZoneFileRowStruct row, QueryRecord query, ZoneFileArguments? zoneFile,
        ref int answersCount, int hop, List<ZoneFileArguments> zoneArguments, ref bool nameExists, ref bool addSoa)
    {
        var visitedNames = new HashSet<string>();
        byte[] answers;
        answers = GenerateRRecords(row, ref answersCount);
        visitedNames.Add(row.Owner);
        while (true)
        {
            if (hop >= 8)
            {
                // already reached 8 hops
                break;
            }
            byte[] currentAnswer = [];
            string cname = ((CNameRecord)row.RData!).CName;
            
            var rowToCheck = zoneFile!.Rows[cname]
                .Where(type => type.Type == query.QuestionRecord!.Qtype)
                .ToArray();

            if (rowToCheck.Length == 0) // current CNAME record doesnt have type I want (A, AAAA etc.)
            {
                var currentRow = zoneFile.Rows[cname].FirstOrDefault();
                if (currentRow is not null)
                {
                    if (currentRow.Type == _dictionaryRev["CNAME"])
                    {
                        if (visitedNames.Contains(currentRow.Owner))
                        {
                            break; // cycle
                        }

                        currentAnswer = GenerateRRecords(currentRow, ref answersCount);
                        answers = answers.Concat(currentAnswer).ToArray();
                        visitedNames.Add(currentRow.Owner);
                        row = currentRow;
                        hop++;
                        continue;
                    }

                    // if ANY included, its valid because it is not CNAME anymore
                    if (query.QuestionRecord!.Qtype == _dictionaryRev["*"])
                    {
                        if (visitedNames.Contains(currentRow.Owner))
                        {
                            break; // cycle
                        }

                        currentAnswer = GenerateRRecords(currentRow, ref answersCount);
                        answers = answers.Concat(currentAnswer).ToArray();
                        break;
                    }

                    addSoa = true;
                    break;
                }

                zoneFile = GetZoneFileWhereName(cname, zoneArguments);
                if (zoneFile == null)
                {
                    addSoa = true;
                    nameExists = false;
                    break; // not found
                }
            }
           
            foreach (var record in rowToCheck)
            {
                currentAnswer = GenerateRRecords(record, ref answersCount);
                answers = answers.Concat(currentAnswer).ToArray();
            }
            
            break; // end
        }

        return answers;
    }
    
    public ZoneFileArguments? GetZoneFileWhereName(string cname, List<ZoneFileArguments> zoneArguments)
    {
        cname += '.';
        foreach (var zoneArgument in zoneArguments)
        {
            if (zoneArgument.Rows[cname].FirstOrDefault() != null)
            {
                return zoneArgument;
            }
        }
        return null;
    }
    
    public byte[] GenerateRRecords(ZoneFileRowStruct row, ref int answersCount, bool isSoa = false)
    {
        // getting name for answer or authority
        byte[] name = EncodeDnsName(row.Owner);
        int offset = name.Length;
        ushort type = (ushort)row.Type;
        ushort qClass = 1; // IN
        
        byte[] rdata = GetRData(row.RData);
        if (rdata.Length == 0)
        {
            return [];
        }
        ushort rdlen = (ushort)rdata.Length;

        byte[] rRecord = new byte[offset + 10 + rdlen];
        
        name.CopyTo(rRecord, 0); // name set
        BinaryPrimitives.WriteUInt16BigEndian(rRecord.AsSpan(offset, 2), type);
        offset += 2;
        BinaryPrimitives.WriteUInt16BigEndian(rRecord.AsSpan(offset, 2), qClass);
        offset += 2;
        
        uint ttl = row.Ttl;
        if (isSoa)
            ttl = Math.Min(row.Ttl, ((SoaRecord)row.RData!).Minimum);
        
        BinaryPrimitives.WriteUInt32BigEndian(rRecord.AsSpan(offset, 4), ttl);
        offset += 4;
        BinaryPrimitives.WriteUInt16BigEndian(rRecord.AsSpan(offset, 2), rdlen);
        offset += 2;
        rdata.CopyTo(rRecord, offset);
        answersCount++;
        
        return rRecord;
    }
    
    public byte[] GetRData(IZoneData? rowRData) => rowRData switch
    {
        ARecord aRecord => aRecord.Address.GetAddressBytes(),
        CNameRecord cRecord => EncodeDnsName(cRecord.CName),
        DnsRecord dnsRecord => EncodeDnsName(dnsRecord.DnsName),
        MxRecord mxRecord => EncodeMxRData(mxRecord),
        SoaRecord soaRecord => GetSoaRDataFormat(soaRecord),
        null => [],
        _ => throw new ArgumentOutOfRangeException(nameof(rowRData), rowRData, null)
    };
    
    public byte[] GetSoaRDataFormat(SoaRecord soaRecord)
    {
        int offset = 0;
        byte[] mName = EncodeDnsName(soaRecord.MName);
        byte[] rName = EncodeDnsName(soaRecord.Rname);
        
        byte[] soaAnswer = new byte[rName.Length + mName.Length + 20];
        mName.CopyTo(soaAnswer, offset);
        offset += mName.Length;
        rName.CopyTo(soaAnswer, offset);
        offset += rName.Length;
        BinaryPrimitives.WriteUInt32BigEndian(soaAnswer.AsSpan(offset, 4), soaRecord.Serial);
        offset += 4;
        BinaryPrimitives.WriteUInt32BigEndian(soaAnswer.AsSpan(offset, 4), soaRecord.Refresh);
        offset += 4;
        BinaryPrimitives.WriteUInt32BigEndian(soaAnswer.AsSpan(offset, 4), soaRecord.Retry);
        offset += 4;
        BinaryPrimitives.WriteUInt32BigEndian(soaAnswer.AsSpan(offset, 4), soaRecord.Expire);
        offset += 4;
        BinaryPrimitives.WriteUInt32BigEndian(soaAnswer.AsSpan(offset, 4), soaRecord.Minimum);
        return soaAnswer;
    }
    
    public byte[] EncodeDnsName(string domain)
    {
        if (domain == ".")
            return new byte[] { 0 };

        string name = domain.EndsWith(".") ? domain[..^1] : domain;
        using var output = new MemoryStream();

        foreach (string label in name.Split('.'))
        {
            if (label.Length is < 1 or > 63 || label.Any(c => c > 127))
                throw new ArgumentException("Invalid DNS label.");

            byte[] bytes = Encoding.ASCII.GetBytes(label);
            output.WriteByte((byte)bytes.Length);
            output.Write(bytes, 0, bytes.Length);
        }

        output.WriteByte(0);

        if (output.Length > 255)
            throw new ArgumentException("DNS name exceeds 255 bytes.");

        return output.ToArray();
    }
    
    public byte[] EncodeMxRData(MxRecord record)
    {
        ushort preference = record.Preference;
        byte[] exchange = EncodeDnsName(record.Exchange);
        byte[] rdata = new byte[2 + exchange.Length];

        BinaryPrimitives.WriteUInt16BigEndian(rdata.AsSpan(0, 2), preference);

        exchange.CopyTo(rdata, 2);
        return rdata;
    }
    
    public byte[] GenerateErrorResponse(RCodes error, QueryRecord query)
    {
        byte[] header = BuildHeaderAndFlags(rCode: (int)error, isLocal: false, query);
        if (query.QuestionRecord is null) // if there is no question parsed, QDcount muset be zero
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), 0);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), query.HeaderRecord!.QdCount);
        }

        byte[] optRecord = [];
        if (query.GenerateOpt)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10, 2), query.HeaderRecord!.ArCount);
            optRecord = CreateOptRecord();
        }
        
        if (query.QuestionRecord is not null)
        {
            var concat = header.Concat(query.QuestionRecord.QuestionData!);
            return concat.Concat(optRecord).ToArray();
        }

        return header;
    }
    
    public byte[] CheckBlockedDomains(EndPoint client, QueryRecord query,
        List<LinkedList<string>> blockedDomains)
    {
        string domain = query.QuestionRecord!.Qname.TrimEnd('.');

        foreach (var blockedDomainList in blockedDomains)
        {
            foreach (var entry in blockedDomainList)
            {
                string blockedDomain = entry.Trim().TrimEnd('.');

                if (blockedDomain.Length == 0)
                    continue;

                bool matches =
                    domain.Equals(
                        blockedDomain,
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    domain.EndsWith(
                        "." + blockedDomain,
                        StringComparison.OrdinalIgnoreCase);

                if (!matches)
                    continue;

                _logger.LogMessage(client, query.QuestionRecord.Qname, query.QuestionRecord.Qtype,
                    nameof(Verdicts.blocked), "NXDOMAIN");

                byte[] response =
                    GenerateErrorResponse(RCodes.NXDOMAIN, query);
                
                return response;
            }
        }
        return [];
    }
    public bool CheckQueryName(byte[] dnsPacket, byte[] questionNameData)
    {
        int length = questionNameData.Length;
        
        return dnsPacket
            .AsSpan(12, length)
            .SequenceEqual(questionNameData);
    }
    
    public byte[] BuildHeaderAndFlags(int rCode, bool isLocal, QueryRecord query, bool headerIdZero = false)
    {
        byte[] header = new byte[12];
        
        if (headerIdZero)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), 0);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), query.HeaderRecord!.HeaderId);
        }
        
        int rcode = rCode;

        int qr = 1;
        int opcode = query.HeaderRecord!.OpCode;
        int rd = query.HeaderRecord.RdFlag;
        int cd = query.HeaderRecord.CdFlag;
        int ra = 1;
        int ad = 0, z = 0, aa = 0;
        if (isLocal)
        {
            aa = 1;
        }
        if (headerIdZero)
        {
            qr = query.HeaderRecord.QrFlag;
            opcode = query.HeaderRecord.OpCode;
            rd = query.HeaderRecord.RdFlag;
            cd = query.HeaderRecord.CdFlag;
            ra = query.HeaderRecord.RaFlag;
            ad = query.HeaderRecord.AdFlag;
            z = query.HeaderRecord.ZFlag;
            aa = query.HeaderRecord.AaFlag;
        }
        ushort flags = (ushort)(
            (qr << 15)      |
            (opcode << 11)  |
            (rd << 8)       |
            (ra << 7)       |
            (z << 6)        |
            (ad << 5)       |
            (cd << 4)       |
            (aa << 10)      |
            rcode
        );
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2, 2), flags);
        return header;
    }

    public byte[] BuildRequest(QueryRecord query)
    {
        byte[] request = [];
        byte[] header = BuildHeaderAndFlags(rCode: 0, isLocal: false, query, headerIdZero: true);
        byte[] optRecord = [];
        
        if (query.GenerateOpt)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10, 2), query.HeaderRecord!.ArCount);
            optRecord = CreateOptRecord();
        }
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), query.HeaderRecord!.QdCount);
        
        return request
            .Concat(header)
            .Concat(query.QuestionRecord!.QuestionData!)
            .Concat(optRecord)
            .ToArray();
    }

    public byte[] CreateOptRecord(ushort udpPayloadSize = 1232)
    {
        byte[] opt = new byte[11];
        BinaryPrimitives.WriteUInt16BigEndian(opt.AsSpan(1, 2), 41);
        BinaryPrimitives.WriteUInt16BigEndian(opt.AsSpan(3, 2), udpPayloadSize);
        return opt;
    }

    public HttpClient CreateUpstreamClient(bool insecure)
    {
        var handler = new SocketsHttpHandler();
        handler.AllowAutoRedirect = false;
        X509ChainPolicy? policy = null;
        if (insecure) // only if user pass --insecure
        {
            handler.SslOptions.RemoteCertificateValidationCallback =
                (_, _, _, _) => true;
        }
        else if (Environment.GetEnvironmentVariable("SSL_CERT_FILE") != null)
        {
            var path = Environment.GetEnvironmentVariable("SSL_CERT_FILE");

            policy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                RevocationMode = handler.SslOptions.CertificateRevocationCheckMode
            };
            policy.CustomTrustStore.ImportFromPemFile(path!);
        }
        else // trust system
        {
            policy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.System,
                RevocationMode = handler.SslOptions.CertificateRevocationCheckMode
            };
        }
        
        handler.SslOptions.CertificateChainPolicy = policy;
        
        HttpClient client = new HttpClient(handler);
        
        client.DefaultRequestHeaders
            .Accept
            .Add(new MediaTypeWithQualityHeaderValue("application/dns-message"));
        return client;
    }
}