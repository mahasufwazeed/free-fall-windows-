// The Mac's hands and eyes, tried on a real Mac. Usage: Raptra.Mac.Tests native [folder for pictures]
using Raptra.Mac.Tests;

if (Environment.GetEnvironmentVariable("RAPTRA_VAULT") is null) Environment.SetEnvironmentVariable("RAPTRA_VAULT", "RaptraTest"); // never the user's own keys
if (Environment.GetEnvironmentVariable("RAPTRA_DATA") is null) Environment.SetEnvironmentVariable("RAPTRA_DATA", Path.Combine(Path.GetTempPath(), "raptra-tests-" + Environment.ProcessId)); // nor their settings

int passed = 0, failed = 0;
void Check(string name, bool ok, object? got = null)
{
    if (ok) Interlocked.Increment(ref passed); else Interlocked.Increment(ref failed);
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok || got is null ? "" : $" (got {got})")}");
}
var code = 1;
var work = new Thread(() =>
{
    try { Native.Run(Check, args.ElementAtOrDefault(1) ?? "."); code = failed == 0 ? 0 : 1; }
    catch (Exception e) { Console.WriteLine($"FAIL stopped: {e}"); }
    Console.WriteLine($"native: {passed} passed, {failed} failed");
    Environment.Exit(code);
}) { IsBackground = true };
work.Start();
Native.KeepMainThread(); // macOS wants the main thread at work, as in an app with windows
return code;
