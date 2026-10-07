using System.Runtime.CompilerServices;
using proxyProject.Tools.Blocker;

namespace proxyProject.Tests;

public class BlockerTests
{
    [Fact]
    public void Test_ReferenceFile()
    {
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("ads.example.com", list);
        list = blocker.CheckFileDomains("0.0.0.0 tracker.example.net. telemetry.example.net.", list);
        Assert.Contains("ads.example.com", list);
        Assert.Contains("tracker.example.net", list);
        Assert.Contains("telemetry.example.net", list);
        Assert.DoesNotContain("0.0.0.0", list);
    }

    [Fact]
    public void Test_IPAddress_Should_Ignore()
    {
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("198.51.100.42 2001:0db8:85a3:0000:0000:8a2e:0370:7334", list);
        list = blocker.CheckFileDomains("seznam.cz iva.seznam.cz 203.0.113.195", list);
        Assert.Contains("seznam.cz", list);
        Assert.Contains("iva.seznam.cz", list);
    }
    
    [Fact]
    public void Test_Dot_At_The_End_Should_Trim()
    {
        Blocker blocker = new Blocker();
        var list = new LinkedList<string>();
        
        list = blocker.CheckFileDomains("# advertising", list);
        list = blocker.CheckFileDomains("198.51.100.42. 2001:0db8:85a3:0000:0000:8a2e:0370:7334.", list);
        list = blocker.CheckFileDomains("seznam.cz. iva.seznam.cz. 203.0.113.195.", list);
        Assert.Contains("seznam.cz", list);
        Assert.Contains("iva.seznam.cz", list);
    }
}