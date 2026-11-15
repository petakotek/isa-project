using System.Buffers.Binary;
using System.Diagnostics;
using static proxyProject.Tests.LoggingAcceptanceAssertions;

namespace proxyProject.Tests;

[Trait("Category", "ForwardingTests")]
public class ForwardingTests
{
    [Theory]
    [InlineData(DnsTransport.Udp, DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp, DnsTransport.Tcp)]
    [InlineData(DnsTransport.Udp, DnsTransport.Tcp)]
    public async Task ConcurrentClients_WithSameQueryId_ReceiveTheirOwnResponses(
        DnsTransport firstTransport, DnsTransport secondTransport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.ResponseDelay = TimeSpan.FromMilliseconds(100);
        proxy.Upstream.ResponseFactory = query => CreateUpstreamResponse(query);
        using var firstClient = await proxy.ConnectAsync(firstTransport);
        using var secondClient = await proxy.ConnectAsync(secondTransport);
        byte[] firstQuery = DnsTestWire.CreateQuery("first.example", id: 4242);
        byte[] secondQuery = DnsTestWire.CreateQuery("second.example", id: 4242);

        // Act
        await Task.WhenAll(firstClient.SendAsync(firstQuery), secondClient.SendAsync(secondQuery));
        byte[][] responses = await Task.WhenAll(firstClient.ReceiveAsync(), secondClient.ReceiveAsync());

        // Assert
        AssertResponseMatchesQuery(responses[0], firstQuery, expectedRcode: 0);
        AssertResponseMatchesQuery(responses[1], secondQuery, expectedRcode: 0);
        Assert.Equal(2, proxy.Upstream.Requests.Count);
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 3, false)]
    [InlineData(DnsTransport.Tcp, 3, false)]
    [InlineData(DnsTransport.Udp, 5, true)]
    [InlineData(DnsTransport.Tcp, 5, true)]
    [InlineData(DnsTransport.Udp, 0, true)]
    [InlineData(DnsTransport.Tcp, 0, true)]
    public async Task ForwardedResponse_WithErrorOrOpt_IsRelayedUnchangedExceptId(
        DnsTransport transport, int rcode, bool includeOpt)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.ResponseFactory = query => CreateUpstreamResponse(query, rcode, includeOpt);
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("relay.example", id: 2468);

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        byte[] expected = (byte[])Assert.Single(proxy.Upstream.Responses).Clone();
        query.AsSpan(0, 2).CopyTo(expected);
        Assert.Equal(expected, response); // Includes AD, RCODE, OPT flags, and options.
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task RedirectingUpstream_ReturnsServfailWithoutFollowingRedirect(DnsTransport transport)
    {
        // Arrange
        await using var target = new TestDohUpstream();
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.StatusCode = 302;
        proxy.Upstream.RedirectLocation = target.Url.ToString();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("redirect.example");

        // Act
        var elapsed = Stopwatch.StartNew();
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(1));
        elapsed.Stop();

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 2);
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(1), "A redirect must fail without waiting for -w.");
        Assert.Single(proxy.Upstream.Requests);
        Assert.Empty(target.Requests);
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task OversizedForwardedResponse_WithoutEdns_TruncatesOnlyUdp(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.ResponseFactory = query => CreateUpstreamResponse(query, includeOpt: true, oversized: true);
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("large.example", type: 16); // TXT, no OPT.

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        byte[] expected = (byte[])Assert.Single(proxy.Upstream.Responses).Clone();
        query.AsSpan(0, 2).CopyTo(expected);
        Assert.True(expected.Length > 512, "The upstream response must exceed the no-EDNS limit.");
        if (transport == DnsTransport.Tcp)
            Assert.Equal(expected, response);
        else
        {
            expected = expected[..query.Length]; // Header plus complete question.
            expected[2] |= 0x02; // TC
            expected.AsSpan(6, 6).Clear(); // No answer, authority, or OPT records.
            Assert.Equal(expected, response);
        }
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 65)] // HTTPS
    [InlineData(DnsTransport.Tcp, 65)]
    [InlineData(DnsTransport.Udp, 255)] // ANY
    [InlineData(DnsTransport.Tcp, 255)]
    public async Task Query_WithHttpsOrAnyType_IsForwarded(DnsTransport transport, int queryType)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("types.example", type: checked((ushort)queryType));

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        Assert.Single(proxy.Upstream.Requests);
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task Query_WithEdnsOptions_IsForwardedWithoutRebuildingItsBytes(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("options.example");
        query[2] |= 0x02; // A permitted TC flag must also survive forwarding.
        BinaryPrimitives.WriteUInt16BigEndian(query.AsSpan(10), 1);
        query = [.. query, 0, 0, 41, 4, 208, 0, 0, 0, 0, 0, 4, 0, 12, 0, 0];

        // Act
        await client.SendAsync(query);
        await client.ReceiveAsync();

        // Assert
        byte[] request = Assert.Single(proxy.Upstream.Requests);
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16BigEndian(request));
        Assert.Equal(query[2..], request[2..]);
    }

    private static byte[] CreateUpstreamResponse(
        byte[] query, int rcode = 0, bool includeOpt = false, bool oversized = false)
    {
        byte[] headerAndQuestion = (byte[])query.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(headerAndQuestion, 0x4321);
        headerAndQuestion[2] |= 0x80;
        headerAndQuestion[3] = (byte)(0xa0 | rcode); // RA and AD, plus the chosen RCODE.
        BinaryPrimitives.WriteUInt16BigEndian(headerAndQuestion.AsSpan(6), (ushort)(oversized ? 1 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(headerAndQuestion.AsSpan(10), (ushort)(includeOpt ? 1 : 0));
        using var response = new MemoryStream();
        response.Write(headerAndQuestion);
        if (oversized)
        {
            response.Write(new byte[] { 0xc0, 0x0c, 0, 16, 0, 1, 0, 0, 1, 44, 2, 91 });
            byte[] text = Enumerable.Repeat((byte)'x', 200).ToArray();
            for (int i = 0; i < 3; i++)
            {
                response.WriteByte(200);
                response.Write(text);
            }
        }
        if (includeOpt)
            response.Write(new byte[] { 0, 0, 41, 4, 208, 0, 0, 0x80, 0, 0, 4, 0, 12, 0, 0 });
        return response.ToArray();
    }
}
