using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The page for the user's phone: connecting one, what it may do, and the way it takes.
public sealed partial class SettingsWindow
{
    DispatcherTimer? _phoneClock;
    string _phoneShown = "";
    /// The code for an iPhone is a web address: its camera opens Raptra with it, and nothing has to be installed.
    bool _iphone;

    void PhonePage()
    {
        var p = _app.Phones;
        var c = Section("Connect a phone");
        switch (p.Pairing)
        {
            case PhoneHost.Pair.Showing:
                var code = _iphone ? PairCode.ForWeb(p.Code!) : p.Code!;
                Add(c, Row("For which phone?", null, Tray(Segments([("Android", !_iphone, () => { _iphone = false; Fill(); }), ("iPhone", _iphone, () => { _iphone = true; Fill(); })], 220))));
                var qr = new Image { Source = Picture(Qr.Make(code)), Width = 208, Height = 208, Stretch = Stretch.Uniform };
                Feel.Sharp(qr);
                AutomationProperties.SetName(qr, "Code for the phone");
                var white = new Cut { Background = Brushes.White, Corner = 14, Padding = new(12), Child = qr, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 22, 0) };
                var copy = Ui.Button("Copy the code", () => { Feel.Copy(code); });
                var stop = Ui.Button("Cancel", () => { p.StopPairing(); Fill(); }, "Ghost", new(6, 0, 0, 0));
                var left = Ui.Text("", "Note", new(0, 0, 0, 12));
                _left = () => left.Text = $"Good for {Math.Max(0, (int)p.PairLeft.TotalMinutes)}:{Math.Max(0, p.PairLeft.Seconds):00} more minutes, and for one phone.";
                _left();
                var words = Ui.Column(Ui.Text("Scan this with the phone", "Strong", new(0, 6, 0, 8)), Ui.Text(_iphone ? "1.  Point the camera of the iPhone at it, and open the page.\n2.  Tap Share (on newer iPhones inside •••), then “Add to Home Screen”.\n3.  Open Raptra there, tap “Link”, compare the four digits, and allow it here." : "1.  Open Raptra on the phone.\n2.  Tap “Scan the code”.\n3.  Allow it here.", "Note", new(0, 0, 0, 10)), left, Ui.Row(copy, stop));
                DockPanel.SetDock(white, Dock.Left);
                c.Children.Add(new DockPanel { Children = { white, words } });
                break;
            case PhoneHost.Pair.Asking:
                var digits = Ui.Text(p.AskingDigits, "Title", new(0, 6, 0, 6));
                digits.FontSize = 30;
                AutomationProperties.SetName(digits, $"Digits {p.AskingDigits}");
                c.Children.Add(Ui.Column(Ui.Text($"Let “{p.AskingName}” control this PC?", "Strong"), digits,
                    Ui.Text("The phone must show the same four digits. It can then ask Raptra for anything you can ask for here, from anywhere, and see the screen.", "Note", new(0, 0, 0, 12)),
                    Ui.Row(Ui.Button("Allow", () => { _app.AllowPhone(true); Fill(); }, "Primary"), Ui.Button("Refuse", () => { _app.AllowPhone(false); Fill(); }, "ButtonBase", new(6, 0, 0, 0)))));
                break;
            default:
                var why = p.Pairing switch
                {
                    PhoneHost.Pair.Late => "Nobody used the code in time. You can make a new one.", PhoneHost.Pair.Refused => "That phone was refused. The code is worth nothing any more.", PhoneHost.Pair.Joined => "Connected. You can put the phone in your pocket: it works from anywhere.",
                    _ => "Say or type on the phone what this PC should do, at home or on the way. Android needs the app Raptra for Android. An iPhone needs nothing from the App Store.",
                };
                var add = Ui.Button(S.Phones.Count == 0 ? "Connect a phone" : "Add a phone", () => { p.StartPairing(S.PhoneRelay); Fill(); }, S.Phones.Count == 0 ? "Primary" : "ButtonBase");
                Add(c, Row(S.Phones.Count == 0 ? "Your phone as a remote control" : "Another phone", why, add));
                AutomationProperties.SetName(add, (string)add.Content);
                break;
        }

        if (S.Phones.Count > 0)
        {
            var l = Section("Your phones");
            Toggle(l, "Let my phones control this PC", "Off: nothing gets in, and this PC is not connected to any relay.", S.PhoneOn, x => { S.PhoneOn = x; S.Save(); _app.UsePhones(); Fill(); });
            foreach (var d in S.Phones)
            {
                Button gone = null!;
                var sure = false;
                gone = Ui.Button("Remove", () => { if (!sure) { sure = true; gone.Content = "Really remove?"; return; } _app.RemovePhone(d); Fill(); }, "Ghost");
                var row = Row(d.Name, !S.PhoneOn ? "Switched off" : _app.Watches(d) ? "Looks at this screen now" : p.Connected(d) ? "Connected now" : d.Seen is { } at ? $"Last here {Ui.Ago(at)}" : "Not here yet", gone);
                AutomationProperties.SetName(gone, $"Remove {d.Name}");
                Add(l, row);
            }
            var m = Section("What it may do");
            Toggle(m, "Show it the screen", "When you look at it on the phone, also live. Password fields and password managers stay black.", S.PhoneSees, x => { S.PhoneSees = x; S.Save(); });
            Toggle(m, "Take files from it", "Photos, films and papers that you send with the + on the phone. They are kept in Downloads > Raptra, and Raptra reads those that an order is about.", S.PhoneFiles, x => { S.PhoneFiles = x; S.Save(); _app.TellPhones(true); });
            if (System.IO.Directory.Exists(FileNames.FromPhone())) Add(m, Row("What came from your phone", null, Named(Ui.Button("Open the folder", () => Opener.Shell(FileNames.FromPhone())), "Open the folder with what came from your phone")));
            var r = Section("Found from anywhere");
            var (up, any) = (p.Lines.Any(x => x.Up), p.Lines.Count > 0);
            Add(r, Row(!S.PhoneOn ? "Switched off" : up ? "Your phone finds this PC now" : any ? "This PC is not online" : "Not in use", !S.PhoneOn ? null : up ? "From any Wi-Fi, hotspot or mobile network, however far away it is." : "No relay can be reached from here. Raptra keeps trying, and is there again as soon as the internet is.", null));
            Toggle(r, "Start with Windows", $"After a restart your phone finds this PC again as soon as you are signed in. Otherwise Raptra has to be opened here first.{(Startup.Barred ? " Right now it is switched off in Windows, under Settings > Apps > Startup." : "")}", Startup.On, _app.StartWithPc);
            Toggle(r, "Stay awake while plugged in", "A PC that sleeps is offline, and nobody finds it. The display may still go dark and lock. On battery, or with the lid closed, it sleeps as Windows is set.", S.PhoneMains, x => { S.PhoneMains = x; S.Save(); _app.UsePhones(); });
            Toggle(r, "Never sleep or lock by itself", "A locked PC can be reached, but nobody can click on it from afar. With this on it stays open, also for whoever is at the desk.", S.PhoneAwake, x => { S.PhoneAwake = x; S.Save(); _app.UsePhones(); });
        }

        var k = Section("Seal this PC");
        void Lock(bool display, bool input) { if (_app.LockHere(display, input) is { } why) Feel.Tell(this, why); }
        Add(k, Row("Display, keyboard and mouse", "Both at the same time. The phone has the same button.", Ui.Button("Lock both", () => Lock(true, true), S.Phones.Count > 0 ? "Primary" : "ButtonBase")));
        Add(k, Row("Display", "Blurs it for whoever is at the PC. Your phone sees it clearly.", Ui.Button("Lock the display", () => Lock(true, false))));
        Add(k, Row("Keyboard and mouse", "They do nothing at the PC. Your phone works on.", Ui.Button("Lock keyboard and mouse", () => Lock(false, true))));
#if MAC
        k.Children.Add(Ui.Text("To unlock: tap on the phone. Or here press Control+Command+Q to lock the Mac, then sign in again. The locks are off after restarting the Mac.", "Note", new(2, 8, 0, 0)));
#else
        k.Children.Add(Ui.Text("To unlock: tap on the phone. Or here press Ctrl+Alt+Del, choose “Lock”, and sign in to Windows. Windows keeps this way open for you, whatever happens to Raptra or the phone. When the PC restarts, the locks are off.", "Note", new(2, 8, 0, 0)));
#endif

        var w = Section("The link");
        if (_app.OnHotspot) Add(w, Row("This PC is on a phone's hotspot", "So it seems. When that phone leaves, this PC is offline, and nobody can reach it from afar. To use it on the way, leave it on a Wi-Fi that stays, or on a cable.", null));
        var lines = p.Lines;
        var state = lines.Count == 0 ? "Not in use." : string.Join("\n", lines.Select(r => $"{r.Name}: {(r.Up ? "connected" : r.Trouble ?? "connecting")}"));
        Add(w, Row("Relay", $"The two meet at a relay on the internet, so it works in any network and no router has to be changed. Where a network lets only web pages through, it goes the same way as they do. Everything is encrypted on the phone and on this PC. The relay sees that something is sent, how much and from which address, never what.\n\n{state}", null));
        var own = Named(new TextBox { Text = S.PhoneRelay, MaxLength = 300 }, "Own relay");
        var use = Ui.Button("Use", () => { }, "ButtonBase", new(6, 0, 0, 0));
        DockPanel.SetDock(use, Dock.Right);
        var note = Ui.Text((S.Phones.Count > 0 ? "Empty: free public ones, without a guarantee. After a change the phones have to be connected again." : "Empty: free public ones, without a guarantee. For your own MQTT relay: host:8883, or user:password@host:8883.") + " An iPhone reaches it only over secure web sockets, on port 8084, 8884 or 443.", "Note", new(0, 6, 0, 0));
        use.Click += (_, _) =>
        {
            var text = own.Text.Trim();
            if (text.Length > 0 && text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Any(x => RelayAddress.Read(x) is null)) { note.Text = "That is no address. For example: relay.example.com:8883"; return; }
            S.PhoneRelay = text;
            S.Save();
            p.StopPairing();
            _app.UsePhones();
            Fill();
        };
        Add(w, Ui.Column(Ui.Text("Your own relay", "Body", new(0, 0, 0, 6)), new DockPanel { Children = { use, own } }, note));

        _typing = () => own.IsKeyboardFocused && own.Text.Trim() != S.PhoneRelay;
        _phoneShown = PhoneShown();
        if (_phoneClock is not null) return;
        _phoneClock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _phoneClock.Tick += (_, _) =>
        {
            if (Page != "Phone" || !IsVisible) { _phoneClock?.Stop(); _phoneClock = null; _left = null; return; }
            if (PhoneShown() == _phoneShown) { _left?.Invoke(); return; }
            // Someone who types an address does not lose it.
            if (_typing?.Invoke() == true && _app.Phones.Pairing is not PhoneHost.Pair.Asking) return;
            _left = null;
            Fill();
        };
        _phoneClock.Start();
        Closed += (_, _) => { _phoneClock?.Stop(); if (_app.Phones.Pairing is PhoneHost.Pair.Showing or PhoneHost.Pair.Asking) _app.Phones.StopPairing(); };
    }
    Action? _left;
    Func<bool>? _typing;
    string PhoneShown() { var p = _app.Phones; return $"{p.Pairing} {p.AskingDigits} {string.Join(",", S.Phones.Select(d => d.Id + p.Connected(d)))} {string.Join(",", p.Lines)} {_app.OnHotspot}"; }

    static ImageSource Picture(bool[,] q)
    {
        int n = q.GetLength(0), w = n + 4; // the white frame around it is the rest of the quiet zone
        var px = new byte[w * w];
        Array.Fill(px, (byte)255);
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) if (q[y, x]) px[(y + 2) * w + x + 2] = 0;
        return Feel.Squares(px, w);
    }
}
