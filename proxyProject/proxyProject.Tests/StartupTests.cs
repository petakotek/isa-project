using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using static proxyProject.Tests.LoggingAcceptanceAssertions;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
// and subsequently adapted by the author.
[Trait("Category", "StartupTests")]
public class StartupTests
{
    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    public async Task Help_WithInvalidOtherOptions_PrintsUsageAndExitsSuccessfully(string helpOption)
    {
        // Arrange
        string[] arguments = [helpOption, "-u", "not-a-url", "-p", "0"];

        // Act
        ProcessResult result = await RunProxyAsync(arguments);

        // Assert
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Usage", result.Stdout, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("listening on ", result.Stderr);
    }

    [Fact]
    public async Task Startup_WithoutUpstream_ExitsWithUsageError()
    {
        // Arrange
        string[] arguments = [];

        // Act
        ProcessResult result = await RunProxyAsync(arguments);

        // Assert
        Assert.Equal(64, result.ExitCode);
        Assert.Empty(result.Stdout);
        Assert.NotEmpty(result.Stderr);
        Assert.DoesNotContain("listening on ", result.Stderr);
    }

    [Theory]
    [InlineData(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)]
    [InlineData(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp)]
    [InlineData(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)]
    [InlineData(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp)]
    public async Task Startup_WhenAnyRequiredSocketIsOccupied_ExitsBeforeServing(
        AddressFamily family, SocketType socketType, ProtocolType protocol)
    {
        // Arrange
        using var occupied = new Socket(family, socketType, protocol);
        occupied.ExclusiveAddressUse = true;
        if (family == AddressFamily.InterNetworkV6) occupied.DualMode = false;
        occupied.Bind(new IPEndPoint(family == AddressFamily.InterNetwork
            ? IPAddress.Loopback : IPAddress.IPv6Loopback, 0));
        if (socketType == SocketType.Stream) occupied.Listen();
        string port = ((IPEndPoint)occupied.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
        string zone = Path.Combine(AppContext.BaseDirectory, "Fixtures", "proxy.test.zone");

        // Act
        ProcessResult result = await RunProxyAsync(
            "-u", "http://127.0.0.1:1/dns-query", "-p", port, "-z", zone);

        // Assert
        Assert.Equal(69, result.ExitCode);
        Assert.Empty(result.Stdout);
        Assert.DoesNotContain("listening on ", result.Stderr);
    }

    [Theory]
    [InlineData("127.0.0.1", DnsTransport.Udp)]
    [InlineData("127.0.0.1", DnsTransport.Tcp)]
    [InlineData("::1", DnsTransport.Udp)]
    [InlineData("::1", DnsTransport.Tcp)]
    public async Task ExplicitAddress_ServesOnlyTheSelectedAddressFamily(string address, DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(address: address);
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("www.proxy.test");
        IPAddress otherAddress = address == "127.0.0.1" ? IPAddress.IPv6Loopback : IPAddress.Loopback;
        using var otherFamilyClient = new TcpClient(otherAddress.AddressFamily);

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();
        bool otherFamilyAccepted;
        try
        {
            await otherFamilyClient.ConnectAsync(otherAddress, proxy.Port).WaitAsync(TimeSpan.FromSeconds(1));
            otherFamilyAccepted = true;
        }
        catch (SocketException) { otherFamilyAccepted = false; }

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
        Assert.False(otherFamilyAccepted, "An explicit -a must not bind the other address family.");
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task DefaultAddress_ServesBothIpv4AndIpv6(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(address: null);
        using var ipv4 = await proxy.ConnectAsync(transport, IPAddress.Loopback);
        using var ipv6 = await proxy.ConnectAsync(transport, IPAddress.IPv6Loopback);
        byte[] query = DnsTestWire.CreateQuery("www.proxy.test");

        // Act
        await Task.WhenAll(ipv4.SendAsync(query), ipv6.SendAsync(query));
        byte[][] responses = await Task.WhenAll(ipv4.ReceiveAsync(), ipv6.ReceiveAsync());

        // Assert
        Assert.All(responses, response => AssertResponseMatchesQuery(response, query, expectedRcode: 0));
    }

    [Fact]
    public async Task Startup_WithoutOptionalZoneFiles_CanForwardQueries()
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(includeZone: false);
        using var client = await proxy.ConnectAsync(DnsTransport.Udp);
        byte[] query = DnsTestWire.CreateQuery("without-zone.example");

        // Act
        await client.SendAsync(query);
        byte[] response = await client.ReceiveAsync();

        // Assert
        AssertResponseMatchesQuery(response, query, expectedRcode: 0);
    }

    [Theory]
    [InlineData(DnsTransport.Udp)]
    [InlineData(DnsTransport.Tcp)]
    public async Task Sigterm_WithQueryInFlight_SendsServfailLogsOnceAndExitsWithinTwoSeconds(DnsTransport transport)
    {
        // Arrange
        await using var proxy = await LoggingAcceptanceHarness.StartAsync(timeoutSeconds: 30);
        proxy.Upstream.HoldResponses = true;
        using var client = await proxy.ConnectAsync(transport);
        byte[] query = DnsTestWire.CreateQuery("shutdown.example");
        await client.SendAsync(query);
        Task<byte[]> pendingResponse = client.ReceiveAsync();
        await proxy.Upstream.FirstRequestReceived.Task.WaitAsync(TimeSpan.FromSeconds(3));

        // Act
        var elapsed = Stopwatch.StartNew();
        int exitCode = await proxy.TerminateAsync();
        byte[] response = [];
        Exception? receiveFailure = null;
        try { response = await pendingResponse.WaitAsync(TimeSpan.FromSeconds(2)); }
        catch (Exception error) when (error is TimeoutException or IOException or SocketException)
        {
            receiveFailure = error;
        }
        elapsed.Stop();

        // Assert
        Assert.Equal(0, exitCode);
        Assert.InRange(elapsed.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        Assert.Null(receiveFailure);
        AssertResponseMatchesQuery(response, query, expectedRcode: 2);
        AssertLogsMatch(proxy.Stdout, [$"{client.Endpoint} shutdown.example. A forwarded SERVFAIL"]);
    }

    private sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);

    private static async Task<ProcessResult> RunProxyAsync(params string[] arguments)
    {
        using var process = Process.Start(LoggingAcceptanceHarness.CreateStartInfo(arguments))
            ?? throw new InvalidOperationException("Could not start proxy.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
        return new ProcessResult(process.ExitCode, await stdout, await stderr);
    }
}
