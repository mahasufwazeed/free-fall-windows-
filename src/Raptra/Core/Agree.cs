using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Two ears for one sentence that came over a phone line: the one that only knows commands always finds one that fits
/// somehow, and is sure of it when the sound is not perfect. The other one writes down whatever was said. What both of
/// them heard was said.
public static class Agree
{
    static readonly Regex Word = new(@"[\p{L}\p{M}\d]+");
    public static bool Fits(string command, string written)
    {
        string[] Words(string s) => [.. Word.Matches(s.ToLowerInvariant()).Select(m => m.Value)];
        var (a, b) = (Words(command), Words(written));
        if (a.Length == 0 || b.Length == 0) return false;
        var alike = Alike(string.Concat(a), string.Concat(b));
        // "Volume forty" is written "volume 40"
        return alike >= 0.65 || (alike >= 0.45 && a.Length <= b.Length + 1 && a.Count(b.Contains) * 2 >= a.Length && b.Length <= a.Length + 1);
    }
    /// 1: the same letters. 0: nothing in common.
    static double Alike(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var (last, left) = (row[0], row[0] = i);
            for (var k = 1; k <= b.Length; k++) (last, left) = (row[k], row[k] = Math.Min(Math.Min(row[k], left) + 1, last + (a[i - 1] == b[k - 1] ? 0 : 1)));
        }
        return 1 - row[b.Length] / (double)Math.Max(a.Length, b.Length);
    }
}
