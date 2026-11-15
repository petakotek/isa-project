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
        List<ZoneFileArguments>? zoneArguments, Uri upstream, CancellationToken cancellationToken)
    {
        using (_socket)
        {
            byte[] buffer = new byte[65536];
            var sender = SetupSender();
            var activeRequests = new List<Task>();
            LogStartReceiving(); // intro listening message log

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var result = await _socket.ReceiveFromAsync(buffer.AsMemory(), sender, cancellationToken);
                    byte[] data = buffer[..result.ReceivedBytes];

                    activeRequests.RemoveAll(task => task.IsCompletedSuccessfully);

                    activeRequests.Add(ParseClientRequestAsync(
                        blockedDomains, zoneArguments, upstream,
                        cancellationToken, result, data));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                
            }

            await Task.WhenAll(activeRequests);
        }
    }

    private async Task ParseClientRequestAsync(List<LinkedList<string>>? blockedDomains, List<ZoneFileArguments>? zoneArguments, Uri upstream,
        CancellationToken cancellationToken, SocketReceiveFromResult result, byte[] data)
    {
        string verdict = nameof(Verdicts.local);
        var query = Message.CheckMessage(result.RemoteEndPoint, data);
        if (query is null)
        {
            _logger.LogMessage(result.RemoteEndPoint, "-", -1, nameof(Verdicts.dropped), "-");
            return;
        }
            

        byte[] response = [];
        if (query.ErrorNumber != 0) // an error occurs
        {
            response = _tools.ParseResponse(query);
            if (response.Length >= 12)
            {
                _logger.LogMessage(result.RemoteEndPoint, "-", -1, nameof(Verdicts.invalid), "NOTIMP");
                await SendToClientAsync(result, cancellationToken, response, query);
            }
            return;
        }
        
        if (zoneArguments is not null)
        {
            verdict = nameof(Verdicts.local);
            response = _tools.CheckLoadedZones(result.RemoteEndPoint, query, zoneArguments);
        }
        if (blockedDomains is not null)
        {
            if (response.Length < 12)
            {
                verdict = nameof(Verdicts.blocked);
                response = _tools.CheckBlockedDomains(result.RemoteEndPoint, query, blockedDomains);
            }
        }

        if (response.Length >= 12)
        {
            int rcode = response[3] & 0x0F;
            _logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype, verdict, rcode.ToString());
            await SendToClientAsync(result, cancellationToken, response, query);
            return;
        }
        
        var deadlineToken = new CancellationTokenSource(TimeSpan.FromSeconds(_timeout));
        var upstreamCancellationToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadlineToken.Token);
        try
        {
           var upstreamData = await GetUpstreamDataAsync(upstream, query, result, upstreamCancellationToken.Token);
           if (upstreamData.Length < 12)
           {
               return;
           }
           int rcode = upstreamData[3] & 0x0F;
           _logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype, nameof(Verdicts.forwarded), rcode.ToString());
           await SendToClientAsync(result, cancellationToken, upstreamData, query);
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
        CancellationToken cancellationToken, byte[] response, QueryRecord query)
    {
        int limit = 512;
        var isOpt = query.GenerateOpt
            ? query.AdditionalRecords?.FirstOrDefault(record => record.Type == 41 && record.Name == ".")
            : null;
        
        if (isOpt is not null)
        {
            limit = Math.Clamp((int)isOpt.RecordClass, 512, 1232);
        }

        if (response.Length > limit)
        {
            byte[] question = query.QuestionRecord!.QuestionData!;
            byte[] optRR = [];
            if (isOpt is not null)
            {
                optRR = _tools.CreateOptRecord();
            }

            byte[] truncatedResponse = new byte[12 + question.Length + optRR.Length];
            response.AsSpan(0, 12).CopyTo(truncatedResponse);
            truncatedResponse[2] |= 0x02; // TC setup
            
            BinaryPrimitives.WriteUInt16BigEndian(truncatedResponse.AsSpan(4, 2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(truncatedResponse.AsSpan(6, 2), 0);
            BinaryPrimitives.WriteUInt16BigEndian(truncatedResponse.AsSpan(8, 2), 0);
            if (isOpt is not null)
            {
                BinaryPrimitives.WriteUInt16BigEndian(truncatedResponse.AsSpan(10, 2), 1);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(truncatedResponse.AsSpan(10, 2), 0);
            }
            question.CopyTo(truncatedResponse, 12);
            optRR.CopyTo(truncatedResponse, 12 + question.Length);
            response = truncatedResponse;
        }
        
        await _socket.SendToAsync(
            response.AsMemory(),
            SocketFlags.None,
            result.RemoteEndPoint,
            cancellationToken);
    }
    
    private async Task<byte[]> GetUpstreamDataAsync(Uri upstream, QueryRecord query, SocketReceiveFromResult result,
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
                return [];
            }
            
            dnsPacket = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (!_tools.CheckQueryName(dnsPacket, query.QuestionRecord!.QuestionNameData!))
            {
                await SendServFail(query, result);
                return [];
            }
            if (dnsPacket.Length >= 12)
            {
                BinaryPrimitives.WriteUInt16BigEndian(dnsPacket.AsSpan(0, 2), query.HeaderRecord!.HeaderId);
            }
            else
            {
                await SendServFail(query, result);
                return [];
            }
        }
        catch (Exception)
        {
            await SendServFail(query, result);
            return [];
        }

        return dnsPacket;
    }
    
    private async Task SendServFail(QueryRecord query, SocketReceiveFromResult result)
    {
        byte[] errorResponse = _tools.GenerateErrorResponse(RCodes.SERVFAIL, query);
        await SendToClientAsync(result, CancellationToken.None, errorResponse, query);
        _logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord!.Qname, query.QuestionRecord.Qtype,
            nameof(Verdicts.forwarded), "SERVFAIL");
    }
    
    public Socket GetSocket()
    {
        return _socket;
    }
}
