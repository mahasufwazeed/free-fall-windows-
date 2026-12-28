using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Raptra.Agent;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.UI;

/// The command deck: one line to say what to do, on the left how Raptra works, on the right what happens. It opens in the
/// middle of the screen, a little below the top, on the display that is in use.
public partial class Deck : Window
{
    /// Dragged by the user: it stays there until it opens again.
    bool _moved;
    /// The display it opened on: the one with the pointer.
    DisplayInfo? _on;
    DateTime _hidden;

    public Deck(AppState app)
    {
        InitializeComponent();
        DataContext = _app = app;
        Build();
        Head.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { _moved = true; DragMove(); } };
        Deactivated += (_, _) => { if (!_pinned) Conceal(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Conceal(); e.Handled = true; } };
        Mic.PreviewMouseLeftButtonDown += (_, e) => { Mic.CaptureMouse(); _app.TalkDown(); e.Handled = true; };
        Mic.PreviewMouseLeftButtonUp += (_, e) => { Mic.ReleaseMouseCapture(); _app.TalkUp(); e.Handled = true; };
        Mic.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && !e.IsRepeat) _app.TalkDown(); if (e.Key == Key.Space) e.Handled = true; };
        Mic.PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) { _app.TalkUp(); e.Handled = true; } };
        SizeChanged += (_, _) => Place();
        SourceInitialized += (_, _) =>
        {
            Skin.Dress(this);
            // Never a taskbar or Alt+Tab entry.
            var h = new WindowInteropHelper(this).Handle;
            Win32.SetWindowLongPtrW(h, -20, Win32.GetWindowLongPtrW(h, -20) | 0x80);
        };
        Sync();
    }

    bool _pinned;
    /// Keeps it open while the user is guided to it.
    public void Pin(bool on) => _pinned = on;

    /// A click on the icon takes the focus from an open panel, which closes it: that click must not open it again.
    public void Toggle(bool keys = false) { if (IsVisible && !IsActive && _quiet is not null) Reveal(); else if (IsVisible || (!keys && (DateTime.UtcNow - _hidden).TotalMilliseconds < 250)) Conceal(); else Reveal(); }

    public void Reveal()
    {
        if (_app.Locks.Any) return;
        Loud();
        _app.GetReady();
        Sync();
        Small(false);
        _moved = false;
        _on = null;
        Show();
        Place();
        Activate();
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Ask.Focus();
    }
    void Conceal() { Loud(); if (!IsVisible) return; _hidden = DateTime.UtcNow; Hide(); }

    void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || !IsVisible) return;
        var d = _on ??= Displays.UnderPointer();
        var k = d.Scale;
        double w = ActualWidth * k, t = ActualHeight * k;
        Scroll.MaxHeight = Math.Max(220, d.Work.H / k * 0.86 - 250);
        if (_moved) return;
        var y = Math.Min(d.Work.Y + d.Work.H * 0.11, d.Work.Bottom - t);
        Win32.SetWindowPos(h, 0, (int)(d.Work.X + (d.Work.W - w) / 2), (int)Math.Max(d.Work.Y, y), 0, 0, 0x0001 | 0x0004 | 0x0010);
    }
}
