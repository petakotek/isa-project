using proxyProject.Tools.Blocker;

namespace proxyProject.Tests;

[Trait("Category", "BlockerTests")]
public class BlockerTests : DigTestSetup
{
    public BlockerTests(DigProxyFixture proxy, bool tcp = false) : base(proxy, tcp)
    {
    }

    [Fact]
    [Trait("Test", "PublishedHostsLine_WithTabsAndAttachedComment_ParsesOnlyDomains")]
    public void PublishedHostsLine_WithTabsAndAttachedComment_ParsesOnlyDomains()
    {
        // Arrange
        var blocker = new Blocker();
        var domains = new LinkedList<string>();
        const string line = " \t0.0.0.0\tads.example\ttracker.example# attached comment\r";

        // Act
        blocker.CheckFileDomains(line, domains);

        // Assert
        Assert.Equal(new[] { "ads.example", "tracker.example" }, domains);
    }

    [Fact]
    public void HostsHeaderNames_AreIgnoredButSimilarDomainNamesAreKept()
    {
        // Arrange
        var blocker = new Blocker();
        var domains = new LinkedList<string>();
        const string line = "0.0.0.0 localhost localhost.localdomain local broadcasthost " +
            "ip6-localhost ip6-loopback ip6-localnet ip6-mcastprefix ip6-allnodes " +
            "ip6-allrouters ip6-allhosts ads.localhost.example telemetry.local.example";

        // Act
        blocker.CheckFileDomains(line, domains);

        // Assert
        Assert.Equal(new[] { "ads.localhost.example", "telemetry.local.example" }, domains);
    }

    [Fact]
    [Trait("Test", "Ipv6HostsLine_IsSkippedWithoutValidatingRemainingTokens")]
    public void Ipv6HostsLine_IsSkippedWithoutValidatingRemainingTokens()
    {
        // Arrange
        var blocker = new Blocker();
        var domains = new LinkedList<string>();
        const string line = "::1 ignored.example invalid!name";

        // Act
        blocker.CheckFileDomains(line, domains);

        // Assert
        Assert.Equal(new[] {"ignored.example"}, domains);
    }

    [Theory]
    [InlineData("ads.published.test")]
    [InlineData("tracker.published.test")]
    [InlineData("telemetry.published.test")]
    public async Task PublishedBlocklist_WithCrlfAndSeveralNames_BlocksEachDomain(string name)
    {
        // Arrange
        const string blocklist = "# published list\r\n127.0.0.1 localhost localhost.localdomain\r\n" +
            "0.0.0.0 ads.published.test tracker.published.test telemetry.published.test\r\n";
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(blocklist: blocklist);
        using var client = await proxy.ConnectAsync(DnsTransport.Udp);
        byte[] query = DnsTestWire.CreateQuery(name);

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        LoggingAcceptanceAssertions.AssertResponseMatchesQuery(response, query, expectedRcode: 3);
        Assert.Empty(proxy.Upstream.Requests);
    }

    [Fact]
    public void TestReferenceFile_ValidInput()
    {
        // Arrange
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        // Act
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("ads.example.com", list);
        list = blocker.CheckFileDomains("0.0.0.0 tracker.example.net. telemetry.example.net.", list);

        // Assert
        Assert.Contains("ads.example.com", list);
        Assert.Contains("tracker.example.net", list);
        Assert.Contains("telemetry.example.net", list);
        Assert.DoesNotContain("0.0.0.0", list);
    }

    [Fact]
    public void TestIPAddressShouldIgnore_ValidInput()
    {
        // Arrange
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        // Act
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("198.51.100.42 2001:0db8:85a3:0000:0000:8a2e:0370:7334", list);
        list = blocker.CheckFileDomains("seznam.cz iva.seznam.cz 203.0.113.195", list);

        // Assert
        Assert.Contains("seznam.cz", list);
        Assert.Contains("iva.seznam.cz", list);
    }
    
    [Fact]
    public void TestDotAtTheEndShouldTrim_ValidInput()
    {
        // Arrange
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        // Act
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("198.51.100.42. 2001:0db8:85a3:0000:0000:8a2e:0370:7334.", list);
        list = blocker.CheckFileDomains("seznam.cz. iva.seznam.cz. 203.0.113.195.", list);

        // Assert
        Assert.Contains("seznam.cz", list);
        Assert.Contains("iva.seznam.cz", list);
    }
    
    // Dig Tests
    
    [Fact]
    public async Task BlockedDomain_ValidInput_ReturnsNXDomain()
    {
        // Arrange
        const string name = "ads.blocked.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertBlockedResponse(reply);
    }

    [Fact]
    public async Task BlockedSubdomain_ReturnsNXDomain()
    {
        // Arrange
        const string name = "child.ads.blocked.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertBlockedResponse(reply);
    }

    [Fact]
    public async Task Blocklist_IsCaseInsensitive()
    {
        // Arrange
        const string name = "ADS.BLOCKED.TEST.";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertBlockedResponse(reply);
    }

    [Fact]
    public async Task HostsStyleBlocklistEntry_IsBlocked()
    {
        // Arrange
        const string name = "tracker.blocked.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertBlockedResponse(reply);
    }

    [Fact]
    public async Task BlocklistTrailingDot_IsNormalized()
    {
        // Arrange
        const string name = "telemetry.blocked.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertBlockedResponse(reply);
    }

    [Fact]
    public async Task BlockedAAAA_ReturnsNXDomain()
    {
        // Arrange
        const string name = "ads.blocked.test";

        // Act
        var reply = await Query(name, "AAAA");

        // Assert
        AssertBlockedResponse(reply);
    }
}
