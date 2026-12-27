using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Freefall.Core;

/// One app of the Start menu. `Id` is what the phone knows it by, `Path` what Windows starts it by. The path stays here:
/// a phone can only name something that is in the list, never a file or a command of its own.
public sealed record AppEntry(string Id, string Name, string Path);

public static partial class AppList
{
    public const int Most = 600;

    /// The same app has the same id on every day and after every update of its version.
    public static string IdOf(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.Trim().ToLowerInvariant())).AsSpan(0, 8)).ToLowerInvariant();
    public static bool IsId(string s) => s.Length == 16 && s.All(char.IsAsciiHexDigitLower);

    /// What a person would call an app, by name. The Start menu lists web pages, manuals and uninstallers as well.
    public static List<AppEntry> Of(IEnumerable<(string Name, string Path)> all) =>
    [
        .. all.Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.Path) && !a.Path.Contains("://") && !Paper().IsMatch(a.Path) && !Remover().IsMatch(a.Name))
            .Select(a => new AppEntry(IdOf(a.Path), Clean(a.Name), a.Path)).DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).Take(Most)
    ];

    static string Clean(string s) { s = string.Join(' ', new string([.. s.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries)); return s.Length <= 60 ? s : s[..59] + "…"; }

    [GeneratedRegex(@"\.(?:txt|html?|chm|pdf|url|rtf|md|ini|xml|docx?)$", RegexOptions.IgnoreCase)] private static partial Regex Paper();
    [GeneratedRegex(@"^(?:remove|deinstall\w*) |\buninstall", RegexOptions.IgnoreCase)] private static partial Regex Remover();
}
