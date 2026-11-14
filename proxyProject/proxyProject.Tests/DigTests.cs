using System.Text.RegularExpressions;

namespace proxyProject.Tests;

// Inherited tests run against both UDP and TCP.
public abstract class DigTransportTests
{
    private readonly DigProxyFixture _proxy;

    private readonly bool _tcp;

    protected DigTransportTests(DigProxyFixture proxy, bool tcp)
    {
        _proxy = proxy;
        _tcp = tcp;
    }

    [Fact]
    public async Task LocalA_ReturnsAllAddresses()
    {
        var reply = await Query("www.proxy.test", "A");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.11");
        Assert.Contains("ANSWER: 2", reply);
    }

    [Fact]
    public async Task LocalAAAA_ReturnsIpv6Address()
    {
        var reply = await Query("www.proxy.test", "AAAA");
        AssertRecord(reply, "www.proxy.test.", "AAAA", "2001:db8::10");
    }

    [Fact]
    public async Task ApexNS_ReturnsNameserver()
    {
        var reply = await Query("proxy.test", "NS");
        AssertRecord(reply, "proxy.test.", "NS", "ns.proxy.test.");
    }

    [Fact]
    public async Task ApexMX_ReturnsPreferenceAndMailServer()
    {
        var reply = await Query("proxy.test", "MX");
        AssertRecord(reply, "proxy.test.", "MX", "10 mail.proxy.test.");
    }

    [Fact]
    public async Task ApexSOA_ReturnsZoneMetadata()
    {
        var reply = await Query("proxy.test", "SOA");
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300");
    }

    [Fact]
    public async Task AliasCNAME_ReturnsTargetName()
    {
        var reply = await Query("alias.proxy.test", "CNAME");
        AssertRecord(reply, "alias.proxy.test.", "CNAME", "www.proxy.test.");
    }

    [Fact]
    public async Task AliasA_ReturnsCnameAndTargetAddresses()
    {
        var reply = await Query("alias.proxy.test", "A");
        AssertRecord(reply, "alias.proxy.test.", "CNAME", "www.proxy.test.");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.11");
    }

    [Fact]
    public async Task LocalName_IsCaseInsensitive()
    {
        var reply = await Query("WWW.PrOxY.TeSt.", "A");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
    }

    [Fact]
    public async Task ExplicitTTL_IsPreserved()
    {
        var reply = await Query("short.proxy.test", "A");
        AssertRecord(reply, "short.proxy.test.", "A", "192.0.2.30", ttl: 60);
    }

    [Fact]
    public async Task ChildZone_TakesPrecedenceOverParent()
    {
        var reply = await Query("www.sub.proxy.test", "A");
        AssertRecord(reply, "www.sub.proxy.test.", "A", "192.0.2.99");
        Assert.DoesNotContain("192.0.2.40", reply);
    }

    [Fact]
    public async Task MissingLocalName_ReturnsAuthoritativeNxdomainWithSOA()
    {
        var reply = await Query("missing.proxy.test", "A", status: "NXDOMAIN");
        Assert.Contains("ANSWER: 0", reply);
        Assert.Contains("AUTHORITY SECTION:", reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300", ttl: 300);
    }

    [Fact]
    public async Task MissingRecordType_ReturnsNoerrorWithEmptyAnswerAndSOA()
    {
        var reply = await Query("mail.proxy.test", "AAAA");
        Assert.Contains("ANSWER: 0", reply);
        Assert.Contains("AUTHORITY SECTION:", reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300", ttl: 300);
    }

    [Fact]
    public Task BlockedDomain_ReturnsNxdomain() => AssertBlocked("ads.blocked.test", "A");

    [Fact]
    public Task BlockedSubdomain_ReturnsNxdomain() => AssertBlocked("child.ads.blocked.test", "A");

    [Fact]
    public Task Blocklist_IsCaseInsensitive() => AssertBlocked("ADS.BLOCKED.TEST.", "A");

    [Fact]
    public Task HostsStyleBlocklistEntry_IsBlocked() => AssertBlocked("tracker.blocked.test", "A");

    [Fact]
    public Task BlocklistTrailingDot_IsNormalized() => AssertBlocked("telemetry.blocked.test", "A");

    [Fact]
    public Task BlockedAAAA_ReturnsNxdomain() => AssertBlocked("ads.blocked.test", "AAAA");

    [Fact]
    public async Task QueryWithoutEDNS_ReturnsLocalAnswerWithoutOPT()
    {
        var reply = await Query("www.proxy.test", "A", options: ["+noedns"]);
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        Assert.DoesNotContain("OPT PSEUDOSECTION", reply);
    }

    [Theory]
    [InlineData(0)] // No OPT: 512 octets.
    [InlineData(128)] // OPT sizes below 512 are treated as 512.
    [InlineData(512)]
    [InlineData(768)]
    [InlineData(1232)]
    [InlineData(4096)] // OPT sizes above 1232 are capped at 1232.
    public async Task LargeResponse_RespectsUdpLimitWithoutTruncatingTcp(int advertisedSize)
    {
        const string name = "large.proxy.test";
        var reply = await SizeQuery(name, advertisedSize);

        if (_tcp)
        {
            AssertFullSizeAnswer(reply, name, 80);
            Assert.True(MessageSize(reply) > 1232, reply);
        }
        else
        {
            AssertTruncatedAnswer(reply, name, advertisedSize);
        }
    }

    [Fact]
    public async Task EdnsSizeBelow512_StillAllowsResponseUpTo512Octets()
    {
        var reply = await SizeQuery("small.proxy.test", 128);

        AssertFullSizeAnswer(reply, "small.proxy.test", 9);
        Assert.InRange(MessageSize(reply), 129, 512);
    }

    [Fact]
    public async Task MediumResponse_Uses512WithoutOptAnd1232WithOpt()
    {
        const string name = "medium.proxy.test";
        var withOpt = await SizeQuery(name, 1232);
        AssertFullSizeAnswer(withOpt, name, 24);
        Assert.InRange(MessageSize(withOpt), 513, 1232);

        var withoutOpt = await SizeQuery(name, 0);
        if (_tcp)
            AssertFullSizeAnswer(withoutOpt, name, 24);
        else
            AssertTruncatedAnswer(withoutOpt, name, 0);
    }

    [Fact]
    public async Task EdnsAdvertisedSize_TruncatesOnlyWhenResponseExceedsLimit()
    {
        const string name = "medium.proxy.test";
        var full = await SizeQuery(name, 1232);
        AssertFullSizeAnswer(full, name, 24);
        var size = MessageSize(full);
        Assert.InRange(size, 513, 1232);

        // Measure the actual wire size so this boundary test also works with name compression.
        var atLimit = await SizeQuery(name, size);
        AssertFullSizeAnswer(atLimit, name, 24);
        Assert.Equal(size, MessageSize(atLimit));

        var overLimit = await SizeQuery(name, size - 1);
        if (_tcp)
            AssertFullSizeAnswer(overLimit, name, 24);
        else
            AssertTruncatedAnswer(overLimit, name, size - 1);
    }

    [Fact]
    public async Task UnsupportedClass_ReturnsNotimp()
    {
        var reply = await Query("www.proxy.test", "A", status: "NOTIMP",
            authoritative: false, options: ["-c", "CH"]);
        Assert.Contains("ANSWER: 0", reply);
    }

    private async Task<string> Query(string name, string type, string status = "NOERROR",
        bool authoritative = true, params string[] options)
    {
        var reply = await _proxy.Dig(name, type,
            [.. options, _tcp ? "+tcp" : "+notcp"]);
        Assert.Contains($"status: {status},", reply);
        Assert.Contains("qr", Flags(reply));
        if (authoritative)
            Assert.Contains("aa", Flags(reply));
        Assert.DoesNotContain("WARNING:", reply);
        return reply;
    }

    private async Task AssertBlocked(string name, string type)
    {
        var reply = await Query(name, type, status: "NXDOMAIN", authoritative: false);
        Assert.Contains("ANSWER: 0", reply);
    }

    private async Task<string> SizeQuery(string name, int advertisedSize)
    {
        var reply = await Query(name, "AAAA", options:
        [
            advertisedSize == 0 ? "+noedns" : $"+bufsize={advertisedSize}",
            "+question", "+additional", "+stats", "+qid=4242", "+cdflag"
        ]);
        Assert.Contains("opcode: QUERY, status: NOERROR, id: 4242", reply);
        Assert.Contains("cd", Flags(reply));
        Assert.Matches($@"(?m)^;{Regex.Escape(name)}\.\s+IN\s+AAAA\s*$", reply);
        Assert.Contains($"ADDITIONAL: {(advertisedSize == 0 ? 0 : 1)}", reply);
        if (advertisedSize == 0)
            Assert.DoesNotContain("OPT PSEUDOSECTION", reply);
        else
            Assert.Contains("OPT PSEUDOSECTION", reply);
        return reply;
    }

    private static void AssertFullSizeAnswer(string reply, string name, int count)
    {
        Assert.DoesNotContain("tc", Flags(reply));
        Assert.Contains($"QUERY: 1, ANSWER: {count}, AUTHORITY: 0,", reply);
        for (var i = 1; i <= count; i++)
            AssertRecord(reply, name + ".", "AAAA", $"2001:db8::{i:x}");
    }

    private static void AssertTruncatedAnswer(string reply, string name, int advertisedSize)
    {
        Assert.Contains("tc", Flags(reply));
        Assert.Contains("QUERY: 1, ANSWER: 0, AUTHORITY: 0,", reply);
        Assert.DoesNotContain("ANSWER SECTION:", reply);
        Assert.DoesNotContain("AUTHORITY SECTION:", reply);
        // A fresh header, the complete question and (only with EDNS) the proxy's OPT.
        // Exact length also rejects a datagram merely cut off at the client's limit.
        var expectedSize = 12 + name.Length + 2 + 4 + (advertisedSize == 0 ? 0 : 11);
        Assert.Equal(expectedSize, MessageSize(reply));
        if (advertisedSize != 0)
            Assert.Matches(@"; EDNS: version: 0, flags:; udp: 1232\b", reply);
    }

    private static int MessageSize(string reply)
    {
        var match = Regex.Match(reply, @";; MSG SIZE\s+rcvd: (\d+)");
        Assert.True(match.Success, reply);
        return int.Parse(match.Groups[1].Value);
    }

    private static string[] Flags(string reply) =>
        Regex.Match(reply, @";; flags: ([^;]+);").Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static void AssertRecord(string reply, string owner, string type, string data, int? ttl = null)
    {
        var ttlPattern = ttl?.ToString() ?? @"\d+";
        var dataPattern = string.Join(@"\s+", data.Split(' ').Select(Regex.Escape));
        Assert.Matches($@"(?im)^{Regex.Escape(owner)}\s+{ttlPattern}\s+IN\s+{type}\s+{dataPattern}\s*$", reply);
    }
}

public class DigTests : DigTransportTests, IClassFixture<DigProxyFixture>
{
    public DigTests(DigProxyFixture proxy) : base(proxy, tcp: false) { }
}
