using System.Net.Sockets;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Socketer;

public interface ISocketProduct
{
    public void SetupSocket(string? address, int port);
    
    public Task StartReceive(Socket socket, List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, string upstream,
        CancellationToken cancellationToken = default);

    // public Task SendToUpstream(string upstream, CancellationToken cancellationToken = default);

    public Socket GetSocket();
}