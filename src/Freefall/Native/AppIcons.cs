using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Freefall.Native;

/// The picture Windows shows for an app in the Start menu.
public static class AppIcons
{
    [StructLayout(LayoutKind.Sequential)] struct Edge { public int X, Y; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory { [PreserveSig] int GetImage(Edge size, int flags, out nint bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IFactory? item);
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important; }
    [DllImport("gdi32.dll")] static extern int GetDIBits(nint dc, nint bitmap, uint first, uint lines, byte[] bits, ref Info info, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    const int IconOnly = 4;

    /// PNG files, one for each path, null where Windows has none. The shell wants a thread of its own kind.
    public static byte[]?[] Of(IReadOnlyList<string> paths, int edge)
    {
        var o = new byte[]?[paths.Count];
        var t = new Thread(() => { for (var i = 0; i < paths.Count; i++) o[i] = One(paths[i], edge); }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(8000);
        return [.. o];
    }

    static byte[]? One(string path, int edge)
    {
        nint bitmap = 0;
        try
        {
            if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + path, 0, typeof(IFactory).GUID, out var item) != 0 || item is null) return null;
            var got = item.GetImage(new() { X = edge, Y = edge }, IconOnly, out bitmap);
            Marshal.ReleaseComObject(item);
            if (got != 0 || bitmap == 0) return null;
            var info = new Info { Size = 40, Width = edge, Height = -edge, Planes = 1, Bits = 32 };
            var bits = new byte[edge * edge * 4];
            var dc = GetDC(0);
            var lines = GetDIBits(dc, bitmap, 0, (uint)edge, bits, ref info, 0);
            _ = ReleaseDC(0, dc);
            if (lines == 0) return null;
            // An old icon without transparency: nothing of it would be seen.
            var clear = true;
            for (var i = 3; i < bits.Length && clear; i += 4) clear = bits[i] == 0;
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(edge, edge, 96, 96, clear ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null, bits, edge * 4)));
            using var m = new MemoryStream();
            png.Save(m);
            return m.ToArray();
        }
        catch (Exception e) when (e is COMException or InvalidCastException or IOException or NotSupportedException or ArgumentException) { return null; }
        finally { if (bitmap != 0) DeleteObject(bitmap); }
    }
}
