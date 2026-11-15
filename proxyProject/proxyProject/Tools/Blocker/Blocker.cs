using System.Net;
using System.Text.RegularExpressions;

namespace proxyProject.Tools.Blocker;

public class Blocker
{
    public LinkedList<string> LoadBlockerDomain(string fileUrl)
    {
        var fullPath = Path.GetFullPath(fileUrl);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Soubor nenalezen: {fullPath}", fullPath);
        }
        
        LinkedList<string> domains = new LinkedList<string>();
        using (StreamReader reader = new StreamReader(fileUrl))
        {
            while (!reader.EndOfStream)
            {
               string? currentLine = reader.ReadLine(); // current line is loaded
               if (currentLine is null)
               {
                   continue;
               }
               domains = CheckFileDomains(currentLine, domains);
            }
        }

        return domains;
    }

    public LinkedList<string> CheckFileDomains(string currentLine, LinkedList<string> domains)
    {
        currentLine = currentLine.Replace("\t", " ");
        string[] tokens = currentLine.Split(" ");
        LinkedList<string> validTokens = FindHashTag(tokens);
        var verifiedTokens = VerifyDomainName(validTokens);
        return ConcatList(domains, verifiedTokens);
    }
    
    /// <summary>
    /// Finds # in current line, if exists, than returns valid tokens before #
    /// for current line to process check for address
    /// </summary>
    /// <param name="tokens"></param>
    public LinkedList<string> FindHashTag(string[] tokens)
    {
        LinkedList<string> returnList = new LinkedList<string>();
        int lenght = tokens.Length;
        for (int i = 0; i < lenght; i++)
        {
            if (tokens[i].Contains("#"))
            {
                int idx = tokens[i].LastIndexOf('#');
                if (idx >= 0)
                {
                    tokens[i] = tokens[i][..idx];
                }
            }
            returnList.AddLast(tokens[i]);
        }

        return returnList;
    }
    private LinkedList<string> VerifyDomainName(LinkedList<string> validTokens)
    {
        var validTokensList = new LinkedList<string>();
        const int tokenMaxLength = 253;

        foreach (string token in validTokens)
        {
            if (string.IsNullOrWhiteSpace(token))
                continue;

            string domain = token.EndsWith(".") ? token[..^1] : token;

            if (domain.Length == 0 || domain.Length > tokenMaxLength)
                continue;

            ProcessVerify(domain, tokenMaxLength, ref validTokensList);
        }

        return validTokensList;
    }

    private void ProcessVerify(string token, int tokenMaxLength, ref LinkedList<string> validTokensList)
    {
        if (token.Contains(":") || token.Length > tokenMaxLength || CheckForBlockedDomain(token) || IsIpAdress(token) || !token.Contains("."))
        {
            return;
        }
        string[] labels = token.Split(".");
            
        if (labels.Length < 1 && labels.Length > 127)
        {
            return;
        }
            
        foreach (var label in labels)
        {
            if (label.Length < 1 && label.Length > 63)
            {
                break;
            }
            if (!CheckRegex(label))
            {
                break; // current label is invalid, skip domain name
            }
        }
        validTokensList.AddLast(token);
    }

    private LinkedList<string> ConcatList(LinkedList<string> original, LinkedList<string> newList)
    {
        foreach (var item in newList)
        {
            original.AddLast(item);
        }
        return original;
    }
    private bool CheckRegex(string label)
    {
        foreach (char c in label)
        {
            if (!(c >= 'a' && c <= 'z') || !(c >= 'A' && c <= 'Z') || !(c >= '0' && c <= '9') || c != '-' || c != '_')
            {
                return false;
            }
        }

        return true;
    }

    private bool CheckForBlockedDomain(string token)
    {
        string[] restrictedDomains =
        {
            "localhost",
            "localhost.localdomain",
            "local",
            "broadcasthost",
            "ip6-localhost",
            "ip6-loopback",
            "ip6-localnet",
            "ip6-mcastprefix",
            "ip6-allnodes",
            "ip6-allrouters",
            "ip6-allhosts"
        };
        return restrictedDomains.Any(token.Equals);
    }
    
    private bool IsIpAdress(string token)
    {
        return IPAddress.TryParse(token, out _);
    }
}