using System.Text.RegularExpressions;

namespace proxyProject.Tests;

// This test helper was generated with the help of an AI tool (Codex)
// and subsequently adapted by the author.


// Reusable dig setup and helpers. This class contains no test cases.
// xUnit creates one DigProxyFixture per concrete test class and disposes it afterwards.
public abstract class DigTestSetup : IClassFixture<DigProxyFixture>
{
    private readonly DigProxyFixture _proxy;
    protected bool IsTcp { get; }

    protected DigTestSetup(DigProxyFixture proxy, bool tcp = false)
    {
        _proxy = proxy;
        IsTcp = tcp;
    }

    protected Task<string> Query(string name, string type, params string[] options) =>
        _proxy.Dig(name, type, [.. options, IsTcp ? "+tcp" : "+notcp"]);

    protected static void AssertQueryResponse(string reply, string status = "NOERROR", bool authoritative = true)
    {
        Assert.Contains($"status: {status},", reply);
        Assert.Contains("qr", Flags(reply));
        if (authoritative)
            Assert.Contains("aa", Flags(reply));
        Assert.DoesNotContain("WARNING:", reply);
    }

    protected static void AssertBlockedResponse(string reply)
    {
        AssertQueryResponse(reply, status: "NXDOMAIN", authoritative: false);
        Assert.Contains("ANSWER: 0", reply);
    }

    protected Task<string> SizeQuery(string name, int advertisedSize) =>
        Query(name, "AAAA", options:
        [
            advertisedSize == 0 ? "+noedns" : $"+bufsize={advertisedSize}",
            "+question", "+additional", "+stats", "+qid=4242", "+cdflag"
        ]);

    protected static void AssertSizeQueryResponse(string reply, string name, int advertisedSize)
    {
        AssertQueryResponse(reply);
        Assert.Contains("opcode: QUERY, status: NOERROR, id: 4242", reply);
        Assert.Contains("cd", Flags(reply));
        Assert.Contains($"ADDITIONAL: {(advertisedSize == 0 ? 0 : 1)}", reply);
        if (advertisedSize == 0)
            Assert.DoesNotContain("OPT PSEUDOSECTION", reply);
        else
            Assert.Contains("OPT PSEUDOSECTION", reply);
    }

    protected static void AssertFullSizeAnswer(string reply, string name, int count)
    {
        Assert.DoesNotContain("tc", Flags(reply));
        Assert.Contains($"QUERY: 1, ANSWER: {count}, AUTHORITY: 0,", reply);
        for (var i = 1; i <= count; i++)
            AssertRecord(reply, name + ".", "AAAA", $"2001:db8::{i:x}");
    }

    protected static void AssertTruncatedAnswer(string reply, string name, int advertisedSize)
    {
        Assert.Contains("tc", Flags(reply));
        Assert.Contains("QUERY: 1, ANSWER: 0, AUTHORITY: 0,", reply);
        Assert.DoesNotContain("ANSWER SECTION:", reply);
        Assert.DoesNotContain("AUTHORITY SECTION:", reply);
    }

    protected static int MessageSize(string reply)
    {
        var match = Regex.Match(reply, @";; MSG SIZE\s+rcvd: (\d+)");
        Assert.True(match.Success, reply);
        return int.Parse(match.Groups[1].Value);
    }

    protected static string[] Flags(string reply) =>
        Regex.Match(reply, @";; flags: ([^;]+);").Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    protected static void AssertRecord(string reply, string owner, string type, string data, int? ttl = null)
    {
        var ttlPattern = ttl?.ToString() ?? @"\d+";
        var dataPattern = string.Join(@"\s+", data.Split(' ').Select(Regex.Escape));
        Assert.Matches($@"(?im)^{Regex.Escape(owner)}\s+{ttlPattern}\s+IN\s+{type}\s+{dataPattern}\s*$", reply);
    }
}
