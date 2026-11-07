using System.Net;
using System.Net.Sockets;

namespace proxyProject.Socketer;

public abstract class SocketFactory
{
    protected readonly bool _insecure;
    protected readonly int _timeout;
    protected SocketFactory(bool insecure, int timeout)
    {
        _timeout = timeout;
        _insecure = insecure;
    }
    public abstract ISocketProduct CreateSocket(string? address, int port);
}

public class UdpSocketFactory : SocketFactory
{
    public UdpSocketFactory(bool insecure, int timeout) : base(insecure, timeout)
    {
    }
    
    public override ISocketProduct CreateSocket(string? address, int port)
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
        
        return new UdpSocketProduct(_insecure, udpSocket, _timeout);
    }
}

public class TcpSocketFactory : SocketFactory
{
    public TcpSocketFactory(bool insecure, int timeout) : base(insecure, timeout)
    {
    }
    public override ISocketProduct CreateSocket(string? address, int port)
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

        Socket tcpSocket = new Socket(family, SocketType.Stream, ProtocolType.Tcp);
        if (family == AddressFamily.InterNetworkV6)
        {
            tcpSocket.DualMode = dualStack;
        }

        try
        {
            tcpSocket.Bind(endPoint);
        }
        catch
        {
            tcpSocket.Dispose();
            throw;
        }
        return new TcpSocketProduct(_insecure, tcpSocket, _timeout);
    }
}