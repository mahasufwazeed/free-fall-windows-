using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Freefall.Core;
using Freefall.Native;

namespace Freefall.UI;

/// "Is there a newer version?", on the page About.
public sealed partial class SettingsWindow
{
    /// One for the whole app: a download goes on when the page is left.
    public static Updates Update { get; set; } = new();
    Action? _updateShown;

    FrameworkElement NewVersion()
    {
        var u = Update;
        var title = Ui.Text("Newer version");
        var note = Ui.Text("", "Note", new(0, 2, 0, 0));
        note.TextWrapping = TextWrapping.Wrap;
        var bar = new ProgressBar { Height = 4, Maximum = 1, Margin = new(0, 8, 0, 0), BorderThickness = default };
        bar.SetResourceReference(ForegroundProperty, "Accent");
        bar.SetResourceReference(BackgroundProperty, "Edge");
        var right = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0), Focusable = false };
        var d = new DockPanel { MinHeight = 32 };
        DockPanel.SetDock(right, Dock.Right);
        d.Children.Add(right);
        d.Children.Add(Ui.Column(title, note, bar));
        var shown = (Updates.Step)(-1);
        void Draw()
        {
            var r = u.Newer;
            bar.Visibility = u.Now == Updates.Step.Loading ? Visibility.Visible : Visibility.Collapsed;
            bar.Value = u.Share;
            title.Text = u.Now switch { Updates.Step.Newest => "This is the newest version", _ when r is not null => $"Version {r.Version} is there", _ => "Newer version" };
            note.Text = u.Now switch
            {
                Updates.Step.Looking => "Asking GitHub…",
                Updates.Step.Newest => $"You have {Log.AppVersion}.",
                Updates.Step.Found when r is { Sha.Length: > 0 } && Updates.Installed => $"{r.Size / 1_048_576} MB to download. Freefall closes for about a minute, updates itself and comes back. Your settings and your memory stay.",
                Updates.Step.Found => "Download it from its page.",
                Updates.Step.Loading => $"Downloading… {u.Share:P0}",
                Updates.Step.Ready => "Downloaded and checked. Freefall closes for about a minute and comes back.",
                Updates.Step.Failed => u.Problem,
                _ => "GitHub is asked only when you press this. Nothing about you is sent.",
            };
            if (shown == u.Now) return; // the button under the mouse stays the same one while the numbers run
            shown = u.Now;
            right.Content = u.Now switch
            {
                Updates.Step.Looking => null,
                Updates.Step.Found when r is not null => Ui.Row(Ui.Button("What is new", () => Opener.Shell(r.Page), "Ghost"), r.Sha.Length > 0 && Updates.Installed ? Ui.Button("Download", () => _ = u.Load()) : Ui.Button("Open the page", () => Opener.Shell(r.Page))),
                Updates.Step.Loading => Ui.Button("Cancel", u.Cancel),
                Updates.Step.Ready => Ui.Button("Update now", Go),
                Updates.Step.Failed when r is not null => Ui.Button("Try again", () => _ = u.Load()),
                _ => Ui.Button(u.Now == Updates.Step.Failed ? "Try again" : "Look for a new version", () => _ = u.Look()),
            };
        }
        void Go()
        {
            if (_app.IsBusy || _app.LiveOn) { note.Text = "Freefall is working right now. Let it finish or stop it first."; return; }
            try { Process.Start(new ProcessStartInfo(u.Setup!, Updates.Arguments(AppContext.BaseDirectory)) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or System.IO.IOException) { note.Text = "Windows did not start the setup program."; Log.Write($"updates: {e.Message}"); return; }
            LastEnd.Say($"Update to {u.Newer?.Version}");
            Application.Current.Shutdown();
        }
        // The page is built anew every time it is opened.
        if (_updateShown is not null) u.Changed -= _updateShown;
        else Closed += (_, _) => u.Changed -= _updateShown;
        _updateShown = () => { if (Dispatcher.CheckAccess()) Draw(); else Dispatcher.BeginInvoke(Draw); };
        u.Changed += _updateShown;
        Draw();
        return d;
    }
}
