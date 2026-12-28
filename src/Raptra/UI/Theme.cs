using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using Raptra.Agent;
using Raptra.Native;
using Microsoft.Win32;

namespace Raptra.UI;

public static class Skin
{
    public static bool Dark { get; private set; }
    public static event Action? Changed;

    static bool WindowsIsDark(string value) { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue(value) is int and 0; }
    public static bool TaskbarDark => WindowsIsDark("SystemUsesLightTheme");

    public static void Apply(string choice)
    {
        Dark = choice switch { "Dark" => true, "Light" => false, _ => WindowsIsDark("AppsUseLightTheme") };
        var r = Application.Current.Resources;
        foreach (var (name, light, dark) in Palette.All) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Dark ? dark : light)); b.Freeze(); r[name] = b; }
        Changed?.Invoke();
        foreach (Window w in Application.Current.Windows) Dress(w);
    }

    public static Brush Brush(string name) => (Brush)Application.Current.Resources[name];
    public static Color Color(string name) => ((SolidColorBrush)Brush(name)).Color;

        static bool _seen;
    /// Off: the deck, Settings and the other windows are left out of every screenshot, like the companion.
    public static void SeenByModel(bool on) { _seen = on; foreach (Window w in Application.Current.Windows) Dress(w); }

    public static void Dress(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == 0 || w is FloatingWindow) return;
        Win32.SetWindowDisplayAffinity(h, _seen ? 0u : 0x11u);
        if (w.AllowsTransparency) return;
        var dark = Dark ? 1 : 0;
        Win32.DwmSetWindowAttribute(h, 20, ref dark, 4);
        // Sharp corners, and a line around it in the colour of the brand.
        var square = 1;
        Win32.DwmSetWindowAttribute(h, 33, ref square, 4);
        var c = Color("Mark");
        var line = Dark ? c.R / 4 | c.G / 4 << 8 | c.B / 4 << 16 : 0x8E958C;
        Win32.DwmSetWindowAttribute(h, 34, ref line, 4);
    }
}

/// Status to its colour, and small value converters for the screens.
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
