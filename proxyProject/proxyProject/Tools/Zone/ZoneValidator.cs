using System.IO.Compression;
using System.Text.RegularExpressions;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Tools.Zone;

public record ZoneFileArguments
{
    public string? Origin { get; set; }
    // if not specified, origin TTL is used for every rdata
    public int OriginTtl { get; set; }
    public ICollection<ZoneFileRowStruct> Rows { get; set; } = new LinkedList<ZoneFileRowStruct>();
}

public static class ZoneValidator
{
    public static string[] LoadZoneFile(string fileUrl)
    {
        ArgumentNullException.ThrowIfNull(fileUrl);
        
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
                zoneFileArguments.OriginTtl = Convert.ToInt32(trim);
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

    public static void StructureLines(string[] lines, ref ZoneFileArguments zoneFileArguments)
    {
        foreach (var line in lines)
        {
            ZoneFileRowStruct row = new ZoneFileRowStruct();
            
            if (line.StartsWith("$") || line.StartsWith(zoneFileArguments.Origin!))
            {
                continue;
            }
            
            char[]  delimiters = [' ', '\t'];

            if (line.StartsWith(" "))
            {
                row.Owner = zoneFileArguments.Rows.Last().Owner;
            }
            
            var items = line.Split(delimiters);
            items = items.Where(x => !string.IsNullOrEmpty(x)).ToArray(); // remove empty strings
            
            if (Regex.IsMatch(items[0], "[a-z 0-9@]"))
            {
                row.Owner = items[0];
            }

            if (items.Contains("IN"))
            {
                row.InIncluded = true;
            }

            if (int.TryParse(items[1], out int ttl))
            {
                row.Ttl = ttl;
            }

            if (items.Contains("SOA"))
            {
                row.Type = "SOA";
                SoaRecord soaRecord = new SoaRecord
                {
                    MName = items[^7],
                    Rname = items[^6],
                    Serial = items[^5],
                    Refresh = items[^4],
                    Retry = items[^3],
                    Expire = items[^2],
                    Minimum = items[^1]
                };
                row.RData = soaRecord;
            }

            if (items.Contains("NS"))
            {
                row.Type = "NS";
                DnsRecord dnsRecord = new DnsRecord
                {
                    DnsName = items[^1]
                };
                row.RData = dnsRecord;
            }

            if (items.Contains("A") || items.Contains("AAAA"))
            {
                row.Type = "A";
                if (items.Contains("AAAA"))
                {
                    row.Type = "AAAA";
                }
                
                ARecord aRecord = new ARecord
                {
                    Address = items[^1]
                };
                row.RData = aRecord;
            }

            if (items.Contains("CNAME"))
            {
                row.Type = "CNAME";
                CNameRecord cNameRecord = new CNameRecord
                {
                    CName = items[^1]
                };
                row.RData = cNameRecord;
            }

            if (items.Contains("MX"))
            {
                row.Type = "MX";
                MxRecord record = new MxRecord
                {
                    Preference = items[^2],
                    Exchange = items[^1]
                };
                row.RData = record;
            }
            // Console.WriteLine(row);
            zoneFileArguments.Rows.Add(row);
        }
    }
}