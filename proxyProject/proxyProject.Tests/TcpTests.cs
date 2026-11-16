using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using proxyProject.Socketer;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
// and subsequently adapted by the author.
[Trait("Category", "TcpTests")]
public class TcpTests
{
    [Fact]
    public async Task Query_SplitAcrossPrefixAndPayloadWrites_ReturnsCompleteResponse()
    {
        // Arrange
        await using var server = new TestServer();
        using var client = await server.Connect();
        client.NoDelay = true;
        var stream = client.GetStream();
        byte[] frame = Query(501);

        // Act
        await stream.WriteAsync(frame.AsMemory(0, 2), server.Token);
        await stream.WriteAsync(frame.AsMemory(2, 4), server.Token);
        await Task.Delay(30, server.Token);
        await stream.WriteAsync(frame.AsMemory(6), server.Token);
        byte[] response = await ReadResponse(stream, server.Token).WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        AssertBlocked(response, 501);
    }

    [Fact]
    public async Task IdleTcpClient_DoesNotStallUdpQueries()
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var idle = await proxy.ConnectAsync(DnsTransport.Tcp);
        using var active = await proxy.ConnectAsync(DnsTransport.Udp);
        byte[] query = DnsTestWire.CreateQuery("www.proxy.test");
        await active.SendAsync(query);
        await active.ReceiveAsync(); // Warm up local processing.

        // Act
        await active.SendAsync(query);
        byte[] response = await active.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(1));

        // Assert
        LoggingAcceptanceAssertions.AssertResponseMatchesQuery(response, query, expectedRcode: 0);
    }

    
    [Fact]
    public async Task MultipleQueriesOnOneConnection_ReturnSeparateResponses()
    {
        // Arrange
        await using var server = new TestServer();
        using var client = await server.Connect();
        var stream = client.GetStream();
        byte[] frames = Query(101).Concat(Query(102)).ToArray();

        // Act
        await stream.WriteAsync(frames, server.Token);
        byte[] firstResponse = await ReadResponse(stream, server.Token);
        byte[] secondResponse = await ReadResponse(stream, server.Token);

        // Assert
        AssertBlocked(firstResponse, 101);
        AssertBlocked(secondResponse, 102);
    }

    [Fact]
    public async Task IdleClient_DoesNotPreventAnotherClientFromReceivingResponse()
    {
        // Arrange
        await using var server = new TestServer();
        using var idle = await server.Connect();
        using var active = await server.Connect();

        // Act
        await active.GetStream().WriteAsync(Query(201), server.Token);
        byte[] response = await ReadResponse(active.GetStream(), server.Token);

        // Assert
        AssertBlocked(response, 201);
    }

    [Fact]
    public async Task DisconnectDuringPayload_DoesNotStopListener()
    {
        // Arrange
        await using var server = new TestServer();
        using var incomplete = await server.Connect();

        // Act
        await incomplete.GetStream().WriteAsync(Query(301).AsMemory(0, 5), server.Token);
        incomplete.Dispose();
        using var client = await server.Connect();
        await client.GetStream().WriteAsync(Query(302), server.Token);
        byte[] response = await ReadResponse(client.GetStream(), server.Token);

        // Assert
        AssertBlocked(response, 302);
    }

    [Theory]
    [InlineData(251)] // IXFR
    [InlineData(252)] // AXFR
    public async Task ZoneTransfer_ReturnsRefused(int queryType)
    {
        // Arrange
        await using var server = new TestServer();
        using var client = await server.Connect();
        byte[] frame = Query(401);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(frame.Length - 4), (ushort)queryType);

        // Act
        await client.GetStream().WriteAsync(frame, server.Token);
        byte[] response = await ReadResponse(client.GetStream(), server.Token);

        // Assert
        Assert.Equal((ushort)401, BinaryPrimitives.ReadUInt16BigEndian(response));
        Assert.True((response[2] & 0x80) != 0, "Expected a DNS response.");
        Assert.Equal(5, response[3] & 0x0f); // REFUSED, before blocklist processing
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(4)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(6)));
        Assert.Equal(frame.AsSpan(14).ToArray(), response.AsSpan(12).ToArray());
    }

    private static byte[] Query(ushort id)
    {
        // Standard recursive IN A query for ads.blocked.test, without EDNS.
        byte[] payload = [0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0,
            3, (byte)'a', (byte)'d', (byte)'s',
            7, (byte)'b', (byte)'l', (byte)'o', (byte)'c', (byte)'k', (byte)'e', (byte)'d',
            4, (byte)'t', (byte)'e', (byte)'s', (byte)'t', 0, 0, 1, 0, 1];
        BinaryPrimitives.WriteUInt16BigEndian(payload, id);
        byte[] frame = new byte[payload.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)payload.Length);
        payload.CopyTo(frame, 2);
        return frame;
    }

    private static async Task<byte[]> ReadResponse(NetworkStream stream, CancellationToken token)
    {
        byte[] prefix = new byte[2];
        await stream.ReadExactlyAsync(prefix, token);
        int length = BinaryPrimitives.ReadUInt16BigEndian(prefix);
        Assert.True(length >= 12, $"Invalid DNS response length: {length}");
        byte[] response = new byte[length];
        await stream.ReadExactlyAsync(response, token);
        return response;
    }

    private static void AssertBlocked(byte[] response, ushort id)
    {
        Assert.Equal(id, BinaryPrimitives.ReadUInt16BigEndian(response));
        Assert.True((response[2] & 0x80) != 0, "Expected a DNS response.");
        Assert.Equal(3, response[3] & 0x0f); // NXDOMAIN
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(4)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16BigEndian(response.AsSpan(6)));
        Assert.Equal(Query(id).AsSpan(14).ToArray(), response.AsSpan(12).ToArray());
    }

    private sealed class TestServer : IAsyncDisposable
    {
        private readonly CancellationTokenSource _lifetime = new(TimeSpan.FromSeconds(10));
        private readonly ISocketProduct _product;
        private readonly Task _listener;
        public CancellationToken Token => _lifetime.Token;

        public TestServer()
        {
            _product = new TcpSocketFactory(false, 1).CreateSocket("127.0.0.1", 0);
            _listener = _product.StartReceive(
                [new LinkedList<string>(["ads.blocked.test"])], null,
                new Uri("http://127.0.0.1:1/dns-query"), Token);
        }

        public async Task<TcpClient> Connect()
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(IPAddress.Loopback,
                    ((IPEndPoint)_product.GetSocket().LocalEndPoint!).Port, Token);
                return client;
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _lifetime.CancelAsync();
            try { await _listener; }
            catch (OperationCanceledException) when (Token.IsCancellationRequested) { }
            finally { _lifetime.Dispose(); }
        }
    }
}
