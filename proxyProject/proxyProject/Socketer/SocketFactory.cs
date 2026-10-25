namespace proxyProject.Socketer;

public abstract class SocketFactory
{
    public abstract ISocketProduct CreateSocket();
}

public class UdpSocketFactory : SocketFactory
{
    public override ISocketProduct CreateSocket()
    {
        return new UdpSocketProduct();
    }
}

public class TcpSocketFactory : SocketFactory
{
    public override ISocketProduct CreateSocket()
    {
        return new TcpSocketProduct();
    }
}