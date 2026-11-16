using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace proxyProject.Tests;
// Created with AI assistance - Codex

// One real proxy process per test class, with isolated inputs and no public upstream dependency.
public sealed class DigProxyFixture : IAsyncLifetime
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"dnsproxy-dig-{Guid.NewGuid():N}");
    private Process? _proxy;
    private Task<string>? _stdout;
    private Task<string>? _stderr;
    private int _port;

    public async Task InitializeAsync()
    {
        try
        {
            await Run("dig", ["-v"]);
            Directory.CreateDirectory(_directory);
            var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
            var zoneFile = Path.Combine(_directory, "proxy.test.zone");
            File.Copy(Path.Combine(fixtures, "proxy.test.zone"), zoneFile);
            // Even with name compression, the large AAAA RRset exceeds 1232 octets.
            foreach (var (name, count) in new[] { ("small", 9), ("medium", 24), ("large", 80) })
                await File.AppendAllLinesAsync(zoneFile, Enumerable.Range(1, count)
                    .Select(i => $"{name} IN AAAA 2001:db8::{i:x}"));

            // Ask the OS for a free, unprivileged TCP port; the proxy also binds UDP on it.
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                _port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }

            var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";
            var start = StartInfo(host,
            [
                "exec", "--runtimeconfig",
                Path.Combine(AppContext.BaseDirectory, "proxyProject.Tests.runtimeconfig.json"),
                "--depsfile", Path.Combine(AppContext.BaseDirectory, "proxyProject.Tests.deps.json"),
                typeof(Program).Assembly.Location,
                "-u", "http://127.0.0.1:1/dns-query", "-a", "127.0.0.1", "-p", _port.ToString(),
                "-w", "1", "-z", zoneFile,
                "-z", Path.Combine(fixtures, "sub.proxy.test.zone"),
                "-b", Path.Combine(fixtures, "blocked.txt")
            ]);
            start.WorkingDirectory = _directory;
            _proxy = Process.Start(start) ?? throw new InvalidOperationException("Could not start the proxy.");
            _stdout = _proxy.StandardOutput.ReadToEndAsync();
            _stderr = _proxy.StandardError.ReadToEndAsync();

            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(10))
            {
                if (_proxy.HasExited)
                    throw new InvalidOperationException(
                        $"Proxy exited with code {_proxy.ExitCode}.\n{await _stderr}\n{await _stdout}");

                var result = await Run("dig", DigArguments("www.proxy.test", "A", []));
                if (result.ExitCode == 0 && result.Output.Contains("status: NOERROR,"))
                    return;
                await Task.Delay(100);
            }
            throw new TimeoutException("Proxy did not answer dig within 10 seconds.");
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public async Task<string> Dig(string name, string type, params string[] options)
    {
        var result = await Run("dig", DigArguments(name, type, options));
        Assert.True(result.ExitCode == 0,
            $"dig {name} {type} exited with code {result.ExitCode}.\n{result.Output}");
        return result.Output;
    }

    private string[] DigArguments(string name, string type, string[] options) =>
    [
        "@127.0.0.1", "-p", _port.ToString(), name, "-t", type,
        "+notcp", "+ignore", "+time=1", "+tries=1", "+nosearch", "+nocookie",
        "+edns=0", "+noall", "+comments", "+answer", "+authority", .. options
    ];

    private static ProcessStartInfo StartInfo(string executable, string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        start.Environment["LC_ALL"] = "C";
        return start;
    }

    private static async Task<(int ExitCode, string Output)> Run(string executable, string[] arguments)
    {
        using var process = Process.Start(StartInfo(executable, arguments))
            ?? throw new InvalidOperationException($"Could not start {executable}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"{executable} timed out.\n{await stdout}\n{await stderr}");
        }
        return (process.ExitCode, await stdout + await stderr);
    }

    public async Task DisposeAsync()
    {
        if (_proxy is not null)
        {
            if (!_proxy.HasExited)
                _proxy.Kill(entireProcessTree: true);
            await _proxy.WaitForExitAsync();
            await Task.WhenAll(_stdout!, _stderr!);
            _proxy.Dispose();
            _proxy = null;
        }
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
