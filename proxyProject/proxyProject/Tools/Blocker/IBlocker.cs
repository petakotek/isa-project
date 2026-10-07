namespace proxyProject.Tools.Blocker;

public interface IBlocker
{
    public LinkedList<string> LoadBlockerDomain(string fileUrl);
    protected LinkedList<string> FindHashTag(string[] tokens);
}