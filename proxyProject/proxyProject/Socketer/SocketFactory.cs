namespace proxyProject.Socketer;

public abstract class SocketFactory
{
    public abstract ISocketProduct CreateSocket();
}

public class UdpSocketFactory : SocketFactory
{
    private readonly bool _insecure;
    
    public UdpSocketFactory(bool insecure)
    {
        _insecure = insecure;
    }
    
    public override ISocketProduct CreateSocket()
    {
        return new UdpSocketProduct(_insecure);
    }
}

public class TcpSocketFactory : SocketFactory
{
    private readonly bool _insecure;
    public TcpSocketFactory(bool insecure)
    {
        _insecure = insecure;
    }
    public override ISocketProduct CreateSocket()
    {
        return new TcpSocketProduct(_insecure);
    }
}