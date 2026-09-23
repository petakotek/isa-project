using System.CommandLine;

namespace proxyProject;

public static class Program
{
    public static int Main(string[] args)
    {
        RootCommand rootCommand = new RootCommand("Filtering DNS-to-DoH Proxy");
        CommandSetter setter = new CommandSetter(rootCommand);
        
        setter.SetCommand<string>(shortcut: "-u", description: "URL of the upstream", arity: ArgumentArity.ExactlyOne);
        setter.SetCommand<int>("-p", "UDP and TCP port", ArgumentArity.ExactlyOne, 53);
        // TODO: Default: all local addresses.
        setter.SetCommand<string>("-a", "literal IPv4 or IPv6 address ", ArgumentArity.ExactlyOne);
        //TODO: filename entered as string, check if file exists
        setter.SetCommand<string>("-z", "Zone file",  ArgumentArity.OneOrMore);
        setter.SetCommand<string>("-b", "Block list",  ArgumentArity.OneOrMore);
        setter.SetCommand<string>("-w", "Upstream timeout in whole seconds", ArgumentArity.ExactlyOne);
        setter.SetCommand<bool>("--insecure", "disable TLS certificate and hostname verification", ArgumentArity.Zero);

        rootCommand.Parse(args).InvokeAsync();
        return 0;
    }
}