using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace proxyProject.Tests;
// Created with AI assistance - Codex
public enum DnsTransport
{
    Udp,
    Tcp
}

internal sealed class LoggingAcceptanceHarness : IAsyncDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"dnsproxy-logging-{Guid.NewGuid():N}");
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();
    private Process? _process;
    private Task[] _pumps = [];
    private readonly bool _trace;
    private int _port;
    private string? _address;

    public TestDohUpstream Upstream { get; } = new();
    public string Stdout { get { lock (_stdout) return _stdout.ToString(); } }
    public string Stderr { get { lock (_stderr) return _stderr.ToString(); } }
    public string TracePath => Path.Combine(_directory, "syscalls.txt");
    public int Port => _port;

    private LoggingAcceptanceHarness(bool trace) => _trace = trace;

    public static async Task<LoggingAcceptanceHarness> StartAsync(string blocklist = "ads.blocked.test\n",
        bool trace = false, bool implicitOrigin = false, int? timeoutSeconds = 3,
        string? address = "127.0.0.1", bool includeZone = true)
    {
        var server = new LoggingAcceptanceHarness(trace);
        try
        {
            await server.StartProcessAsync(blocklist, implicitOrigin, timeoutSeconds, address, includeZone);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    private async Task StartProcessAsync(string blocklist, bool implicitOrigin, int? timeoutSeconds,
        string? address, bool includeZone)
    {
        _address = address;
        Directory.CreateDirectory(_directory);
        var blockedFile = Path.Combine(_directory, "blocked.txt");
        await File.WriteAllTextAsync(blockedFile, blocklist);
        var zoneFile = Path.Combine(AppContext.BaseDirectory, "Fixtures", "proxy.test.zone");
        if (implicitOrigin)
        {
            string[] lines = await File.ReadAllLinesAsync(zoneFile);
            zoneFile = Path.Combine(_directory, "implicit-origin.zone");
            await File.WriteAllLinesAsync(zoneFile, lines
                .Where(line => !line.StartsWith("$ORIGIN"))
                .Select(line => line.StartsWith('@') ? "proxy.test." + line[1..] : line));
        }
        using (var reservation = new TcpListener(IPAddress.Loopback, 0))
        {
            reservation.Start();
            _port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        }

        var arguments = new List<string>
        {
            "-u", Upstream.Url.ToString(), "-p", _port.ToString(CultureInfo.InvariantCulture),
            "-b", blockedFile
        };
        if (address is not null) arguments.AddRange(["-a", address]);
        if (includeZone) arguments.AddRange(["-z", zoneFile]);
        if (timeoutSeconds is int timeout)
            arguments.AddRange(["-w", timeout.ToString(CultureInfo.InvariantCulture)]);

        var start = CreateStartInfo(arguments.ToArray());
        start.WorkingDirectory = _directory;
        if (_trace)
        {
            string host = start.FileName;
            string[] hostArguments = start.ArgumentList.ToArray();
            start.FileName = "strace";
            start.ArgumentList.Clear();
            foreach (string argument in new[] { "-f", "-qq", "-xx", "-s", "131072", "-e",
                         "trace=write,writev,sendto,sendmsg,dup,dup2,dup3,fcntl,close", "-o", TracePath, host }
                     .Concat(hostArguments))
                start.ArgumentList.Add(argument);
        }
        _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start proxy.");
        _pumps = [CaptureOutputAsync(_process.StandardOutput, _stdout), CaptureOutputAsync(_process.StandardError, _stderr)];

        var timer = Stopwatch.StartNew();
        while (timer.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (_process.HasExited)
                throw new InvalidOperationException($"Proxy exited with {_process.ExitCode}.\n{Stderr}\n{Stdout}");
            if (Stderr.Contains("listening on "))
            {
                // Probe TCP readiness without sending a DNS message or creating a log.
                using var probe = await ConnectAsync(DnsTransport.Tcp);
                return;
            }
            await Task.Delay(10);
        }
        throw new TimeoutException($"Proxy did not announce readiness on stderr.\n{Stderr}\n{Stdout}");
    }

    public static ProcessStartInfo CreateStartInfo(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (string argument in new[]
                 {
                     "exec", "--runtimeconfig",
                     Path.Combine(AppContext.BaseDirectory, "proxyProject.Tests.runtimeconfig.json"),
                     "--depsfile", Path.Combine(AppContext.BaseDirectory, "proxyProject.Tests.deps.json"),
                     typeof(Program).Assembly.Location
                 }.Concat(arguments))
            start.ArgumentList.Add(argument);
        start.Environment["LC_ALL"] = "C";
        start.Environment["NO_PROXY"] = "127.0.0.1,::1,localhost";
        return start;
    }

    public async Task<int> TerminateAsync()
    {
        if (_process is null) throw new InvalidOperationException("The proxy is not running.");
        var start = new ProcessStartInfo("kill") { UseShellExecute = false };
        start.ArgumentList.Add("-TERM");
        start.ArgumentList.Add(_process.Id.ToString(CultureInfo.InvariantCulture));
        using var signal = Process.Start(start) ?? throw new InvalidOperationException("Could not send SIGTERM.");
        await signal.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(1));
        if (signal.ExitCode != 0) throw new InvalidOperationException("Sending SIGTERM failed.");
        await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        await Task.WhenAll(_pumps).WaitAsync(TimeSpan.FromSeconds(1));
        return _process.ExitCode;
    }

    private static async Task CaptureOutputAsync(StreamReader reader, StringBuilder target)
    {
        char[] buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer)) > 0)
            lock (target) target.Append(buffer, 0, count);
    }

    public async Task<DnsTestClient> ConnectAsync(DnsTransport transport, IPAddress? address = null)
    {
        var client = new DnsTestClient(transport, address ?? IPAddress.Parse(_address ?? "127.0.0.1"));
        try
        {
            await client.ConnectAsync(_port);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task<string> ReadLogsAsync(int expectedLines)
    {
        var timer = Stopwatch.StartNew();
        while (Stdout.Count(c => c == '\n') < expectedLines && timer.Elapsed < TimeSpan.FromSeconds(2))
            await Task.Delay(10);
        // Include late duplicates and stray diagnostics, instead of stopping at the
        // first expected line. This also checks that logs are visible before exit.
        await Task.Delay(200);
        return Stdout;
    }

    public async Task StopAsync()
    {
        if (_process is null) return;
        if (!_process.HasExited) _process.Kill(entireProcessTree: true);
        await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        await Task.WhenAll(_pumps).WaitAsync(TimeSpan.FromSeconds(5));
        _process.Dispose();
        _process = null;
    }

    public async ValueTask DisposeAsync()
    {
        try { await StopAsync(); }
        finally
        {
            await Upstream.DisposeAsync();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }
    }
}

internal sealed class DnsTestClient : IDisposable
{
    private readonly DnsTransport _transport;
    private readonly IPAddress _address;
    private readonly Socket _socket;
    private readonly CancellationTokenSource _deadline = new(TimeSpan.FromSeconds(10));
    private NetworkStream? _stream;
    public string Endpoint => _socket.LocalEndPoint!.ToString()!;
    public int Available => _socket.Available;

    public DnsTestClient(DnsTransport transport, IPAddress? address = null)
    {
        _transport = transport;
        _address = address ?? IPAddress.Loopback;
        bool useTcp = transport == DnsTransport.Tcp;
        _socket = new Socket(_address.AddressFamily, useTcp ? SocketType.Stream : SocketType.Dgram,
            useTcp ? ProtocolType.Tcp : ProtocolType.Udp);
        _socket.Bind(new IPEndPoint(_address, 0));
    }

    public async Task ConnectAsync(int port)
    {
        await _socket.ConnectAsync(new IPEndPoint(_address, port), _deadline.Token);
        if (_transport == DnsTransport.Tcp) _stream = new NetworkStream(_socket, ownsSocket: false);
    }

    public async Task SendAsync(byte[] payload)
    {
        if (_transport == DnsTransport.Tcp)
        {
            byte[] frame = new byte[payload.Length + 2];
            BinaryPrimitives.WriteUInt16BigEndian(frame, checked((ushort)payload.Length));
            payload.CopyTo(frame, 2);
            await _stream!.WriteAsync(frame, _deadline.Token);
        }
        else
        {
            int sentBytes = await _socket.SendAsync(payload, SocketFlags.None, _deadline.Token);
            if (sentBytes != payload.Length) throw new IOException("Could not send the complete DNS datagram.");
        }
    }

    // Used to prove that an unfinished TCP frame is not a complete DNS message.
    public async Task SendIncompleteFrameAsync() =>
        await _stream!.WriteAsync(new byte[] { 0, 32, 0, 1, 1 }, _deadline.Token);

    public async Task<byte[]> ReceiveAsync()
    {
        if (_transport == DnsTransport.Tcp)
        {
            byte[] prefix = new byte[2];
            await _stream!.ReadExactlyAsync(prefix, _deadline.Token);
            byte[] payload = new byte[BinaryPrimitives.ReadUInt16BigEndian(prefix)];
            await _stream.ReadExactlyAsync(payload, _deadline.Token);
            return payload;
        }
        byte[] buffer = new byte[65535];
        int count = await _socket.ReceiveAsync(buffer, SocketFlags.None, _deadline.Token);
        return buffer[..count];
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _socket.Dispose();
        _deadline.Dispose();
    }
}

internal static class DnsTestWire
{
    public static byte[][] EncodeLabels(string name) =>
        name.TrimEnd('.').Split('.').Select(Encoding.ASCII.GetBytes).ToArray();

    public static byte[] CreateQuery(string name, ushort type = 1, ushort id = 0x6a7b, ushort queryClass = 1) =>
        CreateQuery(EncodeLabels(name), type, id, queryClass);

    public static byte[] CreateQuery(byte[][] labels, ushort type = 1, ushort id = 0x6a7b, ushort queryClass = 1)
    {
        using var buffer = new MemoryStream();
        buffer.Write(new byte[] { 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
        foreach (var label in labels)
        {
            Assert.InRange(label.Length, 1, 63);
            buffer.WriteByte((byte)label.Length);
            buffer.Write(label);
        }
        buffer.WriteByte(0);
        buffer.Write(new byte[4]);
        byte[] query = buffer.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(query, id);
        BinaryPrimitives.WriteUInt16BigEndian(query.AsSpan(query.Length - 4), type);
        BinaryPrimitives.WriteUInt16BigEndian(query.AsSpan(query.Length - 2), queryClass);
        return query;
    }
}

// HttpListener supplies HTTP framing so the fixture can focus on DNS. Every request
// is recorded before it is answered. The response echoes the exact wire question.
internal sealed class TestDohUpstream : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly List<Task> _handlers = [];
    public ConcurrentQueue<byte[]> Requests { get; } = new();
    public ConcurrentQueue<byte[]> Responses { get; } = new();
    public TaskCompletionSource FirstRequestReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Func<byte[], byte[]>? ResponseFactory { get; set; }
    public string? RedirectLocation { get; set; }
    public int Rcode { get; set; }
    public int StatusCode { get; set; } = 200;
    public TimeSpan ResponseDelay { get; set; }
    public bool HoldResponses { get; set; }
    public TaskCompletionSource ReleaseResponses { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Uri Url { get; }

    public TestDohUpstream()
    {
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        int port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        Url = new Uri($"http://127.0.0.1:{port}/dns-query/");
        _listener.Prefixes.Add(Url.ToString());
        _listener.IgnoreWriteExceptions = true;
        _listener.Start();
        _loop = ListenAsync();
    }

    private async Task ListenAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var context = await _listener.GetContextAsync().WaitAsync(_stop.Token);
                _handlers.Add(AnswerAsync(context));
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        try
        {
            using var body = new MemoryStream();
            await context.Request.InputStream.CopyToAsync(body, _stop.Token);
            byte[] query = body.ToArray();
            Requests.Enqueue(query);
            FirstRequestReceived.TrySetResult();
            if (HoldResponses) await ReleaseResponses.Task.WaitAsync(_stop.Token);
            // Simulate an external DNS resolver taking time to produce its response.
            await Task.Delay(ResponseDelay, _stop.Token);
            byte[] response;
            if (ResponseFactory is not null)
                response = ResponseFactory(query);
            else
            {
                response = (byte[])query.Clone();
                response[2] = (byte)((response[2] & 1) | 0x80);
                response[3] = (byte)(0x80 | Rcode);
            }
            Responses.Enqueue((byte[])response.Clone());
            context.Response.StatusCode = StatusCode;
            if (RedirectLocation is not null) context.Response.RedirectLocation = RedirectLocation;
            context.Response.ContentType = "application/dns-message";
            context.Response.ContentLength64 = response.Length;
            await context.Response.OutputStream.WriteAsync(response, _stop.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        finally { context.Response.Close(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        await Task.WhenAll(_handlers);
        _listener.Close();
        _stop.Dispose();
    }
}
