using proxyProject.Tools.Zone.Records;

namespace proxyProject.Tools.Zone;

public class ZoneRepository
{
    private string[] _zoneFileLines = [];
    public ZoneFileArguments SaveFile(string filename)
    {
         _zoneFileLines = ZoneValidator.LoadZoneFile(filename);
         ZoneFileArguments zoneFileStruct = new ZoneFileArguments();
         if (!ZoneValidator.GetOrigin(_zoneFileLines, ref zoneFileStruct))
         {
             // $ORIGIN is not specified
             ZoneValidator.GetFirstSoaRecord(_zoneFileLines, ref zoneFileStruct);
         }
         
         ZoneValidator.GetTtl(_zoneFileLines, ref zoneFileStruct);
         ZoneValidator.StructureLines(_zoneFileLines, ref zoneFileStruct);
         
         // Console.WriteLine($"ORIGIN: {zoneFileStruct.Origin}");
         // Console.WriteLine($"ORIGIN TTL: {zoneFileStruct.OriginTtl}");
         // Console.WriteLine(zoneFileStruct.Rows.Count);

         return zoneFileStruct;
    }
}