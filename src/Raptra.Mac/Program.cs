using Raptra.Core;

namespace Raptra;

static class Program
{
    static System.IO.FileStream? _one;

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--version"]) { Console.WriteLine(Log.AppVersion); return 0; }
        // One Raptra per user (tests with their own data folder may run beside it). macOS itself opens a second one only when it is asked to.
        try { System.IO.Directory.CreateDirectory(Paths.Data); _one = new(System.IO.Path.Combine(Paths.Data, "running"), System.IO.FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None); }
        catch (System.IO.IOException) { Console.Error.WriteLine("Raptra is running already."); return 2; }
        return Build().StartWithClassicDesktopLifetime(args);
    }

    /// In the menu bar and not in the Dock: Raptra is no app that one works in.
    internal static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().With(new MacOSPlatformOptions { ShowInDock = false, DisableDefaultApplicationMenuItems = false });
}
