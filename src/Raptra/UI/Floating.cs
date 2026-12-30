using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// Windows that float over everything without taking clicks or the keyboard.
public abstract class FloatingWindow : Window
{
    protected nint Handle { get; private set; }
    readonly bool _clickThrough;
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    /// A game, a film or a presentation is running full screen.
    public static bool FullScreenApp => SHQueryUserNotificationState(out var s) == 0 && s is 2 or 3 or 4;

    protected FloatingWindow(bool clickThrough)
    {
        _clickThrough = clickThrough;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"];
        UseLayoutRounding = true;
        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLongPtrW(Handle, -20, Win32.GetWindowLongPtrW(Handle, -20) | 0x80 | 0x08000000 | (clickThrough ? 0x20 : 0));
            SeenByModel(_seen);
        };
    }

    bool _seen;
    /// Off: left out of every screenshot and recording, Raptra's own included.
    public void SeenByModel(bool on) { _seen = on; if (Handle != 0) Win32.SetWindowDisplayAffinity(Handle, on ? 0u : 0x11u); }
    protected void MoveTo(double x, double y) => Win32.SetWindowPos(Handle, -1, (int)Math.Round(x), (int)Math.Round(y), 0, 0, 0x0001 | 0x0010 | 0x0200);
    /// Exactly over this part of the screen.
    protected void Cover(RectD r) => Win32.SetWindowPos(Handle, -1, (int)r.X, (int)r.Y, (int)r.W, (int)r.H, 0x0010);
    protected double Scale => Handle == 0 ? 1 : Win32.GetDpiForWindow(Handle) / 96.0;
}

/// Something the system lets a program do only once the user has allowed it.
/// `Restart`: it counts from the next start of Raptra on. `First`: the system's own question. `Ask`: that, and the page of the settings when the answer was no before.
public sealed record Right(string Name, string Why, bool Dialog, Func<int> State, Action First, Action Ask, bool Restart = false) { public bool Has() => State() == 1; }

/// The few things a window asks of Windows itself. A Mac has its own (src/Raptra.Mac/UI/Look.cs).
static class Feel
{
    /// Windows asks for none.
    public static Right[] Rights { get; internal set; } = [];
    public static void StartAgain() { }
    public const string MicrophoneSettings = "ms-settings:privacy-microphone", VoiceSettings = "ms-settings:speech";
    /// The pointer moves over it, and leaves it.
    public static void Hover(FrameworkElement on, Action moved, Action left) { on.MouseMove += (_, _) => moved(); on.MouseLeave += (_, _) => left(); }
    /// Tests: a picture of a window, not a window on the screen.
    public static bool Bare => Application.Current is App { Bare: true };
    public static Pen Line(Brush b, double w, bool round) { var cap = round ? PenLineCap.Round : PenLineCap.Flat; return new(b, w) { StartLineCap = cap, EndLineCap = cap, LineJoin = round ? PenLineJoin.Round : PenLineJoin.Miter }; }
    /// A drawn shape, moved to the right. Where it covers itself it is open.
    public static Geometry Moved(string shape, double x) => new PathGeometry(PathGeometry.CreateFromGeometry(Geometry.Parse(shape)).Figures, FillRule.EvenOdd, new TranslateTransform(x, 0));
    public static void Chosen(RadioButton b, Action then) => b.Checked += (_, _) => then();
    public static void Sharp(Image i) { i.SnapsToDevicePixels = true; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.NearestNeighbor); }
    public static bool Copy(string text) { try { Clipboard.SetDataObject(text, true); return true; } catch (COMException) { return false; } }
    /// One colour going over into the next.
    public static Brush Blend(Point a, Point b, params (Color C, double At)[] stops) => new LinearGradientBrush(new GradientStopCollection(stops.Select(s => new GradientStop(s.C, s.At))), a, b);
    /// The click that is handled right now came from the agent and not from a hand.
    public static bool Ours => Win32.GetMessageExtraInfo() == Arbiter.EventTag;
    public static Effect Shadow(double blur, double strength) => new DropShadowEffect { BlurRadius = blur, ShadowDepth = 0, Opacity = strength };
    public static void DisplaysChanged(Action then) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => then();
    /// The number Windows gives a window.
    public static nint Number(Window w) => new WindowInteropHelper(w).Handle;
    public static IEnumerable<Window> Windows => Application.Current.Windows.Cast<Window>();
    public static void Copy(byte[] png)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.StreamSource = new System.IO.MemoryStream(png);
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        try { Clipboard.SetImage(img); } catch (COMException) { throw new LineException("another app is using the clipboard"); }
    }

    /// Asks for a file to read, or where to write one.
    public static void Read(Window w, string title, string what, string[] kinds, Action<string> then)
    {
        var all = string.Join(";", kinds.Select(k => "*." + k));
        var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = $"{what} ({all.Replace(";", ", ")})|{all}", CheckFileExists = true };
        if (d.ShowDialog(w) == true) then(d.FileName);
    }
    public static void Write(Window w, string title, string what, string name, Action<string> then)
    {
        var kind = "*" + System.IO.Path.GetExtension(name);
        var d = new Microsoft.Win32.SaveFileDialog { Title = title, FileName = name, Filter = $"{what} ({kind})|{kind}" };
        if (d.ShowDialog(w) == true) then(d.FileName);
    }
    public static void Tell(Window w, string text) => MessageBox.Show(w, text, "Raptra", MessageBoxButton.OK, MessageBoxImage.Information);

    /// Black and white squares, one point each.
    public static ImageSource Squares(byte[] grey, int w)
    {
        var b = BitmapSource.Create(w, w, 96, 96, PixelFormats.Gray8, null, grey, w);
        b.Freeze();
        return b;
    }

    /// What was pressed, for a shortcut: "Esc", "" while only Ctrl and the like are down, null when it cannot be one.
    public static void Keys(Button on, Func<bool> listens, Action<string?> got)
    {
        on.PreviewKeyDown += (_, e) =>
        {
            if (!listens()) return;
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) { got(""); return; }
            var m = Keyboard.Modifiers;
            got(k == Key.Escape ? "Esc" : Chord(k.ToString(), m.HasFlag(ModifierKeys.Control), m.HasFlag(ModifierKeys.Alt), m.HasFlag(ModifierKeys.Shift), false));
        };
        on.LostKeyboardFocus += (_, _) => { if (listens()) got("Esc"); };
    }
    internal static string? Chord(string key, bool ctrl, bool alt, bool shift, bool cmd)
    {
        var f = key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key[1..], out var n) && n is >= 1 and <= 24;
        var name = key == "Space" || f || (key.Length == 1 && char.IsAsciiLetterUpper(key[0])) ? key : key.Length == 2 && key[0] == 'D' && char.IsAsciiDigit(key[1]) ? key[1..] : null;
        if (name is null || (!f && !ctrl && !alt && !cmd)) return null;
        return string.Join("+", ((string?[])[ctrl ? "Ctrl" : null, alt ? "Alt" : null, shift ? "Shift" : null, cmd ? "Cmd" : null, name]).Where(x => x is not null));
    }
}
