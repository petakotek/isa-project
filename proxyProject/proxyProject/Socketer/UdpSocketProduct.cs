using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using proxyProject.Debug;
using proxyProject.Enums;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Socketer;

public class UdpSocketProduct : ISocketProduct
{
    private readonly Socket _socket;
    private readonly Logger _logger;
    private readonly HttpClient _httpClient;
    private readonly CommunicationTools _tools;
    private readonly int _timeout;
    
    
    public UdpSocketProduct(bool insecure, Socket socket, int timeout)
    {
        _socket = socket;
        _logger = new Logger();
        _tools = new CommunicationTools();
        _httpClient = _tools.CreateUpstreamClient(insecure);
        _timeout = timeout;
    }

    public async Task StartReceive(List<LinkedList<string>>? blockedDomains,
        List<ZoneFileArguments>? zoneArguments, Uri upstream, CancellationToken cancellationToken = default)
    {
        using (_socket)
        {
            byte[] buffer = new byte[65536];
            var sender = SetupSender();

            LogStartReceiving(); // intro listening message log
            
            while (true)
            {
                var result = await _socket.ReceiveFromAsync(buffer.AsMemory(), sender, cancellationToken);
                byte[] data = buffer[..result.ReceivedBytes];
            
                _ = Task.Run(async () =>
                {
                    await ParseClientRequest(blockedDomains, zoneArguments, upstream, cancellationToken, result, data);
                }, cancellationToken);
            }
        }
    }

    private async Task ParseClientRequest(List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, Uri upstream,
        CancellationToken cancellationToken, SocketReceiveFromResult result, byte[] data)
    {
        var query = Message.CheckMessage(result.RemoteEndPoint, data);
        if (query is null)
            return;

        byte[] response = [];
        if (query.ErrorNumber != 0) // an error occurs
        {
            response = _tools.ParseResponse(query);
            if (response.Length >= 12)
            {
                await SendToClientAsync(result, cancellationToken, response);
            }
            return;
        }
                    
        if (blockedDomains is not null)
        {
            response = _tools.CheckBlockedDomains(result.RemoteEndPoint, query, blockedDomains);
        }
        if (zoneArguments is not null)
        {
            var current = response;
            response = _tools.CheckLoadedZones(result.RemoteEndPoint, query, zoneArguments);
            if (response.Length < 12)
            {
                response = current;
            }
        }

        if (response.Length >= 12)
        {
            await SendToClientAsync(result, cancellationToken, response);
            return;
        }
        
        var deadlineToken = new CancellationTokenSource(TimeSpan.FromSeconds(_timeout));
        var upstreamCancellationToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadlineToken.Token);
        try
        {
            await SendToUpstream(upstream, query, result, upstreamCancellationToken.Token);
        }
        catch (OperationCanceledException) when (upstreamCancellationToken.IsCancellationRequested)
        {
            await SendServFail(query, result);
        }
    }

    private void LogStartReceiving()
    {
        var local = (IPEndPoint)_socket.LocalEndPoint!;

        if (_socket.AddressFamily == AddressFamily.InterNetworkV6 && _socket.DualMode)
        {
            Console.Error.WriteLineAsync($"listening on 0.0.0.0:{local.Port}");
            Console.Error.WriteLineAsync($"listening on {local}");
        }
        else
        {
            Console.Error.WriteLineAsync($"listening on {local}");
        }
    }

    private EndPoint SetupSender()
    {
        EndPoint sender;
        if (_socket.AddressFamily == AddressFamily.InterNetwork)
        {
            sender = new IPEndPoint(IPAddress.Any, 0);
        }
        else
        {
            sender = new IPEndPoint(IPAddress.IPv6Any, 0);
        }

        return sender;
    }
    
    public async Task SendToClientAsync(SocketReceiveFromResult result,
        CancellationToken cancellationToken, byte[] response)
    {
        await _socket.SendToAsync(
            response.AsMemory(),
            SocketFlags.None,
            result.RemoteEndPoint,
            cancellationToken);
    }
    
    private async Task SendToUpstream(Uri upstream, QueryRecord query, SocketReceiveFromResult result,
        CancellationToken cancellationToken)
    {
        if (_httpClient.BaseAddress is null)
        {
            _httpClient.BaseAddress = upstream;
        }
        
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, upstream);
        
        byte[] r = _tools.BuildRequest(query);
        request.Content = new ByteArrayContent(r);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/dns-message");
        byte[] dnsPacket;
        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                await SendServFail(query, result);
                return;
            }
            
            dnsPacket = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            int rcodeResponse = dnsPacket[3] & 0b1111;
            if (!_tools.CheckQueryName(dnsPacket, query.QuestionRecord!.QuestionNameData!))
            {
                await SendServFail(query, result);
                return;
            }
            if (dnsPacket.Length >= 12)
            {
                _logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype,
                    nameof(Verdicts.forwarded), rcodeResponse.ToString());
            
                BinaryPrimitives.WriteUInt16BigEndian(dnsPacket.AsSpan(0, 2), query.HeaderRecord!.HeaderId);
            }
            else
            {
                await SendServFail(query, result);
                return;
            }
        }
        catch (Exception)
        {
            await SendServFail(query, result);
            return;
        }
        
        await SendToClientAsync(result, cancellationToken, dnsPacket);
    }
    
    private async Task SendServFail(QueryRecord query, SocketReceiveFromResult result)
    {
        byte[] errorResponse = _tools.GenerateErrorResponse(RCodes.SERVFAIL, query);
        await SendToClientAsync(result, CancellationToken.None, errorResponse);
        _logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype,
            nameof(Verdicts.forwarded), "SERVFAIL");
    }
    
    public Socket GetSocket()
    {
        return _socket;
    }
}