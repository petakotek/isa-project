namespace proxyProject.Tools.Blocker;

public class BlockerRepository
{
    public LinkedList<string> SaveFile(string filename)
    {
        Blocker blocker = new Blocker();
        return blocker.LoadBlockerDomain(filename);
    }
}