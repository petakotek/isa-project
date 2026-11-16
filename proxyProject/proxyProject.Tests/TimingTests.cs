using System.Diagnostics;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
// and subsequently adapted by the author.
[Trait("Category", "TimingTests")]
public class TimingTests
{
    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task ConcurrentQueries_WithThreeSecondUpstreamDelay_KeepLocalResponseFast(
        DnsTransport transport)
    {
        // Arrange
        const int forwardedQueryCount = 10;
        var upstreamDelay = TimeSpan.FromSeconds(3);
        var localDeadline = TimeSpan.FromMilliseconds(200);
        var forwardedDeadline = TimeSpan.FromSeconds(5);

        // -w is two seconds above the upstream delay for this successful exchange.
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(timeoutSeconds: 5);
        proxy.Upstream.ResponseDelay = upstreamDelay;
        using var localClient = await proxy.ConnectAsync(transport);
        byte[] localQuery = DnsTestWire.CreateQuery("www.proxy.test");
        var forwardedClients = new List<DnsTestClient>();

        try
        {
            for (int i = 0; i < forwardedQueryCount; i++)
                forwardedClients.Add(await proxy.ConnectAsync(transport));

            // The assignment measures local timing after one warm-up query.
            await localClient.SendAsync(localQuery);
            await localClient.ReceiveAsync();

            // Act
            Task<TimedResponse>[] forwardedRequests = forwardedClients
                .Select((client, index) => MeasureQueryAsync(client,
                    DnsTestWire.CreateQuery($"timing-{index}.example"), forwardedDeadline))
                .ToArray();
            TimedResponse localResponse = await MeasureQueryAsync(localClient, localQuery, localDeadline);
            TimedResponse[] forwardedResponses = await Task.WhenAll(forwardedRequests);

            // Assert
            Assert.InRange(localResponse.Elapsed, TimeSpan.Zero, localDeadline);
            Assert.All(forwardedResponses, response =>
                Assert.InRange(response.Elapsed, upstreamDelay, forwardedDeadline));
        }
        finally
        {
            foreach (var client in forwardedClients) client.Dispose();
        }
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 1)]
    [InlineData(DnsTransport.Tcp, 1)]
    [InlineData(DnsTransport.Udp, 2)]
    [InlineData(DnsTransport.Tcp, 2)]
    [InlineData(DnsTransport.Udp, null)] // Omit -w: its default must be three seconds.
    [InlineData(DnsTransport.Tcp, null)]
    public async Task Query_WhenUpstreamExceedsTimeout_ReturnsServfailAtDeadline(
        DnsTransport transport, int? configuredTimeoutSeconds)
    {
        // Arrange
        int timeoutSeconds = configuredTimeoutSeconds ?? 3;
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);
        var responseDeadline = timeout + TimeSpan.FromSeconds(1);
        var timerTolerance = TimeSpan.FromMilliseconds(50);

        await using var proxy = await LoggingAcceptanceHarness.StartAsync(
            timeoutSeconds: configuredTimeoutSeconds);
        // Deliberately exceed -w so the timeout, rather than the upstream, decides.
        proxy.Upstream.ResponseDelay = timeout + TimeSpan.FromSeconds(2);
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("timeout.example");

        // Act
        TimedResponse response = await MeasureQueryAsync(client, query, responseDeadline);

        // Assert
        Assert.InRange(response.Elapsed, timeout - timerTolerance, responseDeadline);
        Assert.True(response.Message.Length >= 12, "Expected a complete DNS response header.");
        Assert.True((response.Message[2] & 0x80) != 0, "Expected a DNS response (QR=1).");
        Assert.Equal(2, response.Message[3] & 0x0f); // SERVFAIL
    }

    private sealed record TimedResponse(byte[] Message, TimeSpan Elapsed);

    private static async Task<TimedResponse> MeasureQueryAsync(
        DnsTestClient client, byte[] query, TimeSpan responseDeadline)
    {
        var stopwatch = Stopwatch.StartNew();
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync().WaitAsync(responseDeadline);
        stopwatch.Stop();
        return new TimedResponse(response, stopwatch.Elapsed);
    }
}
