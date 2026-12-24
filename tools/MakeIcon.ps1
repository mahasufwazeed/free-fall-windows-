# Draws the Freefall drop mark and writes Assets\freefall.ico (16 to 256 px) and Assets\drop.png.
param([string]$Out = (Join-Path $PSScriptRoot '..\src\Freefall\Assets'))
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO;
public static class Mark {
  public static Bitmap Draw(int s, bool tile) {
    var b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(b)) {
      g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      float k = s / 28f;
      if (tile) {
        using (var p = Round(new RectangleF(0, 0, s, s), s * 0.23f))
        using (var br = new LinearGradientBrush(new RectangleF(0, -1, s, s + 2), Color.FromArgb(0x8D, 0xB3, 0xEC), Color.FromArgb(0xF4, 0xA2, 0x7C), 90f)) {
          br.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .45f, .75f, 1f }, Colors = new[] { Color.FromArgb(0x5E, 0x9B, 0xFF), Color.FromArgb(0xB4, 0xCB, 0xF0), Color.FromArgb(0xF6, 0xC9, 0xA8), Color.FromArgb(0xF4, 0xA2, 0x7C) } };
          g.FillPath(br, p);
        }
        g.TranslateTransform(s * 0.10f, s * 0.10f); k *= 0.88f;
      }
      using (var p = new GraphicsPath()) {
        // Tip at (3,3), then the round body: centre (16,16), radius 9.
        double a1 = Math.Atan2(7.34 - 16, 18.43 - 16) * 180 / Math.PI, a2 = Math.Atan2(18.43 - 16, 7.34 - 16) * 180 / Math.PI;
        p.AddLine(3 * k, 3 * k, 18.43f * k, 7.34f * k);
        p.AddArc(7 * k, 7 * k, 18 * k, 18 * k, (float)a1, (float)(a2 - a1));
        p.CloseFigure();
        using (var pen = new Pen(Color.White, (tile ? 3.4f : 3.2f) * k) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
        using (var br = new LinearGradientBrush(new PointF(3 * k, 3 * k), new PointF(24 * k, 24 * k), Color.FromArgb(0xFF, 0x8F, 0x61), Color.FromArgb(0xE3, 0x4A, 0x1C))) {
          br.InterpolationColors = new ColorBlend { Positions = new[] { 0f, .5f, 1f }, Colors = new[] { Color.FromArgb(0xFF, 0x8F, 0x61), Color.FromArgb(0xFF, 0x62, 0x33), Color.FromArgb(0xE3, 0x4A, 0x1C) } };
          g.FillPath(br, p);
        }
      }
    }
    return b;
  }
  static GraphicsPath Round(RectangleF r, float d) { d *= 2; var p = new GraphicsPath(); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p; }
  public static void Ico(string path, bool tile) {
    int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
    var imgs = new List<byte[]>();
    foreach (var s in sizes) using (var b = Draw(s, tile && s >= 32)) using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); imgs.Add(m.ToArray()); }
    using (var w = new BinaryWriter(File.Create(path))) {
      w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
      int off = 6 + 16 * sizes.Length;
      for (int i = 0; i < sizes.Length; i++) { byte d = (byte)(sizes[i] == 256 ? 0 : sizes[i]); w.Write(d); w.Write(d); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(imgs[i].Length); w.Write(off); off += imgs[i].Length; }
      foreach (var i in imgs) w.Write(i);
    }
  }
}
'@
$Out = (Resolve-Path $Out).Path
[Mark]::Ico("$Out\freefall.ico", $true)
$b = [Mark]::Draw(256, $true); $b.Save("$Out\logo.png"); $b.Dispose()
