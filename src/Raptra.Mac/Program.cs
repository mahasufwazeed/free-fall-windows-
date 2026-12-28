namespace Raptra;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--version"]) { Console.WriteLine(Core.Log.AppVersion); return 0; }
        return 1;
    }
}
