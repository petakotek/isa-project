using System.CommandLine;
using proxyProject.Tools.Blocker;

namespace proxyProject;

public static class Program
{
    public static int Main(string[] args)
    {
        RootCommand rootCommand = new RootCommand("Filtering DNS-to-DoH Proxy");
        CommandSetter setter = new CommandSetter(rootCommand);
        
        var upstreamOption = setter.SetCommand<string>("-u", "URL of the upstream", ArgumentArity.ExactlyOne);
        var portOption = setter.SetCommand<int>("-p", "UDP and TCP port", ArgumentArity.ExactlyOne, 53);
        // TODO: Default: all local addresses.
        var addressOption = setter.SetCommand<string>("-a", "literal IPv4 or IPv6 address ", ArgumentArity.ExactlyOne);
        //TODO: filename entered as string, check if file exists
        var zoneFileOption = setter.SetCommand<string>("-z", "Zone file",  ArgumentArity.OneOrMore);
        var blockListFileOption = setter.SetCommand<string>("-b", "Block list",  ArgumentArity.OneOrMore);
        var timeoutOption = setter.SetCommand<string>("-w", "Upstream timeout in whole seconds", ArgumentArity.ExactlyOne);
        var insecureOption = setter.SetCommand<bool>("--insecure", "disable TLS certificate and hostname verification", ArgumentArity.Zero);

        var parseResult = rootCommand.Parse(args);
        // var blocklistFile = parseResult.GetValue(blockListFileOption)!;
        
        rootCommand.Parse(args).InvokeAsync();
        return 0;
    }
}