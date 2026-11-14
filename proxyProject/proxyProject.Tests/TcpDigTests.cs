namespace proxyProject.Tests;

// Run the complete DNS behavior suite through dig using TCP connections.
public class TcpDigTests : DigTransportTests, IClassFixture<DigProxyFixture>
{
    public TcpDigTests(DigProxyFixture proxy) : base(proxy, tcp: true) { }
}
