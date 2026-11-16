using System.Diagnostics;
using static proxyProject.Tests.LoggingAcceptanceAssertions;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
// and subsequently adapted by the author.

[Trait("Category", "LoggingAcceptance")]
public class LoggingAcceptanceTests
{
    [Theory]
    [InlineData(DnsTransport.Udp, "blocked-local-name.txt")]
    [InlineData(DnsTransport.Tcp, "blocked-local-name.txt")]
    [InlineData(DnsTransport.Udp, "blocked-test-tld.txt")]
    [InlineData(DnsTransport.Tcp, "blocked-test-tld.txt")]
    public async Task Query_ForBlockedNameInLoadedZone_ReturnsLocalAnswerAndWritesOneLog(
        DnsTransport transport, string blocklistFile)
    {
        // Arrange
        const string queryName = "www.proxy.test";
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(blocklistFile: blocklistFile);
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery(queryName);
        string expectedLog = $"{client.Endpoint} {queryName}. A local NOERROR";

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        AssertAuthoritativeResponse(response);
        AssertRecordCounts(response, expectedAnswers: 2, expectedAuthorities: 0);
        AssertLogsMatch(stdout, [expectedLog]);
        Assert.Empty(proxy.Upstream.Requests);
        Assert.Equal(0, client.Available);
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task Query_ForMissingNameInBlockedZone_ReturnsLocalNxdomainAndWritesOneLog(
        DnsTransport transport)
    {
        // Arrange
        const string queryName = "missing.proxy.test";
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(blocklistFile: "blocked-test-tld.txt");
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery(queryName);
        string expectedLog = $"{client.Endpoint} {queryName}. A local NXDOMAIN";

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 3);
        AssertAuthoritativeResponse(response);
        AssertRecordCounts(response, expectedAnswers: 0, expectedAuthorities: 1);
        AssertLogsMatch(stdout, [expectedLog]);
        Assert.Empty(proxy.Upstream.Requests);
        Assert.Equal(0, client.Available);
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 1, "A")]
    [InlineData(DnsTransport.Tcp, 2, "NS")]
    [InlineData(DnsTransport.Udp, 2, "NS")]
    public async Task Query_WithRegisteredType_LogsItsMnemonic(
        DnsTransport transport, int queryType, string expectedType)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("unknown.example", type: checked((ushort)queryType));
        string expectedLog = $"{client.Endpoint} unknown.example. {expectedType} forwarded NOERROR";

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        AssertLogsMatch(stdout, [expectedLog]);
        Assert.Single(proxy.Upstream.Requests);
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 56881, "TYPE56881")]
    public async Task Query_WithUnknownType_LogsItsTypeNumber(
        DnsTransport transport, int queryType, string expectedType)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("unknown.example", type: checked((ushort)queryType));
        string expectedLog = $"{client.Endpoint} unknown.example. {expectedType} forwarded NOERROR";

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        string stdout = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        AssertLogsMatch(stdout, [expectedLog]);
        Assert.Single(proxy.Upstream.Requests);
    }

    [Theory]
    [InlineData(DnsTransport.Udp, 12, "UNASSIGNED")]
    [InlineData(DnsTransport.Tcp, 12, "UNASSIGNED")]
    [InlineData(DnsTransport.Udp, 13, "UNASSIGNED")]
    [InlineData(DnsTransport.Tcp, 13, "UNASSIGNED")]
    [InlineData(DnsTransport.Udp, 14, "UNASSIGNED")]
    [InlineData(DnsTransport.Tcp, 14, "UNASSIGNED")]
    [InlineData(DnsTransport.Udp, 15, "UNASSIGNED")]
    [InlineData(DnsTransport.Tcp, 15, "UNASSIGNED")]
    public async Task Queries_WithUnassignedRcode_ReturnResponsesAndLogEachMessage(
        DnsTransport transport, int rcode, string expectedRcode)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.Rcode = rcode;
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("rcode.example");
        string expectedLog = $"{client.Endpoint} rcode.example. A forwarded {expectedRcode}";

        // Act
        await client.SendAsync(query);
        byte[] firstResponse = await client.ReceiveAsync();
        await client.SendAsync(query);
        byte[] secondResponse = await client.ReceiveAsync();
        string stdout = await proxy.ReadLogsAsync(expectedLines: 2);

        // Assert
        AssertResponseMatchesQuery(firstResponse, query, expectedRcode: rcode);
        AssertResponseMatchesQuery(secondResponse, query, expectedRcode: rcode);
        AssertLogsMatch(stdout, [expectedLog, expectedLog]);
        Assert.Equal(2, proxy.Upstream.Requests.Count);
    }

    [Fact]
    public async Task ConcurrentUdpAndTcpMessages_WriteExactlyOneValidLogPerCompleteMessage()
    {
        // Arrange
        const int clientsPerScenario = 4;
        const int expectedForwardedClients = clientsPerScenario * 2; // UDP and TCP.
        const int expectedHttpRequests = expectedForwardedClients * 2; // Two queries per client.

        await using var proxy = await LoggingAcceptanceHarness.StartAsync();
        proxy.Upstream.HoldResponses = true;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var clients = new List<ConcurrentClient>();

        try
        {
            await ArrangeConcurrentClientsAsync(proxy, clients, clientsPerScenario);
            using var incompleteClient = await proxy.ConnectAsync(DnsTransport.Tcp);
            using var emptyDatagramClient = await proxy.ConnectAsync(DnsTransport.Udp);
            string[] expectedLogs = clients.SelectMany(client => client.ExpectedLogs)
                .Append($"{emptyDatagramClient.Endpoint} - - dropped -").ToArray();
            Task<ClientResponses>[] requests = clients
                .Select(client => SendQueriesAsync(client, startGate.Task)).ToArray();

            // Act
            await incompleteClient.SendIncompleteFrameAsync();
            incompleteClient.Dispose(); // Closing mid-frame must not produce a log.
            await emptyDatagramClient.SendAsync([]);
            startGate.SetResult();
            await WaitForUpstreamRequestsAsync(proxy.Upstream, expectedForwardedClients);
            proxy.Upstream.ReleaseResponses.SetResult();
            ClientResponses[] results = await Task.WhenAll(requests);
            string stdout = await proxy.ReadLogsAsync(expectedLines: expectedLogs.Length);

            // Assert
            AssertConcurrentResponsesMatchQueries(results);
            AssertLogsMatch(stdout, expectedLogs);
            Assert.All(clients, client => Assert.Equal(0, client.Connection.Available));
            Assert.Equal(0, emptyDatagramClient.Available);
            Assert.Equal(expectedHttpRequests, proxy.Upstream.Requests.Count);
        }
        finally
        {
            startGate.TrySetResult();
            proxy.Upstream.ReleaseResponses.TrySetResult();
            foreach (var client in clients) client.Connection.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstQuery_AfterStartup_WritesOneQueryLogAndKeepsDiagnosticsOnStderr(bool implicitOrigin)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(implicitOrigin: implicitOrigin);
        using var client = await proxy.ConnectAsync(DnsTransport.Udp);
        byte[] query = DnsTestWire.CreateQuery("www.proxy.test");
        string expectedLog = $"{client.Endpoint} www.proxy.test. A local NOERROR";

        // Act
        string startupStdout = await proxy.ReadLogsAsync(expectedLines: 0);
        string startupStderr = proxy.Stderr;
        int startupHttpRequests = proxy.Upstream.Requests.Count;
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        string stdoutAfterQuery = await proxy.ReadLogsAsync(expectedLines: 1);

        // Assert
        Assert.Empty(startupStdout);
        Assert.Contains($"listening on 127.0.0.1:{proxy.Port}", startupStderr);
        Assert.Equal(0, startupHttpRequests);
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        AssertLogsMatch(stdoutAfterQuery, [expectedLog]);
    }

    private sealed record ConcurrentScenario(
        string QueryName, string ExpectedLogFields, int? ExpectedRcode,
        ushort QueryClass = 1, bool IsDnsResponse = false);

    private static readonly ConcurrentScenario[] ConcurrentScenarios =
    [
        new("www.proxy.test", "www.proxy.test. A local NOERROR", ExpectedRcode: 0),
        new("ads.blocked.test", "ads.blocked.test. A blocked NXDOMAIN", ExpectedRcode: 3),
        new("forwarded.example", "forwarded.example. A forwarded NOERROR", ExpectedRcode: 0),
        new("invalid.example", "- - invalid NOTIMP", ExpectedRcode: 4, QueryClass: 3),
        new("dropped.example", "- - dropped -", ExpectedRcode: null, IsDnsResponse: true)
    ];

    private sealed record ConcurrentClient(
        DnsTestClient Connection, byte[] Query, ConcurrentScenario Scenario, int MessageCount)
    {
        public IEnumerable<string> ExpectedLogs => Enumerable.Repeat(
            $"{Connection.Endpoint} {Scenario.ExpectedLogFields}", MessageCount);
    }

    private sealed record ClientResponses(ConcurrentClient Client, IReadOnlyList<byte[]> Responses);

    private static async Task ArrangeConcurrentClientsAsync(
        LoggingAcceptanceHarness proxy, List<ConcurrentClient> clients, int clientsPerScenario)
    {
        foreach (var transport in new[] { DnsTransport.Udp, DnsTransport.Tcp })
        foreach (var scenario in ConcurrentScenarios)
            for (int i = 0; i < clientsPerScenario; i++)
            {
                var connection = await proxy.ConnectAsync(transport);
                byte[] query = DnsTestWire.CreateQuery(scenario.QueryName, queryClass: scenario.QueryClass);
                if (scenario.IsDnsResponse) query[2] |= 0x80; // QR=1: dropped at validation step 2.

                bool closesAfterDrop = transport == DnsTransport.Tcp && scenario.ExpectedRcode is null;
                clients.Add(new ConcurrentClient(connection, query, scenario, closesAfterDrop ? 1 : 2));
            }
    }

    private static async Task<ClientResponses> SendQueriesAsync(ConcurrentClient client, Task startGate)
    {
        await startGate;
        var responses = new List<byte[]>();
        for (int i = 0; i < client.MessageCount; i++)
        {
            await client.Connection.SendAsync(client.Query);
            if (client.Scenario.ExpectedRcode is not null)
                responses.Add(await client.Connection.ReceiveAsync());
        }
        return new ClientResponses(client, responses);
    }

    private static async Task WaitForUpstreamRequestsAsync(TestDohUpstream upstream, int expectedCount)
    {
        var timer = Stopwatch.StartNew();
        while (upstream.Requests.Count < expectedCount && timer.Elapsed < TimeSpan.FromSeconds(2))
            await Task.Delay(10);
    }

    private static void AssertConcurrentResponsesMatchQueries(IEnumerable<ClientResponses> results)
    {
        foreach (var result in results)
        {
            if (result.Client.Scenario.ExpectedRcode is not int expectedRcode) continue;
            foreach (byte[] response in result.Responses)
                AssertResponseMatchesQuery(response, result.Client.Query, expectedRcode);
        }
    }
}
