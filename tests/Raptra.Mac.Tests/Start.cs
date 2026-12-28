// What only a Mac has to show. The rest of the tests are the same files as on Windows (tests/Raptra.Tests).
//   native [folder]            the Mac's hands and eyes, on a real Mac
//   looks <folder> [only]      pictures of the windows, on any computer
//   finger <x> <y>             a tap on the simulated iPhone, with the real mouse on its window; both are parts of its screen, 0 to 1
//   app <Raptra.app> <folder>  the finished app with its brain and with a phone made of code, on a real Mac
namespace Raptra.Mac.Tests;

static class Start
{
    public static int Run(string[] args)
    {
        if (args[0] == "looks") return Looks.Run(args[1], args[2..]);
        int passed = 0, failed = 0;
        void Check(string name, bool ok, object? got = null)
        {
            if (ok) Interlocked.Increment(ref passed); else Interlocked.Increment(ref failed);
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok || got is null ? "" : $" (got {got})")}");
        }
        var work = new Thread(() =>
        {
            if (args[0] == "finger") Environment.Exit(Native.Finger(double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)));
            try { if (args[0] == "app") Whole.Run(Check, args[1], args[2]); else Native.Run(Check, args.ElementAtOrDefault(1) ?? "."); }
            catch (Exception e) { failed++; Console.WriteLine($"FAIL stopped: {e}"); }
            Console.WriteLine($"{args[0]}: {passed} passed, {failed} failed");
            Environment.Exit(failed == 0 ? 0 : 1);
        }) { IsBackground = true };
        work.Start();
        Native.KeepMainThread(); // macOS wants the main thread at work, as in an app with windows
        return 1;
    }
}
