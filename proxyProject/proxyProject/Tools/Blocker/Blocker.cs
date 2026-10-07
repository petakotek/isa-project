using System.Text.RegularExpressions;

namespace proxyProject.Tools.Blocker;

public class Blocker : IBlocker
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
            if (String.CompareOrdinal(tokens[i], "#") == 0)
            {
                return returnList;
            }
            returnList.AddLast(tokens[i]);
        }

        return returnList;
    }
    private LinkedList<string> VerifyDomainName(LinkedList<string> validTokens)
    {
        LinkedList<string> validTokensList = new LinkedList<string>();
        int tokenMaxLength = 253;
        
        foreach (string token in validTokens)
        {
            int tokenLength = token.Length;
            // max length of entire token is less than 253 characters
            // optional dot at the end is OK
            if (String.CompareOrdinal(token[tokenLength - 1].ToString(), ".") == 0)
            {
                if (tokenLength + 1 > tokenMaxLength)
                {
                    continue;
                }

                ProcessVerify(token.Remove(token.Length - 1), tokenMaxLength - 1, ref validTokensList);
            }
            else
            {
                ProcessVerify(token, tokenMaxLength, ref validTokensList);
            }
            // check for ipv6 address and max token length
        }
        return validTokensList;
    }

    private void ProcessVerify(string token, int tokenMaxLength, ref LinkedList<string> validTokensList)
    {
        if (token.Contains(":") || token.Length > tokenMaxLength || CheckForBlockedDomain(token) || IsIpAdress(token))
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
        Regex regex = new Regex("[A-Za-z0-9]+-_", RegexOptions.IgnoreCase);
        return regex.IsMatch(label);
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
        return restrictedDomains.Any(token.Contains);
    }
    
    private bool IsIpAdress(string token)
    {
        Regex regex = new Regex("[0-9]", RegexOptions.IgnoreCase);
        string[] labels = token.Split(".");
        bool invalid = true;

        foreach (var label in labels)
        {
            if (!regex.IsMatch(label))
            {
                invalid = false;
            }
        }
        
        return invalid;
    }
}