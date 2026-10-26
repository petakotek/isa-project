using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using proxyProject.Debug;
using proxyProject.Enums;
using proxyProject.Tools.Zone;

namespace proxyProject.Socketer;

public class UdpSocketProduct : ISocketProduct
{
    private Socket? _socket;
    private Logger logger = new Logger();
    public void SetupSocket(string? address, int port)
    {
        bool dualStack = false;
        IPAddress bindAddress;
        if (address is null)
        {
            dualStack = true;
            bindAddress = IPAddress.IPv6Any;
        }
        else
        {
            bindAddress = IPAddress.Parse(address);
        }

        AddressFamily family = bindAddress.AddressFamily;
        var endPoint = new IPEndPoint(bindAddress, port);
        
        Socket udpSocket = new Socket(family, SocketType.Dgram, ProtocolType.Udp);
        if (family == AddressFamily.InterNetworkV6)
        {
            udpSocket.DualMode = dualStack;
        }
        try
        {
            udpSocket.Bind(endPoint);
        }
        catch
        {
            udpSocket.Dispose();
            throw;
        }

        _socket = udpSocket;
    }

    public async Task StartReceive(Socket socket, List<LinkedList<string>>? blockedDomains,
        List<ZoneFileArguments>? zoneArguments, CancellationToken cancellationToken = default)
    {
        using (socket)
        {
            EndPoint sender;
            if (socket.AddressFamily == AddressFamily.InterNetwork)
            {
                sender = new IPEndPoint(IPAddress.Any, 0);
            }
            else
            {
                sender = new IPEndPoint(IPAddress.IPv6Any, 0);
            }

            byte[] buffer = new byte[65536];
            
            var local = (IPEndPoint)socket.LocalEndPoint!;

            if (socket.AddressFamily == AddressFamily.InterNetworkV6 && socket.DualMode)
            {
                await Console.Error.WriteLineAsync($"Listening on 0.0.0.0:{local.Port}");
                await Console.Error.WriteLineAsync($"Listening on {local}");
            }
            else
            {
                await Console.Error.WriteLineAsync($"Listening on {local}");
            }
            
            while (true)
            {
                try
                {
                    var result = await socket.ReceiveFromAsync(buffer.AsMemory(), sender, cancellationToken);
                    var query = Message.CheckMessage(result.RemoteEndPoint, result, buffer[..result.ReceivedBytes]);
                    if (query is null)
                        continue;

                    if (query.ErrorNumber != 0)
                    {
                        await ParseResponse(socket, cancellationToken, query, result);
                        continue;
                    }

                    if (blockedDomains is not null)
                    {
                        await CheckBlockedDomains(socket, result, query, blockedDomains, cancellationToken);
                        continue;
                    }

                    if (zoneArguments is not null)
                    {
                        continue;
                    }
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.ToString());
                    throw; // Expose the failure instead of hiding it.
                }
            }
        }
    }

    private async Task ParseResponse(Socket socket, CancellationToken cancellationToken, QueryRecord query,
        SocketReceiveFromResult result)
    {
        byte[] response = [];
        switch (query.ErrorNumber)
        {
            case RCodes.NOTIMP: // NOTIMP
                response = GenerateErrorResponse(RCodes.NOTIMP, query);
                break;
            case RCodes.FORMERR: // FORMERR
                response = GenerateErrorResponse(RCodes.FORMERR, query);
                break;
            case RCodes.REFUSED: // REFUSED
                response = GenerateErrorResponse(RCodes.REFUSED, query);
                break;
        }
        
        await socket.SendToAsync(
            response.AsMemory(),
            SocketFlags.None,
            result.RemoteEndPoint,
            cancellationToken);
        
    }

    private byte[] GenerateErrorResponse(RCodes error, QueryRecord query)
    {
        // invalid and NOTIMP v 3
        byte[] header = new byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0, 2), query.HeaderRecord!.HeaderId);
        int rcode = (int)error;
        
        int qr = 1;
        int opcode = query.HeaderRecord.OpCode;
        int rd = query.HeaderRecord.RdFlag;
        int cd = query.HeaderRecord.CdFlag;
        int ra = 1;
        int ad = 0, z = 0;
        ushort flags = (ushort)(
            (qr << 15)      | // set QR to 1
            (opcode << 11)  | // set opcode
            (rd << 8)       |
            (ra << 7)       |
            (z << 6)        |
            (ad << 5)       |
            (cd << 4)       |
            rcode
        );
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2, 2), flags);
        if (query.QuestionRecord is null) // if there is no question parsed, QDcount muset be zero
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), 0);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4, 2), query.HeaderRecord.QdCount);
        }

        byte[] optRecord = [];
        if (query.GenerateOpt)
        {
            BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10, 2), query.HeaderRecord.ArCount);
            optRecord = CreateOptRecord();
        }
        
        if (query.QuestionRecord is not null)
        {
            var concat = header.Concat(query.QuestionRecord.QuestionData!);
            return concat.Concat(optRecord).ToArray();
        }

        return header;
    }

    private async Task CheckBlockedDomains(Socket socket, SocketReceiveFromResult result, QueryRecord query,
        List<LinkedList<string>> blockedDomains,
        CancellationToken cancellationToken)
    {
        string domain = query.QuestionRecord!.Qname.TrimEnd('.');

        foreach (var blockedDomainList in blockedDomains)
        {
            foreach (var entry in blockedDomainList)
            {
                string blockedDomain = entry.Trim().TrimEnd('.');

                if (blockedDomain.Length == 0)
                    continue;

                bool matches =
                    domain.Equals(
                        blockedDomain,
                        StringComparison.OrdinalIgnoreCase)
                    ||
                    domain.EndsWith(
                        "." + blockedDomain,
                        StringComparison.OrdinalIgnoreCase);

                if (!matches)
                    continue;

                logger.LogMessage(result.RemoteEndPoint, query.QuestionRecord.Qname, query.QuestionRecord.Qtype,
                    nameof(Verdicts.blocked), "NXDOMAIN");

                byte[] response =
                    GenerateErrorResponse(RCodes.NXDOMAIN, query);

                await socket.SendToAsync(
                    response.AsMemory(),
                    SocketFlags.None,
                    result.RemoteEndPoint,
                    cancellationToken);

                return; // Blocked and response sent.
            }
        }
    }
    
    private static byte[] CreateOptRecord(ushort udpPayloadSize = 1232)
    {
        byte[] opt = new byte[11];
        BinaryPrimitives.WriteUInt16BigEndian(opt.AsSpan(1, 2), 41);
        BinaryPrimitives.WriteUInt16BigEndian(opt.AsSpan(3, 2), udpPayloadSize);
        return opt;
    }

    public async Task SendToUpstream(string upstream, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Socket GetSocket()
    {
        return _socket!;
    }
}