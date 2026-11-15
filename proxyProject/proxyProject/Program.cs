using System.CommandLine;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using proxyProject.Tools.Blocker;
using proxyProject.Tools.CommandSetter;
using proxyProject.Tools.Zone;
using proxyProject.Socketer;
using proxyProject.Tools.Zone.Records;

namespace proxyProject;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var shutdown = new CancellationTokenSource();
        
        void HandleShutdown(PosixSignalContext context)
        {
            context.Cancel = true; // Suppress immediate termination.
            shutdown.Cancel();
        }
        
        using var termSignalRegistration =
            PosixSignalRegistration.Create(
                PosixSignal.SIGTERM,
                HandleShutdown);
        
        using var intSignalRegistration =
            PosixSignalRegistration.Create(
                PosixSignal.SIGINT,
                HandleShutdown);
        
        RootCommand rootCommand = new RootCommand("Filtering DNS-to-DoH Proxy");
        CommandSetter setter = new CommandSetter(rootCommand);
        
        var upstreamOption =
            setter.SetCommand<string>("-u", "URL of the upstream", ArgumentArity.ExactlyOne, true);
        var portOption =
            setter.SetCommand<int>("-p", "UDP and TCP port", ArgumentArity.ExactlyOne, 53);
        var addressOption =
            setter.SetCommand<string>("-a", "literal IPv4 or IPv6 address ", ArgumentArity.ExactlyOne);
        var zoneFileOption =
            setter.SetCommand<string[]>("-z", "Zone file",  ArgumentArity.OneOrMore);
        var blockListFileOption =
            setter.SetCommand<string[]>("-b", "Block list",  ArgumentArity.OneOrMore);
        var timeoutOption =
            setter.SetCommand<int>("-w", "Upstream timeout in whole seconds", ArgumentArity.ExactlyOne, defaultValue: 3);
        var insecureOption =
            setter.SetCommand<bool>("--insecure", "disable TLS certificate and hostname verification", ArgumentArity.Zero);
        
        if (Array.Exists(args, a => a.Equals("-h")))
        {
            await rootCommand.Parse("--help").InvokeAsync();
            return 0;
        }
        if (Array.Exists(args, a => a.Equals("--help")))
        {
            await rootCommand.Parse("--help").InvokeAsync();
            return 0;
        }
        
        // parsed values
        var parseResult = rootCommand.Parse(args);
        if (parseResult.Errors.Count > 0)
        {
            // EX_USAGE 64
            Console.Error.WriteLine("Entered invalid or missing command. Try --help for more.");
            return 64;
        }
        var zonelistFiles = parseResult.GetValue(zoneFileOption);
        var blocklistFiles = parseResult.GetValue(blockListFileOption);
        var address = parseResult.GetValue(addressOption);
        var port = parseResult.GetValue(portOption);
        var upstream = parseResult.GetValue(upstreamOption);
        var timeout = parseResult.GetValue(timeoutOption);
        var insecure = parseResult.GetValue(insecureOption);

        if (!Uri.TryCreate(upstream, UriKind.Absolute, out var upstreamUrl))
        {
            // EX_USAGE 64
            Console.Error.WriteLine("Invalid URL entered, should be http(s). Try --help for more.");
            return 64;
        }
        
        // remove duplicit values from zone and block
        if (zonelistFiles is not null)
            zonelistFiles = zonelistFiles.Distinct().ToArray();
        if (blocklistFiles is not null)
            blocklistFiles = blocklistFiles.Distinct().ToArray();
        
        // block files save
        var blockedDomains = new List<LinkedList<string>>();
        if (blocklistFiles is not null)
        {
            var blockerRepository = new BlockerRepository();

            foreach (var blocklistFile in blocklistFiles)
            {
                var domains = blockerRepository.SaveFile(blocklistFile);
                blockedDomains.Add(domains);
            }
        }
        
        // zone files save
        ZoneRepository zoneRepository = new ZoneRepository();
        List<ZoneFileArguments> zoneArgumentsArray = [];
        foreach (var zonelistFile in zonelistFiles!)
        {
            zoneArgumentsArray.Add(zoneRepository.SaveFile(zonelistFile!));
        }
        TcpSocketFactory tcpFactoryFactory = new TcpSocketFactory(insecure, timeout);
        UdpSocketFactory udpFactoryFactory = new UdpSocketFactory(insecure, timeout);
        
        ISocketProduct tcpProduct;
        ISocketProduct udpProduct;
        try
        {
            tcpProduct = tcpFactoryFactory.CreateSocket(address, port);
            udpProduct = udpFactoryFactory.CreateSocket(address, port);
        }
        catch (SocketException)
        {
            return 69;
        }
        
        Task tcpTask = tcpProduct.StartReceive(blockedDomains, zoneArgumentsArray, upstreamUrl, shutdown.Token);
        Task udpTask = udpProduct.StartReceive(blockedDomains, zoneArgumentsArray, upstreamUrl, shutdown.Token);

        try
        {
            await Task.WhenAll(tcpTask, udpTask);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            
        }
        
        return 0;
    }
}