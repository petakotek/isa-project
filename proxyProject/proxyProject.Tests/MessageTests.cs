using System.Buffers.Binary;
using static proxyProject.Tests.LoggingAcceptanceAssertions;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
// and subsequently adapted by the author.
[Trait("Category", "MessageTests")]
public class MessageTests
{
    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task Question_WithLabelLongerThan63Bytes_ReturnsFormerr(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] header = DnsTestWire.CreateQuery("valid.example")[..12];
        byte[] query = [.. header, 64, .. Enumerable.Repeat((byte)'a', 64), 0, 0, 1, 0, 1];

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        Assert.Equal(12, response.Length);
        Assert.Equal(query[..2], response[..2]);
        Assert.Equal(1, response[3] & 15); // FORMERR
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(4)));
        Assert.Empty(proxy.Upstream.Requests);
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task Query_WithQdCountZero_ReturnsFormerrWithoutParsingQuestion(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("www.proxy.test");
        BinaryPrimitives.WriteUInt16BigEndian(query.AsSpan(4), 0);

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        Assert.Equal(12, response.Length);
        Assert.Equal(query[..2], response[..2]);
        Assert.Equal(1, response[3] & 15); // FORMERR, not a local answer.
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(4)));
        Assert.Empty(proxy.Upstream.Requests);
    }

    [Fact]
    public async Task EmptyUdpDatagram_IsDroppedAndLoggedWithoutResponse()
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(DnsTransport.Udp);

        // Act
        await client.SendAsync([]);
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);
        Task<byte[]> response = client.ReceiveAsync().WaitAsync(TimeSpan.FromMilliseconds(200));

        // Assert
        await Assert.ThrowsAsync<TimeoutException>(() => response);
        AssertLogsMatch(stdout, [$"{client.Endpoint} - - dropped -"]);
        Assert.Empty(proxy.Upstream.Requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task CompleteTcpFrame_ShorterThanDnsHeader_IsDroppedLoggedAndClosed(int payloadLength)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(DnsTransport.Tcp);
        byte[] payload = new byte[payloadLength];

        // Act
        await client.SendAsync(payload);
        Task<byte[]> response = client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(1));
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        // Closing a dropped connection may be observed as FIN or a reset.
        AssertLogsMatch(stdout, [$"{client.Endpoint} - - dropped -"]);
    }
}
