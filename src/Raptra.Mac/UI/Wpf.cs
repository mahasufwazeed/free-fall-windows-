// What the windows of the PC say in the words of WPF, said to Avalonia. Only what they use.
global using AutomationProperties = Raptra.UI.Names;
global using Brush = Avalonia.Media.IBrush;
global using Application = Raptra.UI.TheApp;
global using ColorConverter = Raptra.UI.Colours;
global using CompositionTarget = Raptra.UI.Frames;
global using DrawingContext = Raptra.UI.Drawing;
global using FontWeights = Raptra.UI.Weights;
global using FontStyles = Raptra.UI.Styles;
global using FontStretches = Raptra.UI.Stretches;
global using FormattedText = Raptra.UI.Lettering;
global using FrameworkElement = Avalonia.Controls.Control;
global using ImageSource = Avalonia.Media.IImage;
global using ListBoxItem = Raptra.UI.RailItem;
global using TextBox = Raptra.UI.Field;
global using PasswordBox = Raptra.UI.SecretBox;
global using PenLineCap = Avalonia.Media.PenLineCap;
global using StreamGeometry = Raptra.UI.Outline;
global using Style = Avalonia.Styling.ControlTheme;
global using SystemParameters = Raptra.UI.Habits;
global using UIElement = Avalonia.Controls.Control;
global using Visibility = Raptra.UI.Seen;
global using Win32 = Raptra.Native.Desktop;
global using Window = Raptra.UI.Pane;

// The files begin with these names. Here they only have to exist.
namespace System.Windows { file class None; }
namespace System.Windows.Automation { file class None; }
namespace System.Windows.Controls { file class None; }
namespace System.Windows.Controls.Primitives { file class None; }
namespace System.Windows.Input { file class None; }
namespace System.Windows.Interop { file class None; }
namespace System.Windows.Media { file class None; }
namespace System.Windows.Media.Effects { file class None; }
namespace System.Windows.Media.Imaging { file class None; }
namespace System.Windows.Shapes { file class None; }
namespace System.Windows.Threading { file class None; }

namespace Raptra.UI
{
    public enum Seen { Visible, Hidden, Collapsed }

    static class Words
    {
        extension(StyledElement e)
        {
            public Style? Style { get => e.Theme; set => e.Theme = value; }
            public void SetResourceReference(AvaloniaProperty p, string key) => e.Bind(p, e.GetResourceObservable(key));
        }
        extension(Control c)
        {
            /// Hidden keeps its place, as in WPF.
            public Visibility Visibility
            {
                get => !c.IsVisible ? Seen.Collapsed : c.Classes.Contains("away") ? Seen.Hidden : Seen.Visible;
                set { c.IsVisible = value != Seen.Collapsed; c.Classes.Set("away", value == Seen.Hidden); }
            }
            public object? ToolTip { get => Avalonia.Controls.ToolTip.GetTip(c); set => Avalonia.Controls.ToolTip.SetTip(c, value is string s ? Core.Host.Here(s) : value); }
        }
        public static void BeginInvoke(this Dispatcher d, Action a, DispatcherPriority p = default) => d.Post(a, p);
        extension(Point p) { public double Length => Math.Sqrt(p.X * p.X + p.Y * p.Y); }
        extension(Avalonia.Media.Geometry g) { public void Freeze() { } }
        extension(SolidColorBrush b) { public void Freeze() { } }
        extension(Pen p) { public void Freeze() { } }
        extension(Rect r)
        {
            public static Rect Offset(Rect a, Vector by) => a.Translate(by);
            public static Rect Inflate(Rect a, double w, double h) => a.Inflate(new Thickness(w, h));
            public bool IntersectsWith(Rect o) => r.Intersects(o);
        }
    }

    public static class Weights { public static readonly FontWeight Normal = FontWeight.Normal, SemiBold = FontWeight.SemiBold, Bold = FontWeight.Bold; }
    public static class Styles { public const FontStyle Normal = FontStyle.Normal; }
    public static class Stretches { public const FontStretch Normal = FontStretch.Normal; }
    public static class Colours { public static object ConvertFromString(string s) => Color.Parse(s); }
    public static class Habits { public static bool ClientAreaAnimation => true; }

    /// Before each picture of the screen, as long as somebody listens.
    public static class Frames
    {
        static readonly DispatcherTimer Clock = Make();
        static EventHandler? _all;
        static DispatcherTimer Make() { var t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) }; t.Tick += (s, e) => _all?.Invoke(s, e); return t; }
        public static event EventHandler Rendering { add { _all += value; Clock.Start(); } remove { _all -= value; if (_all is null) Clock.Stop(); } }
    }

    public sealed class Outline : Avalonia.Media.StreamGeometry
    {
        public new Way Open() => new(base.Open());
        public sealed class Way(StreamGeometryContext c) : IDisposable
        {
            bool _open, _close;
            void End() { if (_open) c.EndFigure(_close); _open = false; }
            public void BeginFigure(Point p, bool filled, bool closed) { End(); c.BeginFigure(p, filled); (_open, _close) = (true, closed); }
            public void LineTo(Point p, bool drawn, bool smooth) => c.LineTo(p, drawn);
            public void PolyLineTo(IEnumerable<Point> all, bool drawn, bool smooth) { foreach (var p in all) c.LineTo(p, drawn); }
            public void Dispose() { End(); c.Dispose(); }
        }
    }

    public sealed class Lettering(string s, System.Globalization.CultureInfo c, FlowDirection f, Typeface t, double size, IBrush? b, double _) : Avalonia.Media.FormattedText(s, c, f, t, size, b);

    /// With Push and Pop, as the drawing code has it.
    public sealed class Drawing(Avalonia.Media.DrawingContext d)
    {
        readonly Stack<IDisposable> _on = new();
        public void PushTransform(Transform t) => _on.Push(d.PushTransform(t.Value));
        public void PushOpacity(double o) => _on.Push(d.PushOpacity(o));
        public void Pop() => _on.Pop().Dispose();
        public void DrawGeometry(IBrush? fill, IPen? line, Geometry g) => d.DrawGeometry(fill, line, g);
        public void DrawLine(IPen p, Point a, Point b) => d.DrawLine(p, a, b);
        public void DrawRectangle(IBrush? fill, IPen? line, Rect r) => d.DrawRectangle(fill, line, r);
        public void DrawRoundedRectangle(IBrush? fill, IPen? line, Rect r, double rx, double ry) => d.DrawRectangle(fill, line, r, rx, ry);
        public void DrawText(Avalonia.Media.FormattedText t, Point at) => d.DrawText(t, at);
    }

    /// Something that draws itself.
    public abstract class Drawn : Control
    {
        protected double ActualWidth => Bounds.Width;
        protected double ActualHeight => Bounds.Height;
        protected abstract void OnRender(Drawing d);
        public sealed override void Render(Avalonia.Media.DrawingContext context) => OnRender(new(context));
    }

    /// What a screen reader says, in the words of a Mac.
    public static class Names
    {
        public static void SetName(StyledElement e, string? name) => Avalonia.Automation.AutomationProperties.SetName(e, Core.Host.Here(name ?? ""));
        public static string GetName(StyledElement e) => Avalonia.Automation.AutomationProperties.GetName(e) ?? "";
        public static void SetLiveSetting(StyledElement e, AutomationLiveSetting how) => Avalonia.Automation.AutomationProperties.SetLiveSetting(e, how);
        /// The signs are letters of a font of their own. Read out they would mean nothing.
        public static void HideSigns() => TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((t, e) =>
        {
            if (e.NewValue is string { Length: 1 } s && s[0] is >= '\uE000' and <= '\uF8FF') Avalonia.Automation.AutomationProperties.SetAccessibilityView(t, AccessibilityView.Raw);
        });
    }
    /// A row that can also be pressed. Without that a screen reader sees it and cannot choose it.
    public sealed class RailItem : Avalonia.Controls.ListBoxItem
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.ListBoxItem);
        protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        sealed class Peer(RailItem i) : Avalonia.Automation.Peers.ListItemAutomationPeer(i), Avalonia.Automation.Provider.IInvokeProvider { public void Invoke() => Select(); }
    }

    /// A text field. An empty one says "", not nothing.
    public class Field : Avalonia.Controls.TextBox
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.TextBox);
        public new static readonly StyledProperty<string?> TextProperty = Avalonia.Controls.TextBox.TextProperty;
        public new string Text { get => base.Text ?? ""; set => base.Text = value; }
        public bool IsKeyboardFocused => IsFocused;
        public ScrollBarVisibility VerticalScrollBarVisibility { set => ScrollViewer.SetVerticalScrollBarVisibility(this, value); }
    }

    /// For passwords and keys: shows dots, and macOS keeps the keyboard to it.
    public sealed class SecretBox : Field
    {
        public SecretBox() { PasswordChar = '•'; TextChanged += (_, _) => PasswordChanged?.Invoke(this, new RoutedEventArgs()); }
        public string Password => Text;
        public event EventHandler<RoutedEventArgs>? PasswordChanged;
    }

    public static class Clip
    {
        static Avalonia.Input.Platform.IClipboard? Board => TheApp.Windows.Select(w => w.Clipboard).FirstOrDefault(c => c is not null);
        public static bool Put(string text) { if (Board is not { } b) return false; Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(b, text); return true; }
        public static void SetPicture(byte[] png) { if (Board is { } b) Avalonia.Input.Platform.ClipboardExtensions.SetBitmapAsync(b, new(new System.IO.MemoryStream(png))); }
    }

    /// The program as a whole.
    public static class TheApp
    {
        public static class Current
        {
            public static readonly Look Resources = new();
            public static IReadOnlyList<Pane> Windows => TheApp.Windows;
            public static Dispatcher Dispatcher => Dispatcher.UIThread;
            public static void Shutdown() => End?.Invoke();
        }
        public static Action? End;
        internal static readonly List<Pane> Windows = [];
        public sealed class Look
        {
            public object? this[string key]
            {
                get => Avalonia.Application.Current!.TryGetResource(key, null, out var v) ? v : null;
                set => Avalonia.Application.Current!.Resources[key] = value;
            }
        }
    }

    /// A window, with the names WPF has for a few things.
    public class Pane : Avalonia.Controls.Window
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.Window);
        public Pane()
        {
            TheApp.Windows.Add(this);
            Opened += (_, _) => { if (_made) return; _made = true; Number = (nint)Native.Lib.Own(TryGetPlatformHandle()?.Handle ?? 0, Kind); SourceInitialized?.Invoke(this, EventArgs.Empty); };
            Closed += (_, _) => TheApp.Windows.Remove(this);
            PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) IsVisibleChanged?.Invoke(this, EventArgs.Empty); if (e.Property == WindowStateProperty) StateChanged?.Invoke(this, EventArgs.Empty); };
        }
        bool _made;
        /// See raptra_own.
        protected virtual int Kind => 0;
        /// The number macOS gives it. 0: it was not shown yet.
        public nint Number { get; private set; }
        public event EventHandler? SourceInitialized, IsVisibleChanged, StateChanged;
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        public bool IsMouseOver => IsPointerOver;
        public double Left { get => Position.X; set => Position = Position.WithX((int)Math.Round(value)); }
        public double Top { get => Position.Y; set => Position = Position.WithY((int)Math.Round(value)); }
    }
}
