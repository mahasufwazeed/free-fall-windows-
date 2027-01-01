using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Tests;

/// The PC can be found from any network: also where names are not answered, and when it is not there, the phone knows why.
static class Found
{
    static IPAddress Ip(string s) => IPAddress.Parse(s);
    const string Free = "broker.emqx.io", Own = "relay.at-home.example";

    public static void Run(Action<string, bool, object?> check)
    {
        var (net, others, patience) = (Names.Network, Names.Public, Names.Patience);
        try { Lookups((n, ok, got) => check("phone: names: " + n, ok, got)); (Names.Network, Names.Public, Names.Patience) = (net, others, patience); LastWord((n, ok, got) => check("phone: last word: " + n, ok, got)); }
        finally { (Names.Network, Names.Public, Names.Patience) = (net, others, patience); Names.Forget(); }
#if !MAC
        try { Mute((n, ok, got) => check("phone: relay: " + n, ok, got)); } finally { Names.Network = net; }
        Starts((n, ok, got) => check("phone: starts with Windows: " + n, ok, got));
#endif
    }

    static void Lookups(Action<string, bool, object?> check)
    {
        List<string> asked = [];
        Task<IPAddress[]> None(string h, CancellationToken t) => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound));
        async Task<IPAddress[]> Silent(string h, CancellationToken t) { await Task.Delay(Timeout.Infinite, t); return []; }
        Names.Public = (h, _) => { lock (asked) asked.Add(h); return Task.FromResult<IPAddress[]>([Ip("44.1.1.1")]); };
        (string At, long Ms) Of(string host, bool doubt = false)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { return (string.Join(" ", Names.Of(host, doubt, CancellationToken.None).GetAwaiter().GetResult().Select(a => a.ToString())), clock.ElapsedMilliseconds); }
            catch (SocketException e) { return (e.SocketErrorCode.ToString(), clock.ElapsedMilliseconds); }
        }
        Names.Forget();
        Names.Patience = 300;
        Names.Network = (_, _) => Task.FromResult<IPAddress[]>([Ip("10.0.0.1")]);
        check("what the network says", Of(Free).At == "10.0.0.1" && asked.Count == 0, Of(Free).At);
        check("a number is a number", Of("192.168.1.5").At == "192.168.1.5" && Of("[::1]").At == "::1", null);
        Names.Network = None;
        check("the network knows no names: somebody else is asked", Of(Free).At == "44.1.1.1" && asked is [Free], string.Join(",", asked));
        Names.Network = Silent;
        check("the network does not answer: not for long", Of(Free) is { At: "44.1.1.1", Ms: < 1500 }, Of(Free));
        asked.Clear();
        Names.Network = None;
        check("a relay of one's own is nobody's business", Of(Own).At == "HostNotFound" && asked.Count == 0, Of(Own).At);
        Names.Worked(Own, Ip("192.168.7.7"));
        Names.Worked(Free, Ip("34.1.1.1"));
        Names.Worked(Free, Ip("34.1.1.2"));
        check("where it was before, without asking anybody", Of(Own).At == "192.168.7.7" && Of(Free).At == "34.1.1.2 34.1.1.1" && asked.Count == 0, Of(Free).At);
        Names.Network = Silent;
        check("the same when the network says nothing", Of(Free) is { At: "34.1.1.2 34.1.1.1", Ms: < 1500 }, Of(Free));
        check("if nobody was there either, others are asked", Of(Free, true).At == "44.1.1.1 34.1.1.2 34.1.1.1" && asked is [Free], Of(Free, true).At);
        Names.Network = (_, _) => Task.FromResult<IPAddress[]>([Ip("10.9.9.9")]);
        check("a network that lies is not believed a second time", Of(Free, true).At == "44.1.1.1 34.1.1.2 34.1.1.1 10.9.9.9" && Of(Free).At.StartsWith("10.9.9.9"), Of(Free, true).At);
        Names.Public = None;
        Names.Network = None;
        check("all of them silent: where it was before", Of(Free, true).At == "34.1.1.2 34.1.1.1" && Of(Own, true).At == "192.168.7.7", Of(Free, true).At);
        check("an answer with another name in between", Names.Read("""{"Status":0,"Answer":[{"name":"a","type":5,"data":"b."},{"name":"b","type":1,"data":"44.232.241.40"},{"name":"b","type":28,"data":"2a01::1"},{"name":"b","type":1,"data":"rubbish"}]}""") is [var a, var b] && a.ToString() == "44.232.241.40" && b.ToString() == "2a01::1", null);
        check("an answer with nothing in it", Names.Read("""{"Status":3}""").Length == 0 && Names.Read("[]").Length == 0, null);

        // A whole line: the name service breaks while it is up, as on 1 January 2027, and then the line
        using var relay = new FakeRelay();
        Names.Forget();
        Names.Network = (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Loopback]);
        using var r = new Relay(new("relay.test", int.Parse(relay.Address.Split(':')[^1]), false, null, null));
        check("a line to a name", CodePhone.Until(() => r.Up), r.Trouble);
        Names.Network = None;
        relay.Break();
        check("its name is gone, and it says so", CodePhone.Until(() => !r.Up && r.Trouble == "this network does not find its name", 6), r.Trouble);
        Names.Worked("relay.test", IPAddress.Loopback); // as the real ones, which show a certificate
        check("and it comes back without the network's help", CodePhone.Until(() => r.Up, 14), r.Trouble);
    }

#if !MAC // there only one address of the computer itself answers
    /// One computer of a relay takes the call and never says a word, as one of the free relays' did on 1 January 2027.
    static void Mute(Action<string, bool, object?> check)
    {
        using var relay = new FakeRelay();
        var port = int.Parse(relay.Address.Split(':')[^1]);
        var mute = new TcpListener(Ip("127.0.0.2"), port);
        mute.Start();
        var calls = 0;
        List<TcpClient> held = [];
        _ = Task.Run(async () => { try { while (true) { var c = await mute.AcceptTcpClientAsync(); calls++; held.Add(c); } } catch (Exception e) when (e is SocketException or ObjectDisposedException) { } });
        Names.Network = (_, _) => Task.FromResult<IPAddress[]>([Ip("127.0.0.2"), IPAddress.Loopback]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var r = new Relay(new("two.test", port, false, null, null));
        check("one of its computers is mute: the other one, soon", CodePhone.Until(() => r.Up, 8) && clock.ElapsedMilliseconds < 4000 && calls == 1, $"{clock.ElapsedMilliseconds} ms, {calls} calls, {r.Trouble}");
        relay.Break();
        CodePhone.Until(() => !r.Up);
        clock.Restart();
        check("and after a break the one that answered first", CodePhone.Until(() => r.Up, 8) && calls == 1, $"{clock.ElapsedMilliseconds} ms, {calls} calls");
        mute.Stop();
        foreach (var c in held) c.Dispose();
    }
#endif

    static void LastWord(Action<string, bool, object?> check)
    {
        byte[] secret = RandomNumberGenerator.GetBytes(32), known = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
        var note = PhoneCrypto.SayNote(secret, "off"u8.ToArray());
        check("only the phone can read it", PhoneCrypto.ReadNote(secret, note) is { } n && Encoding.UTF8.GetString(n) == "off" && PhoneCrypto.ReadNote(known, note) is null && PhoneCrypto.ReadNote(secret, note[..20]) is null, null);
        check("as the phones know it", PhoneCrypto.ReadNote(known, Convert.FromHexString(Sample)) is { } s && Encoding.UTF8.GetString(s) == SampleSays, Convert.ToHexStringLower(PhoneCrypto.SayNote(known, Encoding.UTF8.GetBytes(SampleSays))));

        using var one = new FakeRelay();
        using var two = new FakeRelay();
        var dev = new PhoneDevice { Id = "lastword", Name = "Pixel" };
        KeyVault.Save("phone-lastword", Convert.ToBase64String(secret));
        try
        {
            var starts = true;
            using var host = new PhoneHost("TEST-PC", () => "{\"t\":\"state\"}") { About = () => (starts, false) };
            var relays = $"{one.Address} {two.Address.Replace("127.0.0.1", "localhost")}";
            // What a phone finds that comes now
            (string Why, bool Starts, long At) Finds(FakeRelay at)
            {
                using var p = new CodePhone(at.Address, secret, "Pixel");
                return CodePhone.Until(() => p.Notes.Count > 0, 2) ? (p.Notes[^1].Text("why"), p.Notes[^1].GetProperty("starts").GetBoolean(), p.Notes[^1].GetProperty("at").GetInt64()) : ("nothing", false, 0);
            }
            host.Use([dev], true, relays);
            CodePhone.Until(() => host.Lines.Count == 2 && host.Lines.All(l => l.Up));
            check("while it is there", CodePhone.Until(() => one.Kept.Count == 1 && two.Kept.Count == 1) && Finds(one) is { Why: "on", Starts: true }, Finds(one));
            check("the relay learns nothing from it", !one.Kept.Values.Any(v => Encoding.Latin1.GetString(v).Contains("why") || Encoding.Latin1.GetString(v).Contains("TEST")), null);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            host.Farewell("sleep");
            check("it goes to sleep: known at once, over both", clock.ElapsedMilliseconds < 900 && Finds(one).Why == "sleep" && Finds(two).Why == "sleep", $"{clock.ElapsedMilliseconds} ms {Finds(one)} {Finds(two)}");
            using (var asks = new CodePhone(one.Address, secret, "Pixel"))
            {
                check("who asks while it leaves gets no answer", !asks.Join(0.7), null);
                var quiet = PhoneHost.LeavesFor;
                PhoneHost.LeavesFor = 0;
                check("who asks later does, and it says that it is there", asks.Join(3) && CodePhone.Until(() => Finds(one).Why == "on", 3), Finds(one));
                PhoneHost.LeavesFor = quiet;
                host.Farewell("sleep");
            }
            one.Break();
            check("a line that comes back during that does not say it is there", CodePhone.Until(() => host.Lines.Count(l => l.Up) == 2, 6) && Finds(one).Why == "sleep", Finds(one));
            host.Back();
            check("it woke up", CodePhone.Until(() => Finds(one).Why == "on"), Finds(one));
            starts = false;
            host.Say();
            check("whether it comes back by itself", CodePhone.Until(() => Finds(two) is { Why: "on", Starts: false }), Finds(two));
            host.Farewell("off");
            host.Dispose();
            var was = Finds(two);
            check("it was shut down, and when", was.Why == "off" && Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - was.At) < 20_000, was);

            // The user switches phones off, and removes this one
            using var later = new PhoneHost("TEST-PC", () => "{\"t\":\"state\"}");
            later.Use([dev], true, relays);
            check("here again", CodePhone.Until(() => Finds(one).Why == "on" && Finds(two).Why == "on"), $"{Finds(one)} {Finds(two)}");
            later.Use([dev], false, relays);
            check("switched off in the settings", CodePhone.Until(() => Finds(one).Why == "no"), Finds(one));
            later.Use([dev], true, relays);
            CodePhone.Until(() => later.Lines.All(l => l.Up));
            check("and on again", CodePhone.Until(() => Finds(one).Why == "on"), Finds(one));
            later.Remove(dev);
            later.Use([], true, relays);
            check("removed: nothing stays at the relays", CodePhone.Until(() => one.Kept.Count == 0 && two.Kept.Count == 0), $"{one.Kept.Count} {two.Kept.Count}");
        }
        finally { KeyVault.Delete("phone-lastword"); }

        // A relay that swallows everything does not hold up Windows
        {
            using var deaf = new FakeRelay();
            KeyVault.Save("phone-lastword", Convert.ToBase64String(secret));
            using var host = new PhoneHost("TEST-PC", () => "{}");
            host.Use([dev], true, $"{deaf.Address} tcp://192.0.2.1:1883");
            CodePhone.Until(() => host.Lines.Any(l => l.Up));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            host.Farewell("off");
            host.Farewell("quit");
            check("one that cannot be reached is not waited for, and the first reason counts", clock.ElapsedMilliseconds < 1700 && deaf.Kept.Count == 1, clock.ElapsedMilliseconds);
            KeyVault.Delete("phone-lastword");
        }
    }
    public const string SampleSays = "{\"v\":1,\"why\":\"off\",\"at\":1798772914801,\"starts\":true,\"hotspot\":false}";
    public const string Sample = "04574ceee6c88e46088eef5979c1cf313fed56f09c791dd75baf2823c4dd0119f13ac68e13f2249945cf33579ad5ce6b677a3c4ac6f4f788ee8cde1979d77960db4d1a17067a23efa71fbf92e8c5ca062cd0bbaa6f17fafd8f12a251ea28f8e87b";

#if !MAC
    static void Starts(Action<string, bool, object?> check)
    {
        if (Environment.GetEnvironmentVariable("RAPTRA_DATA") is not { Length: > 0 }) { check("needs a folder of its own", false, null); return; }
        const string root = @"Software\Raptra tests\", run = root + "Run", approved = root + @"Explorer\StartupApproved\Run";
        static object? Value(string key) { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key); return k?.GetValue("Raptra"); }
        void Mark(byte first) { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(approved); k.SetValue("Raptra", new byte[] { first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }); }
        Startup.Forget();
        try
        {
            check("at first not", !Startup.On && !Startup.Barred, null);
            Startup.Set(true);
            check("quietly, by the clock", Startup.On && Value(run) is string s && s.EndsWith("\" --tray") && s.StartsWith('"'), Value(run));
            Mark(3);
            check("the user switched it off in the Task Manager", !Startup.On && Startup.Barred, null);
            Startup.Set(true);
            check("nobody goes over that by himself", !Startup.On, null);
            Startup.Set(true, true);
            check("only the user, in Raptra's settings", Startup.On && !Startup.Barred, null);
            Mark(2);
            check("switched on there", Startup.On, null);
            Startup.Set(false);
            check("and off", !Startup.On && Value(run) is null, null);
        }
        finally { Startup.Forget(); }
    }
#endif

    /// Over the real relays, as in a network that answers no names, one that lies, and one where only the kept addresses help.
    public static int Live()
    {
        var bad = 0;
        foreach (var (what, set) in new (string, Action)[]
        {
            ("the network answers names", () => { }),
            ("the network answers no names", () => Names.Network = (_, _) => Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound))),
            ("the network never answers", () => Names.Network = async (_, t) => { await Task.Delay(Timeout.Infinite, t); return []; }),
            ("the network lies", () => Names.Network = (_, _) => Task.FromResult<IPAddress[]>([Ip("93.184.215.14")])),
            ("no names, no public name services, only what was kept", () => { Names.Network = Names.Public = (_, _) => Task.FromResult<IPAddress[]>([]); }),
        })
        {
            if (!what.Contains("kept")) Names.Forget();
            set();
            var secret = RandomNumberGenerator.GetBytes(32);
            var dev = new PhoneDevice { Id = "livenames", Name = "x" };
            KeyVault.Save("phone-livenames", Convert.ToBase64String(secret));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var host = new PhoneHost("TEST-PC", () => "{}"))
            {
                host.Use([dev], true, "");
                var first = CodePhone.Until(() => host.Lines.Any(l => l.Up), 30) ? clock.ElapsedMilliseconds : -1;
                var all = CodePhone.Until(() => host.Lines.All(l => l.Up), 15) ? clock.ElapsedMilliseconds : -1;
                Console.WriteLine($"{what}: first relay after {first} ms, {(all >= 0 ? $"all four after {all} ms" : $"not there: {string.Join(", ", host.Lines.Where(l => !l.Up).Select(l => $"{l.Name} ({l.Trouble ?? "still trying"})"))}")}");
                if (first < 0) bad++;
                host.Remove(dev);
                Thread.Sleep(400);
            }
        }
        return bad;
    }
}
