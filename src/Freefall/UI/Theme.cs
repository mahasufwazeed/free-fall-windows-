using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using Freefall.Agent;
using Freefall.Native;
using Microsoft.Win32;

namespace Freefall.UI;

public static class Theme
{
    public static bool Dark { get; private set; }
    public static event Action? Changed;

    static bool WindowsIsDark(string value) { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue(value) is int and 0; }
    public static bool TaskbarDark => WindowsIsDark("SystemUsesLightTheme");

    public static void Apply(string choice)
    {
        Dark = choice switch { "Dark" => true, "Light" => false, _ => WindowsIsDark("AppsUseLightTheme") };
        var r = Application.Current.Resources;
        void B(string name, string light, string dark) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark ? dark : light)); b.Freeze(); r[name] = b; }
        B("Ink", "#15171C", "#F3F4F7");
        B("Ink2", "#555B67", "#A9AEBA");
        B("Ink3", "#6E7480", "#858B98");
        B("Surface", "#FFFFFF", "#1D1F26");
        B("Sunken", "#F2F3F5", "#15171C");
        B("Raised", "#FBFBFC", "#282B34");
        B("Chosen", "#FFFFFF", "#333742");
        B("Edge", "#1F15171C", "#24FFFFFF");
        B("Accent", "#D9441A", "#DB4718"); // white text on it stays readable
        B("AccentText", "#C23A12", "#FF8A63");
        B("Canopy", "#FF6233", "#FF7246");
        B("Sky", "#2F6FE0", "#7EAFFF");
        B("Hold", "#A86F00", "#FFBB2E");
        B("Landed", "#127A50", "#38C98B");
        B("Cutaway", "#C4264A", "#FF6E8A");
        Changed?.Invoke();
        foreach (Window w in Application.Current.Windows) Dress(w);
    }

    public static Brush Brush(string name) => (Brush)Application.Current.Resources[name];
    public static Color Color(string name) => ((SolidColorBrush)Brush(name)).Color;

    /// Windows 11 corners and a title bar that matches.
    static bool _seen;
    /// Off: the panel, Settings and the other windows are left out of every screenshot, like the buddy.
    public static void SeenByModel(bool on) { _seen = on; foreach (Window w in Application.Current.Windows) Dress(w); }

    public static void Dress(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == 0 || w.AllowsTransparency) return;
        Win32.SetWindowDisplayAffinity(h, _seen ? 0u : 0x11u);
        var dark = Dark ? 1 : 0;
        Win32.DwmSetWindowAttribute(h, 20, ref dark, 4);
        var round = 2;
        Win32.DwmSetWindowAttribute(h, 33, ref round, 4);
        var c = Color("Surface");
        var bar = c.R | c.G << 8 | c.B << 16;
        Win32.DwmSetWindowAttribute(h, 35, ref bar, 4);
    }
}

/// Status to its colour, and small value converters for the panels.
public sealed class Show : IValueConverter
{
    /// Parameter "not" inverts. True, a non-empty text or any object shows.
    public object Convert(object? v, Type t, object? p, CultureInfo c)
    {
        var on = v switch { bool b => b, string s => s.Length > 0, int n => n > 0, null => false, _ => true };
        return on != (p as string == "not") ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public static class StatusLook
{
    public static string BrushOf(Status s, Link link) => s switch
    {
        Status.Waiting or Status.Paused => "Hold", Status.Error => "Cutaway", Status.Done => "Landed",
        Status.Listening or Status.Thinking or Status.Working => "Canopy",
        _ => link switch { Link.Connected => "Landed", Link.Connecting => "Hold", Link.Problem => "Cutaway", _ => "Ink3" },
    };
}
