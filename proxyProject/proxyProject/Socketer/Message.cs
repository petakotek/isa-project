using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using proxyProject.Debug;
using proxyProject.Enums;

namespace proxyProject.Socketer;

public static class Message
{
    private const int OPCODE_QUERY = 0;
    private const int HEADER_SECTION_BYTES = 12;
    private const int OPT_RECORD_TYPE = 41;

    private const int QTYPE_IXFR = 251;
    private const int QTYPE_AXFR = 252;
    private const int QCLASS_IN = 1;
    
    public static QueryRecord? CheckMessage(EndPoint sender, SocketReceiveFromResult result, byte[] buffer)
    {
        QueryRecord queryRecord = new QueryRecord();
        Logger logger = new Logger();
        
        // CHECK #1 ---------------------------------------
        if (result.ReceivedBytes < 12)
        {
            logger.LogMessage(sender, "-", -1, nameof(Verdicts.dropped), "-");
            return null;
        }
        // CHECK #2 ---------------------------------------
        var qr = ReadBite(buffer[2], 7);
        if (qr == 1)
        {
            logger.LogMessage(sender, "-", -1, nameof(Verdicts.dropped), "-");
            return null;
        }
        
        var headerId = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(0, 2));
        var opcode = ReadFourBites(buffer[2], 3);
        HeaderRecord headerRecord = new()
        {
            HeaderId = headerId, QrFlag = qr, OpCode = opcode,
            AaFlag = ReadBite(buffer[2], 2), TcFlag = ReadBite(buffer[2], 1),
            RdFlag = ReadBite(buffer[2], 0), RaFlag = ReadBite(buffer[3], 7),
            ZFlag = ReadBite(buffer[3], 6), AdFlag = ReadBite(buffer[3], 5),
            CdFlag = ReadBite(buffer[3], 4), RCode = ReadFourBites(buffer[3], 0),
            QdCount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(4, 2)),
            AnCount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(6, 2)),
            NsCount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(8, 2)),
            ArCount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(10, 2))
        };
        queryRecord.HeaderRecord = headerRecord;
        
        // CHECK #3 ---------------------------------------
        if (opcode != OPCODE_QUERY)
        {
            queryRecord.ErrorNumber = RCodes.NOTIMP; // error where message check failed
            logger.LogMessage(sender, "-", -1, nameof(Verdicts.invalid), "NOTIMP");
            return queryRecord;
        }

        // CHECK #4 ---------------------------------------
        if (queryRecord.HeaderRecord.QdCount != 1)
        {
            queryRecord.ErrorNumber = RCodes.FORMERR;
            logger.LogMessage(sender, "-", -1, nameof(Verdicts.invalid), "FORMERR");
            return queryRecord;
        }
        
        // CHECK #5 ---------------------------------------
        string qnameValue = "";
        int qtype = 0;
        int qclass = 0;
        int startOffset = 0;
        if (!CheckQuestionSection(buffer[HEADER_SECTION_BYTES..], ref qnameValue, ref qtype, ref qclass, ref startOffset))
        {
            queryRecord.ErrorNumber = RCodes.FORMERR;
            logger.LogMessage(sender, "-", -1, nameof(Verdicts.invalid), "FORMERR");
            return queryRecord;
        }

        queryRecord.QuestionRecord = GetQuestionRecord(buffer[HEADER_SECTION_BYTES..]); // set question record and add data

        startOffset = HEADER_SECTION_BYTES + startOffset; // start offset is now pointing to Answer record if included
        
        // CHECK #6 ---------------------------------------
        var ancount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(6, 2));
        var nscount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(8, 2));
        var arcount = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(10, 2));
        
        var answerRecords = new List<ResourceRecordRecord>();
        if (ancount > 0)
        {
            ParseResourceRecords(buffer, ref startOffset, ancount, ref answerRecords);
            foreach (var record in answerRecords)
            {
                if (record.Type is OPT_RECORD_TYPE) // an OPT outside the additional section
                {
                    queryRecord.ErrorNumber = RCodes.FORMERR;
                    logger.LogMessage(sender, qnameValue, qtype, nameof(Verdicts.invalid), "FORMERR");
                    return queryRecord;
                }
            }
        }
        queryRecord.AnswerRecords = answerRecords;
        
        var authorityRecords = new List<ResourceRecordRecord>();
        if (nscount > 0)
        {
            ParseResourceRecords(buffer, ref startOffset, nscount, ref authorityRecords);
            foreach (var record in authorityRecords)
            {
                if (record.Type is OPT_RECORD_TYPE) // an OPT outside the additional section 
                {
                    queryRecord.ErrorNumber = RCodes.FORMERR;
                    logger.LogMessage(sender, qnameValue, qtype, nameof(Verdicts.invalid), "FORMERR");
                    return queryRecord;
                }
            }
        }
        
        queryRecord.AuthorityRecords = authorityRecords;
        var additionalRecords = new List<ResourceRecordRecord>();
        if (arcount > 0)
        {
            ParseResourceRecords(buffer, ref startOffset, arcount, ref additionalRecords);
            int optRecords = 0;
            foreach (var record in additionalRecords)
            {
                if (record.Type is OPT_RECORD_TYPE && record.Name == ".")
                {
                    queryRecord.GenerateOpt = true;
                    optRecords++;
                }

                // more than one OPT record OR non-root owner
                if (optRecords > 1 || (record.Type is OPT_RECORD_TYPE && record.Name != "."))
                {
                    queryRecord.GenerateOpt = false; // do not pass test 6, so no opt in additional record
                    queryRecord.ErrorNumber = RCodes.FORMERR;
                    logger.LogMessage(sender, qnameValue, qtype, nameof(Verdicts.invalid), "FORMERR");
                    return queryRecord;
                }
            }
        }
        queryRecord.AdditionalRecords = additionalRecords;
       
        // flags are checked before parsing RR
        // CHECK #7 ---------------------------------------
        if (qclass != QCLASS_IN)
        {
            queryRecord.ErrorNumber = RCodes.NOTIMP;
            logger.LogMessage(sender, qnameValue, qtype, nameof(Verdicts.invalid), "NOTIMP");
            return queryRecord;
        }

        // CHECK #8 ---------------------------------------
        if (qtype == QTYPE_IXFR || qtype == QTYPE_AXFR) //TODO: otestovat u TCP AXFR
        {
            queryRecord.ErrorNumber = RCodes.REFUSED;
            logger.LogMessage(sender, qnameValue, qtype, nameof(Verdicts.invalid), "REFUSED");
            return queryRecord;
        }
        
        return queryRecord;
    }
    
    private static void ParseResourceRecords(byte[] buffer, ref int startOffset, ushort ancount, ref List<ResourceRecordRecord> answerRecords)
    {
        
        for (int currentRecordIndex = 0; currentRecordIndex < ancount; currentRecordIndex++)
        {
            var record = new ResourceRecordRecord();
            List<char> nameList = new List<char>();
            int indexLengthCurrent = startOffset;
            string? pointerName = null;
            while (true)
            {
                if (indexLengthCurrent >= buffer.Length)
                    throw new FormatException("Truncated record owner.");
                int currentLabelLength = buffer[indexLengthCurrent];
                if ((currentLabelLength & 0xC0) == 0xC0)
                {
                    if (buffer.Length - indexLengthCurrent < 2)
                        throw new FormatException("Truncated compression pointer.");

                    pointerName =
                        $"0x{currentLabelLength:X2}{buffer[indexLengthCurrent + 1]:X2}";

                    indexLengthCurrent += 2;
                    break; // A pointer terminates the encoded name.
                }

                if (currentLabelLength == 0)
                {
                    indexLengthCurrent++;
                    break;
                }
                if (currentLabelLength >= 64)
                    throw new FormatException("Invalid label type.");

                if (currentLabelLength > buffer.Length - indexLengthCurrent - 1)
                    throw new FormatException("Truncated label.");
                for (int i = 1; i <= currentLabelLength; i++)
                {
                    nameList.Add((char)buffer[indexLengthCurrent + i]);
                }
                nameList.Add('.');
                indexLengthCurrent += currentLabelLength + 1; // +1 for the label-length byte
            }
            string name = pointerName ?? (
                nameList.Count == 0
                    ? "."
                    : new string(nameList.ToArray(), 0, nameList.Count - 1));
            // string name = nameList.Count == 0 ? "." : new string(nameList.ToArray(), 0, nameList.Count - 1);
            
            // get name length
            int nameLength = indexLengthCurrent - startOffset;
            startOffset = indexLengthCurrent;
            
            record.Name = name;
            record.NameLength = nameLength;
            // resource record type
            record.Type = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(startOffset, 2));
            startOffset += 2;
            // resource record class
            record.RecordClass = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(startOffset, 2));
            startOffset += 2;
            // resource record ttl
            record.Ttl = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(startOffset, 4));
            startOffset += 4;
            // resource record rdlength
            record.RdLen = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(startOffset, 2));
            startOffset += 2;
            // resource record DATA
            record.Data = buffer.AsSpan(startOffset, record.RdLen).ToArray();

            // move to another record
            startOffset += record.RdLen;
            answerRecords.Add(record);
        }
    }

    private static QuestionRecord GetQuestionRecord(byte[] buffer)
    {
        List<char> qnameList = new List<char>();
        int indexLengthCurrent = 0;
        while (true)
        {
            int currentLabelLength = buffer[indexLengthCurrent];
            if (currentLabelLength == 0)
            {
                indexLengthCurrent++;
                break;
            }
            for (int i = 1; i <= currentLabelLength; i++)
            {
                qnameList.Add((char)buffer[indexLengthCurrent + i]);
            }
            qnameList.Add('.');
            indexLengthCurrent += currentLabelLength + 1; // +1 for the label-length byte
        }
        var qtype = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(indexLengthCurrent, 2));
        var qclass = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(indexLengthCurrent + 2, 2));
        var qnameValue = qnameList.Count == 0 ? "." : new string(qnameList.ToArray());
        return new QuestionRecord()
        {
            Qname = qnameValue,
            Qtype = qtype,
            Qclass = qclass,
            QuestionData = buffer[..(indexLengthCurrent + 4)],
        };
    }
    
    private static bool CheckQuestionSection(byte[] buffer, ref string qnameValue, ref int qtype, ref int qclass, ref int startOffset)
    {
        List<char> qnameList = new List<char>();
        int indexLengthCurrent = 0;
        while (true)
        {
            if (indexLengthCurrent >= buffer.Length) // out of buffer
                return false;
            int currentLabelLength = buffer[indexLengthCurrent];
            if (currentLabelLength == 0)
            {
                indexLengthCurrent++;
                break;
            }
            if (currentLabelLength >= 64)
            {
                return false;
            }
            
            if (currentLabelLength > buffer.Length - indexLengthCurrent - 1)
                return false;
            for (int i = 1; i <= currentLabelLength; i++)
            {
                qnameList.Add((char)buffer[indexLengthCurrent + i]);
            }
            qnameList.Add('.');
            indexLengthCurrent += currentLabelLength + 1; // +1 for the label-length byte
            if (indexLengthCurrent > 255) // length label for next label
                return false;
        }
        if (buffer.Length - indexLengthCurrent < 4)
            return false;
        qtype = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(indexLengthCurrent, 2));
        qclass = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(indexLengthCurrent + 2, 2));
        startOffset = indexLengthCurrent + 4; // +4 because qtype and qclass must be skipped to get next start record index
        
        qnameValue = qnameList.Count == 0 ? "." : new string(qnameList.ToArray());
        return true;
    }
    
    // position can be 0..7
    private static int ReadBite(byte value, int position)
    {
        return (value >> position) & 0b1;
    }
    // possition can be 0..6
    private static int ReadTwoBites(byte value, int position)
    {
        return (value >> position) & 0b11;
    }
    // position can be 0..4
    private static int ReadFourBites(byte value, int position)
    {
        return (value >> position) & 0b1111;
    }
}