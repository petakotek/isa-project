using System.Net.Sockets;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Socketer;

public interface ISocketProduct
{
    
    public Task StartReceive(List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, Uri upstream,
        CancellationToken cancellationToken = default);

    // public Task SendToUpstream(string upstream, CancellationToken cancellationToken = default);

    public Socket GetSocket();
}