using System.Net;
using System.Text.RegularExpressions;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Tools.Zone;



public static class ZoneValidator
{
    private static string? _fileUrl;
    public static string[] LoadZoneFile(string fileUrl)
    {
        
        ArgumentNullException.ThrowIfNull(fileUrl);
        
        _fileUrl = fileUrl;
        var fullPath = Path.GetFullPath(fileUrl);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Soubor nenalezen: {fullPath}", fullPath);
        }

        return File.ReadAllLines(fileUrl);
    }

    public static bool GetOrigin(string[] lines, ref ZoneFileArguments zoneFileArguments)
    {
        foreach (var line in lines)
        {
            if (line.Contains("$ORIGIN"))
            {
                var trim = line.Trim("$ORIGIN").ToString().Trim(" ").ToString();
                zoneFileArguments.Origin = trim;
                return true;
            }
        }
        return false;
    }

    public static void GetTtl(string[] lines, ref ZoneFileArguments zoneFileArguments)
    {
        foreach (var line in lines)
        {
            if (line.Contains("$TTL"))
            {
                var trim = line.Trim("$TTL").ToString().Trim(" ").ToString();
                zoneFileArguments.OriginTtl = Convert.ToUInt32(trim);
            }
        }
    }

    public static void GetFirstSoaRecord(string[] lines, ref ZoneFileArguments zoneFileArguments)
    {
        foreach (var line in lines)
        {
            if (line.Contains("SOA"))
            {
                var label = Regex.Replace(line.Split()[0], "[^0-9a-zA-Z .]+", "");
                Console.WriteLine(label);
                if (label == "@")
                {
                    throw new ArgumentException("Origin not found");
                }
                zoneFileArguments.Origin = label;
            }
        }
    }

    public static string ContainsComment(string line)
    {
        if (line.Contains(";"))
        {
            int index = line.IndexOf(";", StringComparison.Ordinal);
            int stringLength = line.Length;
            line =  line.Remove(index, stringLength - index);
        }

        return line;
    }

    private static Dictionary<string, int> dnsUnsupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Reserved"] = 0,
        ["MD"] = 3, ["MF"] = 4, ["MB"] = 7,
        ["MG"] = 8, ["MR"] = 9, ["NULL"] = 10, ["WKS"] = 11,
        ["PTR"] = 12, ["HINFO"] = 13, ["MINFO"] = 14,
        ["TXT"] = 16, ["RP"] = 17, ["AFSDB"] = 18, ["X25"] = 19,
        ["ISDN"] = 20, ["RT"] = 21, ["NSAP"] = 22, ["NSAP-PTR"] = 23,
        ["SIG"] = 24, ["KEY"] = 25, ["PX"] = 26, ["GPOS"] = 27,
        ["LOC"] = 29, ["NXT"] = 30, ["EID"] = 31, ["NIMLOC"] = 32,
        ["SRV"] = 33, ["ATMA"] = 34, ["NAPTR"] = 35, ["KX"] = 36,
        ["CERT"] = 37, ["A6"] = 38, ["DNAME"] = 39,
        ["SINK"] = 40, ["OPT"] = 41, ["APL"] = 42, ["DS"] = 43,
        ["SSHFP"] = 44, ["IPSECKEY"] = 45, ["RRSIG"] = 46, ["NSEC"] = 47,
        ["DNSKEY"] = 48, ["DHCID"] = 49, ["NSEC3"] = 50, ["NSEC3PARAM"] = 51,
        ["TLSA"] = 52, ["SMIMEA"] = 53, ["DELEGPARAM"] = 54, ["HIP"] = 55,
        ["NINFO"] = 56, ["RKEY"] = 57, ["TALINK"] = 58, ["CDS"] = 59,
        ["CDNSKEY"] = 60, ["OPENPGPKEY"] = 61, ["CSYNC"] = 62, ["ZONEMD"] = 63,
        ["SVCB"] = 64, ["HTTPS"] = 65, ["DSYNC"] = 66, ["HHIT"] = 67,
        ["BRID"] = 68, ["UNECE"] = 69, ["ISO"] = 70, ["SPF"] = 99,
        ["UINFO"] = 100, ["UID"] = 101, ["GID"] = 102, ["UNSPEC"] = 103,
        ["NID"] = 104, ["L32"] = 105, ["L64"] = 106, ["LP"] = 107,
        ["EUI48"] = 108, ["EUI64"] = 109, ["NXNAME"] = 128,
        ["TKEY"] = 249, ["TSIG"] = 250, ["IXFR"] = 251,
        ["AXFR"] = 252, ["MAILB"] = 253, ["MAILA"] = 254, ["*"] = 255,
        ["URI"] = 256, ["CAA"] = 257, ["AVC"] = 258,
        ["DOA"] = 259, ["AMTRELAY"] = 260, ["RESINFO"] = 261,
        ["WALLET"] = 262, ["CLA"] = 263, ["IPN"] = 264,
        ["TA"] = 32768, ["DLV"] = 32769, ["DELEG"] = 61440
    };
    public static void StructureLines(string[] lines, ref ZoneFileArguments zoneFileArguments)
    {
        Dictionary<string, int> dictionary = new()
        { 
            {"A", 1}, {"AAAA", 28}, {"MX", 15}, {"SOA", 6}, {"CNAME", 5}, {"NS", 2}
        };
        List<ZoneFileRowStruct> rows = new List<ZoneFileRowStruct>();
        foreach (var l in lines)
        {
            bool registered = false;
            string line = ContainsComment(l);
            if (string.IsNullOrWhiteSpace(line))
                continue;
            
            ZoneFileRowStruct row = new ZoneFileRowStruct();
            
            if (line.StartsWith("$") || line.StartsWith(zoneFileArguments.Origin!))
            {
                continue;
            }
            
            char[] delimiters = [' ', '\t'];

            if (line.StartsWith(" "))
            {
                row.Owner = rows.Last().Owner;
            }
            
            var items = line.Split(delimiters);
            items = items.Where(x => !string.IsNullOrEmpty(x)).ToArray(); // remove empty strings
            
            if (Regex.IsMatch(items[0], "[a-z 0-9@]"))
            {
                if (items[0] == "@")
                {
                    row.Owner = zoneFileArguments.Origin!;
                }
                else
                {
                    row.Owner = items[0] + "." + zoneFileArguments.Origin;
                }
            }

            if (items.Contains("IN"))
            {
                row.InIncluded = true;
            }

            string unsupported = "";
            if (int.TryParse(items[1], out var ttl))
            {
                row.Ttl = (uint)ttl;
                if (row.InIncluded)
                {
                    unsupported = items[3];
                }
                else
                {
                    unsupported = items[2];
                }
            }
            else
            {
                row.Ttl = zoneFileArguments.OriginTtl;
                if (row.InIncluded)
                {
                    unsupported = items[2];
                }
                else
                {
                    unsupported = items[1];
                }
            }

            
            if (items.Contains("SOA"))
            {
                registered = true;
                row.Type = dictionary["SOA"];
                SoaRecord soaRecord = new SoaRecord
                {
                    MName = items[^7],
                    Rname = items[^6],
                    Serial = Convert.ToUInt32(items[^5]),
                    Refresh = Convert.ToUInt32(items[^4]),
                    Retry = Convert.ToUInt32(items[^3]),
                    Expire = Convert.ToUInt32(items[^2]),
                    Minimum = Convert.ToUInt32(items[^1])
                };
                row.RData = soaRecord;
            }

            if (items.Contains("NS"))
            {
                registered = true;
                row.Type = dictionary["NS"];
                DnsRecord dnsRecord = new DnsRecord
                {
                    DnsName = items[^1]
                };
                row.RData = dnsRecord;
            }

            if (items.Contains("A") || items.Contains("AAAA"))
            {
                registered = true;
                row.Type = dictionary["A"];
                if (items.Contains("AAAA"))
                {
                    row.Type = dictionary["AAAA"];
                }

                if (IPAddress.TryParse(items[^1], out IPAddress? address))
                {
                    ARecord aRecord = new ARecord
                    {
                        Address = address
                    };
                    row.RData = aRecord;
                }
            }

            if (items.Contains("CNAME"))
            {
                registered = true;
                row.Type = dictionary["CNAME"];
                string[] split = items[^1].Split('.');
                CNameRecord cNameRecord = new CNameRecord
                {
                    CName = null!
                };
                if (split.Length > 1)
                {
                    cNameRecord.CName = items[^1];
                }
                else
                {
                    cNameRecord.CName = items[^1] + "." + zoneFileArguments.Origin;
                }
                row.RData = cNameRecord;
            }

            if (items.Contains("MX"))
            {
                registered = true;
                row.Type = dictionary["MX"];
                int.TryParse(items[^2], out var preference);
                
                string[] split = items[^1].Split('.');
                MxRecord record = new MxRecord
                {
                    Preference = (ushort)preference,
                    Exchange = null!
                };
                if (split.Length > 1)
                {
                    record.Exchange = items[^1];
                }
                else
                {
                    record.Exchange = items[^1] + "." + zoneFileArguments.Origin;
                }
                row.RData = record;
            }

            if (!registered)
            {
                row.Type = dnsUnsupportedTypes[unsupported];
                Console.Error.WriteLine($"Warning: {_fileUrl}:{lines.IndexOf(line)} contains unsupported types {row.Owner} > {unsupported}");
            }
            // Console.WriteLine(row);
            rows.Add(row);
        }
        
        zoneFileArguments.Load(rows);
    }
}