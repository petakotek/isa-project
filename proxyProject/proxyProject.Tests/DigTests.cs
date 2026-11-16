namespace proxyProject.Tests;


// Created with AI assistance - Codex
// and subsequently adapted by the author.
[Trait("Category", "DigTests")]
public abstract class DigTransportTests : DigTestSetup
{
    protected DigTransportTests(DigProxyFixture proxy, bool tcp) : base(proxy, tcp) { }

    [Fact]
    public async Task LocalAnyQuery_ReturnsEveryRecordSetAtTheName()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        string reply = await Query(name, "ANY");

        // Assert
        AssertQueryResponse(reply);
        Assert.Contains("ANSWER: 3", reply);
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.11");
        AssertRecord(reply, "www.proxy.test.", "AAAA", "2001:db8::10");
    }

    [Fact]
    public async Task ApexAnyQuery_ReturnsSoaNsAndMxRecords()
    {
        // Arrange
        const string name = "proxy.test";

        // Act
        string reply = await Query(name, "ANY");

        // Assert
        AssertQueryResponse(reply);
        Assert.Contains("ANSWER: 3", reply);
        AssertRecord(reply, "proxy.test.", "NS", "ns.proxy.test.");
        AssertRecord(reply, "proxy.test.", "MX", "10 mail.proxy.test.");
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300");
    }

    [Fact]
    public async Task LocalHttpsQuery_WithoutHttpsRecords_ReturnsNoerrorAndSoa()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        string reply = await Query(name, "HTTPS");

        // Assert
        AssertQueryResponse(reply);
        Assert.Contains("ANSWER: 0", reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300", ttl: 300);
    }

    [Fact]
    public async Task LocalARecord_ValidInput_ShouldReturnTwoAddresses()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.11");
        Assert.Contains("ANSWER: 2", reply);
    }

    [Fact]
    public async Task LocalAAAARecord_ValidInput_ReturnsIpv6Address()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        var reply = await Query(name, "AAAA");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "www.proxy.test.", "AAAA", "2001:db8::10");
    }

    [Fact]
    public async Task LocalNSRecord_ValidInput_ReturnsNameserverNSRecord()
    {
        // Arrange
        const string name = "proxy.test";

        // Act
        var reply = await Query(name, "NS");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "proxy.test.", "NS", "ns.proxy.test.");
    }

    [Fact]
    public async Task LocalMXRecord_ValidInput_ReturnsPreferenceAndMailServer()
    {
        // Arrange
        const string name = "proxy.test";

        // Act
        var reply = await Query(name, "MX");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "proxy.test.", "MX", "10 mail.proxy.test.");
    }

    [Fact]
    public async Task LocalSOA_ValidInput_ReturnsSOARecord()
    {
        // Arrange
        const string name = "proxy.test";

        // Act
        var reply = await Query(name, "SOA");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300");
    }

    [Fact]
    public async Task AliasCNAME_ReturnsTargetName()
    {
        // Arrange
        const string name = "alias.proxy.test";

        // Act
        var reply = await Query(name, "CNAME");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "alias.proxy.test.", "CNAME", "www.proxy.test.");
    }

    [Fact]
    public async Task CheckForLocalARecordIsUnderCnameRecord_ValidInput_ReturnsCnameAndTargetAddresses()
    {
        // Arrange
        const string name = "alias.proxy.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "alias.proxy.test.", "CNAME", "www.proxy.test.");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.11");
    }

    [Fact]
    public async Task LocalName_ValidInput_IsCaseInsensitive()
    {
        // Arrange
        const string name = "WWW.PrOxY.TeSt.";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "www.proxy.test.", "A", "192.0.2.10");
    }

    [Fact]
    public async Task ExplicitTTL_ValidInput_IsPreserved()
    {
        // Arrange
        const string name = "short.proxy.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "short.proxy.test.", "A", "192.0.2.30", ttl: 60);
    }

    [Fact]
    public async Task ChildRecord_ValidInput_ResponseIsChildRecordInsteadOfParent()
    {
        // Arrange
        const string name = "www.sub.proxy.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply);
        AssertRecord(reply, "www.sub.proxy.test.", "A", "192.0.2.99");
        Assert.DoesNotContain("192.0.2.40", reply);
    }

    [Fact]
    public async Task MissingLocalName_ValidInput_ReturnsAuthoritativeNXDomainWithSOA()
    {
        // Arrange
        const string name = "missing.proxy.test";

        // Act
        var reply = await Query(name, "A");

        // Assert
        AssertQueryResponse(reply, status: "NXDOMAIN");
        Assert.Contains("ANSWER: 0", reply);
        Assert.Contains("AUTHORITY SECTION:", reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300", ttl: 300);
    }

    [Fact]
    public async Task MissingRecordType_ValidInput_ReturnsNoErrorWithEmptyAnswerAndSOA()
    {
        // Arrange
        const string name = "mail.proxy.test";

        // Act
        var reply = await Query(name, "AAAA");

        // Assert
        AssertQueryResponse(reply);
        Assert.Contains("ANSWER: 0", reply);
        Assert.Contains("AUTHORITY SECTION:", reply);
        AssertRecord(reply, "proxy.test.", "SOA",
            "ns.proxy.test. hostmaster.proxy.test. 1 3600 600 86400 300", ttl: 300);
    }

    [Fact]
    public async Task QueryWithoutEDNS_ValidInput_ReturnsLocalAnswerWithoutOPT()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        var reply = await Query(name, "A", options: ["+noedns"]);

        // Assert
        AssertQueryResponse(reply);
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
        // Arrange
        const string name = "large.proxy.test";

        // Act
        var reply = await SizeQuery(name, advertisedSize);

        // Assert
        AssertSizeQueryResponse(reply, name, advertisedSize);
        if (IsTcp)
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
        // Arrange
        const string name = "small.proxy.test";
        const int advertisedSize = 128;

        // Act
        var reply = await SizeQuery(name, advertisedSize);

        // Assert
        AssertSizeQueryResponse(reply, name, advertisedSize);
        AssertFullSizeAnswer(reply, name, 9);
        Assert.InRange(MessageSize(reply), 129, 512);
    }

    [Fact]
    public async Task MediumResponse_Uses512WithoutOptAnd1232WithOpt()
    {
        // Arrange
        const string name = "medium.proxy.test";

        // Act
        var withOpt = await SizeQuery(name, 1232);
        var withoutOpt = await SizeQuery(name, 0);

        // Assert
        AssertSizeQueryResponse(withOpt, name, 1232);
        AssertFullSizeAnswer(withOpt, name, 24);
        Assert.InRange(MessageSize(withOpt), 513, 1232);
        AssertSizeQueryResponse(withoutOpt, name, 0);
        if (IsTcp)
            AssertFullSizeAnswer(withoutOpt, name, 24);
        else
            AssertTruncatedAnswer(withoutOpt, name, 0);
    }

    [Fact]
    public async Task EdnsAdvertisedSize_TruncatesOnlyWhenResponseExceedsLimit()
    {
        // Arrange
        const string name = "medium.proxy.test";

        // Act:
        var full = await SizeQuery(name, 1232);
        var size = MessageSize(full);
        var atLimit = await SizeQuery(name, size);
        var overLimit = await SizeQuery(name, size - 1);

        // Assert
        AssertSizeQueryResponse(full, name, 1232);
        AssertFullSizeAnswer(full, name, 24);
        Assert.InRange(size, 513, 1232);
        AssertSizeQueryResponse(atLimit, name, size);
        AssertFullSizeAnswer(atLimit, name, 24);
        Assert.Equal(size, MessageSize(atLimit));
        AssertSizeQueryResponse(overLimit, name, size - 1);
        if (IsTcp)
            AssertFullSizeAnswer(overLimit, name, 24);
        else
            AssertTruncatedAnswer(overLimit, name, size - 1);
    }

    [Fact]
    public async Task UnsupportedClass_ReturnsNotimp()
    {
        // Arrange
        const string name = "www.proxy.test";

        // Act
        var reply = await Query(name, "A", options: ["-c", "CH"]);

        // Assert
        AssertQueryResponse(reply, status: "NOTIMP", authoritative: false);
        Assert.Contains("ANSWER: 0", reply);
    }

}


public class DigTCPTests : DigTransportTests
{
    // Runs the local-zone and DNS response scenarios over TCP.
    public DigTCPTests(DigProxyFixture proxy) : base(proxy, tcp: true) { }
}

public class DigUDPTests : DigTransportTests
{
    // Runs the local-zone and DNS response scenarios over UDP.
    public DigUDPTests(DigProxyFixture proxy) : base(proxy, tcp: false) { }
}
