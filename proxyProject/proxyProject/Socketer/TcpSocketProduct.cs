using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using proxyProject.Debug;
using proxyProject.Enums;
using proxyProject.Tools.Zone.Records;

namespace proxyProject.Socketer;

public class TcpSocketProduct : ISocketProduct
{
    private readonly Socket _socket;
    private readonly Logger _logger;
    private readonly HttpClient _httpClient;
    private readonly CommunicationTools _tools;
    private readonly int _timeout;

    public TcpSocketProduct(bool insecure, Socket socket, int timeout)
    {
        _socket = socket;
        _logger = new Logger();
        _tools = new CommunicationTools();
        _httpClient = _tools.CreateUpstreamClient(insecure);
        _timeout = timeout;
    }

    public async Task StartReceive(List<LinkedList<string>>? blockedDomains,
        List<ZoneFileArguments>? zoneArguments, Uri upstream,
        CancellationToken cancellationToken)
    {
        using (_socket)
        {
            _socket.Listen();
            LogStartReceiving();
            var activeClients = new List<Task>();
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    Socket client = await _socket.AcceptAsync(cancellationToken);
                    activeClients.RemoveAll(task => task.IsCompletedSuccessfully);

                    activeClients.Add(HandleClientAsync(
                        client, blockedDomains, zoneArguments,
                        upstream, cancellationToken));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                
            }
            await Task.WhenAll(activeClients);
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
    
    private async Task HandleClientAsync(Socket client, List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, Uri upstream, CancellationToken cancellationToken)
    {
        using (client)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    int offset = 0;
                    byte[] prefix = new byte[2];
                    int received = await client.ReceiveAsync(prefix.AsMemory(), SocketFlags.None, cancellationToken);
                    if (received == 0)
                    {
                        return; // Client disconnected
                    }

                    ushort length = BinaryPrimitives.ReadUInt16BigEndian(prefix);
                    if (length < 12)
                    {
                        _logger.LogMessage(client.RemoteEndPoint!, "-", -1, "dropped", "-");
                        return; // not even header
                    }

                    byte[] data = new byte[length];

                    while (offset < data.Length)
                    {
                        received = await client.ReceiveAsync(data.AsMemory(offset), SocketFlags.None,
                            cancellationToken);
                        if (received == 0)
                        {
                            return; // Client disconnected
                        }

                        offset += received;
                    }

                    await ParseClientRequestAsync(blockedDomains,
                        zoneArguments,
                        upstream,
                        cancellationToken,
                        client,
                        data);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                
            }
            catch (SocketException)
            {

            }
            catch (IOException)
            {
                
            }
        }
    }

    private async Task ParseClientRequestAsync(List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, Uri upstream,
        CancellationToken cancellationToken, Socket client, byte[] data)
    {
        EndPoint remote = client.RemoteEndPoint!;
        var query = Message.CheckMessage(remote, data);
        if (query is null)
        {
            _logger.LogMessage(client.RemoteEndPoint!, "-", -1, nameof(Verdicts.dropped), "-");
            return;
        }

        byte[] response = [];
        if (query.ErrorNumber != 0) // an error occurs
        {
            response = _tools.ParseResponse(query);
            if (response.Length >= 12)
            {
                _logger.LogMessage(client.RemoteEndPoint!, "-", -1, nameof(Verdicts.invalid), "NOTIMP");
                await SendToClientAsync(client, cancellationToken, response);
            }
            return;
        }

        string verdict = "local";
        if (zoneArguments is not null)
        {
            verdict = nameof(Verdicts.local);
            response = _tools.CheckLoadedZones(remote, query, zoneArguments);
        }
        if (blockedDomains is not null)
        {
            if (response.Length < 12)
            {
                verdict = nameof(Verdicts.blocked);
                response = _tools.CheckBlockedDomains(remote, query, blockedDomains);
            }
        }
        

        if (response.Length >= 12)
        {
            int rcode = response[3] & 0x0F;
            _logger.LogMessage(client.RemoteEndPoint!, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype, verdict, rcode.ToString());
            await SendToClientAsync(client, cancellationToken, response);
            return;
        }
        
        using var deadlineToken = new CancellationTokenSource(TimeSpan.FromSeconds(_timeout));
        using var upstreamCancellationToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadlineToken.Token);
        try
        {
            var upstreamData = await GetUpstreamDataAsync(upstream, query, client, upstreamCancellationToken.Token);
            if (upstreamData.Length < 12)
            {
                return;
            }

            var rcode = upstreamData[3] & 0x0F;
            _logger.LogMessage(client.RemoteEndPoint!, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype, nameof(Verdicts.forwarded), rcode.ToString());
            await SendToClientAsync(client, cancellationToken, upstreamData);
        }
        catch (OperationCanceledException) when (upstreamCancellationToken.IsCancellationRequested)
        {
            await SendServFail(query, client);
        }
    }

    private async Task SendToClientAsync(Socket client,
        CancellationToken cancellationToken, byte[] response)
    {
        byte[] frame = new byte[response.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(0, 2), (ushort)response.Length);
        response.CopyTo(frame, 2);
        int offset = 0;
        while (offset < frame.Length)
        {
            int sent = await client.SendAsync(
                frame.AsMemory(offset),
                SocketFlags.None,
                cancellationToken);
            if (sent == 0)
            {
                throw new IOException();
            }

            offset += sent;
        }
    }
    
     private async Task<byte[]> GetUpstreamDataAsync(Uri upstream, QueryRecord query, Socket client,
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
                await SendServFail(query, client);
                return [];
            }
            
            dnsPacket = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (!_tools.CheckQueryName(dnsPacket, query.QuestionRecord!.QuestionNameData!))
            {
                await SendServFail(query, client);
                return [];
            }
            if (dnsPacket.Length >= 12)
            {
                BinaryPrimitives.WriteUInt16BigEndian(dnsPacket.AsSpan(0, 2), query.HeaderRecord!.HeaderId);
            }
            else
            {
                await SendServFail(query, client);
                return [];
            }
        }
        catch (Exception)
        {
            await SendServFail(query, client);
            return [];
        }

        return dnsPacket;
    }
    
    private async Task SendServFail(QueryRecord query, Socket client)
    {
        byte[] errorResponse = _tools.GenerateErrorResponse(RCodes.SERVFAIL, query);
        await SendToClientAsync(client, CancellationToken.None, errorResponse);
        _logger.LogMessage(client.RemoteEndPoint!, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype,
            nameof(Verdicts.forwarded), "SERVFAIL");
    }
    
    public Socket GetSocket()
    {
        return _socket!;
    }
}