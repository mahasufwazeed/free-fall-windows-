using System.Globalization;
using Avalonia.Controls.Presenters;
using Avalonia.Data.Converters;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

public static class Skin
{
    public static bool Dark { get; private set; }
    public static event Action? Changed;

    public static void Apply(string choice)
    {
        var app = Avalonia.Application.Current!;
        Dark = choice switch { "Dark" => true, "Light" => false, _ => app.PlatformSettings?.GetColorValues().ThemeVariant == Avalonia.Platform.PlatformThemeVariant.Dark };
        app.RequestedThemeVariant = Dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        foreach (var (name, light, dark) in Palette.All) app.Resources[name] = new SolidColorBrush(Avalonia.Media.Color.Parse(Dark ? dark : light));
        Changed?.Invoke();
    }
    public static IBrush Brush(string name) => (IBrush)Application.Current.Resources[name]!;
    public static Color Color(string name) => ((ISolidColorBrush)Brush(name)).Color;
    /// On a Mac Raptra's own windows are never in its pictures.
    public static void SeenByModel(bool on) { }
}

/// True, a text that is not empty or any object shows.
public sealed class Show : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => v switch { bool b => b, string s => s.Length > 0, int n => n > 0, null => false, _ => true };
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

/// The shape of everything in Raptra: a plate with two opposite corners cut off.
public sealed class Cut : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = AvaloniaProperty.Register<Cut, IBrush?>(nameof(Background)), BorderBrushProperty = AvaloniaProperty.Register<Cut, IBrush?>(nameof(BorderBrush)), SparkProperty = AvaloniaProperty.Register<Cut, IBrush?>(nameof(Spark));
    public static readonly StyledProperty<double> LineProperty = AvaloniaProperty.Register<Cut, double>(nameof(Line), 1), CornerProperty = AvaloniaProperty.Register<Cut, double>(nameof(Corner), 12);
    static Cut() => AffectsRender<Cut>(BackgroundProperty, BorderBrushProperty, SparkProperty, LineProperty, CornerProperty);
    /// A strong line along the cut at the top right.
    public IBrush? Spark { get => GetValue(SparkProperty); set => SetValue(SparkProperty, value); }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? BorderBrush { get => GetValue(BorderBrushProperty); set => SetValue(BorderBrushProperty, value); }
    public double Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public double Corner { get => GetValue(CornerProperty); set => SetValue(CornerProperty, value); }

    public override void Render(Avalonia.Media.DrawingContext d)
    {
        var line = BorderBrush is null ? 0 : Line;
        var r = new Rect(line / 2, line / 2, Math.Max(0, Bounds.Width - line), Math.Max(0, Bounds.Height - line));
        if (r.Width <= 0 || r.Height <= 0) return;
        d.DrawGeometry(Background, line > 0 ? new Pen(BorderBrush, line) { LineJoin = PenLineJoin.Miter } : null, Shape(r, Corner));
        if (Spark is null) return;
        var c = Math.Min(Corner, Math.Min(r.Width, r.Height) / 2);
        d.DrawLine(new Pen(Spark, 3), new(r.Right - c - 1, r.Top + 0.5), new(r.Right - 0.5, r.Top + c + 1));
    }

    public static Geometry Shape(Rect r, double corner)
    {
        var c = Math.Min(corner, Math.Min(r.Width, r.Height) / 2);
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(r.TopLeft, true, true);
            x.PolyLineTo([new(r.Right - c, r.Top), new(r.Right, r.Top + c), r.BottomRight, new(r.Left + c, r.Bottom), new(r.Left, r.Bottom - c)], true, false);
        }
        return g;
    }
}

/// A window of Raptra's own: the three buttons of macOS, the raptor, and what the window is.
public class Hull : Window
{
    readonly ContentPresenter _body = new();
    protected Hull(string title, string name, double width, double height, bool fixedSize = false)
    {
        (Title, Width, Height, CanResize) = (title, width, height, !fixedSize);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        (ExtendClientAreaToDecorationsHint, ExtendClientAreaTitleBarHeightHint) = (true, 50);
        FontFamily = (FontFamily)Application.Current.Resources["Ui"]!;
        this.SetResourceReference(BackgroundProperty, "Surface");
        this.SetResourceReference(ForegroundProperty, "Ink");
        var mark = Ui.Raptor(24);
        mark.Margin = new(86, 0, 10, 0);
        var part = Ui.Part(name, new(14, 1, 0, 0));
        part.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border { Width = 1, Height = 16, Margin = new(14, 0, 0, 0) };
        bar.SetResourceReference(Border.BackgroundProperty, "Edge");
        var head = new Grid { Height = 50, Background = Brushes.Transparent, Children = { Ui.Row(mark, new Wordmark { Height = 12, VerticalAlignment = VerticalAlignment.Center }, bar, part) } };
        head.PointerPressed += (_, e) => { if (e.ClickCount == 1) BeginMoveDrag(e); else if (!fixedSize) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
        var line = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
        line.SetResourceReference(Border.BackgroundProperty, "Edge");
        head.Children.Add(line);
        Grid.SetRow(_body, 1);
        base.Content = new Grid { RowDefinitions = new("Auto,*"), Children = { head, _body } };
        KeyDown += (_, e) => { if (e is { Key: Key.W, KeyModifiers: KeyModifiers.Meta }) Close(); };
    }
    protected Control Body { set => _body.Content = value; }
}

/// Windows that float over everything without taking the keyboard.
public abstract class FloatingWindow : Window
{
    readonly bool _through;
    protected override int Kind => _through ? 2 : 1;
    protected nint Handle => Number;
    protected double Scale => 1;
    /// A game, a film or a presentation is running full screen.
    public static bool FullScreenApp => WindowList.Front() is { } f && Desktop.GetWindowRect(f.Hwnd, out var r) && Displays.All().Any(d => r.Top == (int)d.Bounds.Y && r.Width == (int)d.Bounds.W && r.Height == (int)d.Bounds.H);

    protected FloatingWindow(bool clickThrough)
    {
        _through = clickThrough;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = CanResize = Focusable = false;
        Topmost = true;
        FontFamily = (FontFamily)Application.Current.Resources["Ui"]!;
        SourceInitialized += (_, _) => { if (clickThrough && Number != 0) Desktop.Through[(uint)Number] = true; };
    }
    public void SeenByModel(bool on) { }
    /// Exactly over this part of the screen.
    protected void Cover(RectD r) { (Width, Height) = (r.W, r.H); MoveTo(r.X, r.Y); }
    protected void MoveTo(double x, double y) => Position = new((int)Math.Round(x), (int)Math.Round(y));
}

/// Something the system lets a program do only once the user has allowed it.
/// `Restart`: it counts from the next start of Raptra on. `First`: the system's own question. `Ask`: that, and the page of the settings when the answer was no before.
public sealed record Right(string Name, string Why, bool Dialog, Func<int> State, Action First, Action Ask, bool Restart = false) { public bool Has() => State() == 1; }

/// The few things a window asks of macOS itself. Windows has its own (src/Raptra/UI/Floating.cs).
static class Feel
{
    const string Settings = "x-apple.systempreferences:com.apple.preference.";
    public const string MicrophoneSettings = Settings + "security?Privacy_Microphone", VoiceSettings = Settings + "universalaccess?TextToSpeech";
    static Right Of(string name, string why, Lib.Right what, string page) => new(name, why, what is Lib.Right.Microphone or Lib.Right.Speech, () => Lib.Allowed(what, 0),
        () => System.Threading.Tasks.Task.Run(() => Lib.Allowed(what, 1)), // it may wait for the answer
        () => { if (Lib.Allowed(what, 0) == 0 || Lib.Allowed(what, 1) == 0) Opener.Shell(Settings + "security?" + page); }, what is Lib.Right.Screen);
    /// Ends Raptra and opens it again a moment later.
    public static void StartAgain()
    {
        if (Environment.ProcessPath is { } me && me.IndexOf(".app/Contents/") is > 0 and var i)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/bin/sh", ["-c", "sleep 2; /usr/bin/open -n \"$0\"", me[..(i + 4)]]) { UseShellExecute = false });
        TheApp.End();
    }
    /// In the order in which they are asked for: first the two that take one click.
    public static Right[] Rights { get; internal set; } =
    [
        Of("Microphone", "Its ears. Open only while you hold the talk keys, while Live is on, or while hands free is on.", Lib.Right.Microphone, "Privacy_Microphone"),
        Of("Speech recognition", "So that this Mac writes down what you say by itself.", Lib.Right.Speech, "Privacy_SpeechRecognition"),
        Of("Accessibility", "Its hands. To click and type for you, and so that Esc Esc stops it in every app.", Lib.Right.Accessibility, "Privacy_Accessibility"),
        Of("Screen recording", "Its eyes. To see what is on the screen, only while it works for you. macOS starts Raptra again after this one.", Lib.Right.Screen, "Privacy_ScreenCapture"),
    ];
    public static void Hover(Control on, Action moved, Action left) { on.PointerMoved += (_, _) => moved(); on.PointerExited += (_, _) => left(); }
    public static IBrush Blend(Point a, Point b, params (Color C, double At)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = new(a, RelativeUnit.Relative), EndPoint = new(b, RelativeUnit.Relative) };
        foreach (var (c, at) in stops) g.GradientStops.Add(new(c, at));
        return g;
    }
    public static bool Bare => App.Bare;
    public static Pen Line(IBrush b, double w, bool round) => new(b, w) { LineCap = round ? PenLineCap.Round : PenLineCap.Flat, LineJoin = round ? PenLineJoin.Round : PenLineJoin.Miter };
    public static Geometry Moved(string shape, double x) { var g = PathGeometry.Parse(shape); g.FillRule = FillRule.EvenOdd; g.Transform = new TranslateTransform(x, 0); return g; }
    public static void Chosen(RadioButton b, Action then) => b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true) then(); };
    public static void Sharp(Image i) => RenderOptions.SetBitmapInterpolationMode(i, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
    public static bool Copy(string text) => Clip.Put(text);
    /// The click that is handled right now came from the agent and not from a hand.
    public static bool Ours => Lib.EventTag() == Arbiter.EventTag;
    public static IEffect Shadow(double blur, double strength) => new DropShadowEffect { BlurRadius = blur, OffsetX = 0, OffsetY = 0, Opacity = strength };
    public static void DisplaysChanged(Action then) => Moments.LayoutChanged += then;
    public static nint Number(Window w) => w.Number;
    public static IEnumerable<Window> Windows => Application.Current.Windows;
    public static void Copy(byte[] png) => Clip.SetPicture(png);

    static Avalonia.Platform.Storage.FilePickerFileType Kind(string what, string[] kinds) => new(what) { Patterns = [.. kinds.Select(k => "*." + k)] };
    public static async void Read(Window w, string title, string what, string[] kinds, Action<string> then)
    {
        var got = await w.StorageProvider.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = [Kind(what, kinds)] });
        if (got.Count == 1 && got[0].Path is { IsFile: true } p) then(p.LocalPath);
    }
    public static async void Write(Window w, string title, string what, string name, Action<string> then)
    {
        var kind = System.IO.Path.GetExtension(name)[1..];
        var got = await w.StorageProvider.SaveFilePickerAsync(new() { Title = title, SuggestedFileName = name, DefaultExtension = kind, FileTypeChoices = [Kind(what, [kind])], ShowOverwritePrompt = true });
        if (got?.Path is { IsFile: true } p) then(p.LocalPath);
    }
    public static void Tell(Window w, string text)
    {
        var say = new Pane { Title = "Raptra", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        say.SetResourceReference(Avalonia.Controls.Window.BackgroundProperty, "Surface");
        var ok = Ui.Button("OK", say.Close, "Primary", new(0, 18, 0, 0));
        ok.HorizontalAlignment = HorizontalAlignment.Right;
        ok.IsDefault = ok.IsCancel = true;
        say.Content = new Border { Padding = new(24, 22), Child = Ui.Column(Ui.Text(text), ok) };
        say.ShowDialog(w);
    }

    public static IImage Squares(byte[] grey, int w)
    {
        var b = new Avalonia.Media.Imaging.WriteableBitmap(new(w, w), new(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using var f = b.Lock();
        var row = new int[w];
        for (var y = 0; y < w; y++)
        {
            for (var x = 0; x < w; x++) row[x] = unchecked((int)0xFF000000) | grey[y * w + x] * 0x010101;
            System.Runtime.InteropServices.Marshal.Copy(row, 0, f.Address + y * f.RowBytes, w);
        }
        return b;
    }

    /// What was pressed, for a shortcut: "Esc", "" while only Ctrl and the like are down, null when it cannot be one.
    public static void Keys(Button on, Func<bool> listens, Action<string?> got)
    {
        on.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (!listens()) return;
            e.Handled = true;
            if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.CapsLock) { got(""); return; }
            var m = e.KeyModifiers;
            got(e.Key == Key.Escape ? "Esc" : Chord(e.Key.ToString(), m.HasFlag(KeyModifiers.Control), m.HasFlag(KeyModifiers.Alt), m.HasFlag(KeyModifiers.Shift), m.HasFlag(KeyModifiers.Meta)));
        }, RoutingStrategies.Tunnel);
        on.LostFocus += (_, _) => { if (listens()) got("Esc"); };
    }
    internal static string? Chord(string key, bool ctrl, bool alt, bool shift, bool cmd)
    {
        var f = key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key[1..], out var n) && n is >= 1 and <= 12;
        var name = key == "Space" || f || (key.Length == 1 && char.IsAsciiLetterUpper(key[0])) ? key : key.Length == 2 && key[0] == 'D' && char.IsAsciiDigit(key[1]) ? key[1..] : null;
        if (name is null || (!f && !ctrl && !alt && !cmd)) return null;
        return string.Join("+", ((string?[])[ctrl ? "Ctrl" : null, alt ? "Alt" : null, shift ? "Shift" : null, cmd ? "Cmd" : null, name]).Where(x => x is not null));
    }
}
