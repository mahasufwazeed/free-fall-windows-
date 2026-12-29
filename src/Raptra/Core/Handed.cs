using System.IO;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// What can be done with files from the phone without a model.
public enum FileJob { Keep, Open, Copy, Print, Move }

/// Orders about files that came along with them, such as “print this” or “put it on the desktop”. Anything else is for the model.
public static partial class Handed
{
    /// The files the user sent last, in the order the model counts them. The lines of the model name them by number only, so no
    /// page it reads can talk it into another file.
    public static volatile IReadOnlyList<(string Path, string Name)> Now = [];

    const string It = @"(?:it|this|that|them|these|those|(?:(?:this|that|the|these|those|my|all(?: the)?)\s+)?(?:files?|photos?|pictures?|images?|videos?|films?|documents?|pdfs?|letters?|attachments?))";
    const string Lead = @"^(?:please\s+|can you\s+|could you\s+|just\s+)*";
    const string End = @"(?:\s+please|\s+now|\s+for me)*[.!]*$";
    [GeneratedRegex(Lead + @"(?:open|show|display|play|view)(?:\s+me)?(?:\s+" + It + @")?(?:\s+(?:up|here))?(?:\s+on\s+(?:the|my)\s+(?:pc|computer|laptop|screen|mac))?" + End, RegexOptions.IgnoreCase)] private static partial Regex Opens();
    [GeneratedRegex(Lead + @"copy(?:\s+" + It + @")?(?:\s+(?:to|into|on|onto)\s+(?:the\s+)?clipboard)?" + End, RegexOptions.IgnoreCase)] private static partial Regex Copies();
    [GeneratedRegex(Lead + @"print(?:\s+out)?(?:\s+" + It + @")?(?:\s+out)?" + End, RegexOptions.IgnoreCase)] private static partial Regex Prints();
    [GeneratedRegex(Lead + @"(?:save|keep|store|put|move|send|copy|place|download)(?:\s+" + It + @")?(?:\s+(?:to|in|into|on|onto)\s+(?:the\s+|my\s+)?(?<where>desktop|documents?|pictures|photos|videos|music|downloads)(?:\s+folder)?)" + End, RegexOptions.IgnoreCase)] private static partial Regex Moves();
    [GeneratedRegex(Lead + @"(?:save|keep|store|download)(?:\s+" + It + @")?(?:\s+on\s+(?:the|my)\s+(?:pc|computer|laptop|mac))?" + End, RegexOptions.IgnoreCase)] private static partial Regex Keeps();
    // Tamil, as it is spoken and as it is written
    [GeneratedRegex(@"^(?:இதை|இத|இந்த\s+\S+|அதை|அத)?\s*(?:ஓபன் பண்ணு|ஓப்பன் பண்ணு|திற|திறக்கவும்|காட்டு|open பண்ணு|open pannu)[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex OpensTa();
    [GeneratedRegex(@"^(?:இதை|இத|இந்த\s+\S+|அதை|அத)?\s*(?:பிரிண்ட் பண்ணு|பிரிண்ட் எடு|அச்சிடு|print பண்ணு|print pannu)[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex PrintsTa();
    [GeneratedRegex(@"^(?:இதை|இத|இந்த\s+\S+|அதை|அத)?\s*(?:சேவ் பண்ணு|சேமி|சேமிக்கவும்|வச்சுக்கோ|வைத்துக்கொள்|save பண்ணு|save pannu)[.!]*$", RegexOptions.IgnoreCase)] private static partial Regex KeepsTa();

    /// Null: that is for the model.
    public static (FileJob What, string Where)? Read(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return (FileJob.Keep, "");
        if (t.Length > 90) return null;
        if (Moves().Match(t) is { Success: true } m) return (FileJob.Move, m.Groups["where"].Value.ToLowerInvariant() switch { "document" => "documents", "photos" => "pictures", var w => w });
        if (Opens().IsMatch(t) || OpensTa().IsMatch(t)) return (FileJob.Open, "");
        if (Copies().IsMatch(t)) return (FileJob.Copy, "");
        if (Prints().IsMatch(t) || PrintsTa().IsMatch(t)) return (FileJob.Print, "");
        return Keeps().IsMatch(t) || KeepsTa().IsMatch(t) ? (FileJob.Keep, "") : null;
    }

    /// Where it goes. A folder that is not there yet, such as Music on a new Mac, is made.
    public static string? Folder(string where) => where switch
    {
        "desktop" => Own(Environment.SpecialFolder.DesktopDirectory), "documents" => Own(Environment.SpecialFolder.MyDocuments), "pictures" => Own(Environment.SpecialFolder.MyPictures),
        "videos" => Own(Environment.SpecialFolder.MyVideos), "music" => Own(Environment.SpecialFolder.MyMusic), "downloads" => FileNames.Downloads(), _ => null,
    } is { Length: > 0 } p ? p : null;
    static string Own(Environment.SpecialFolder f) => Environment.GetFolderPath(f, Environment.SpecialFolderOption.Create);

    /// Does it speak of something that was sent just before? “Translate it”, “what does the photo say”.
    [GeneratedRegex(@"\b(?:it|this|that|them|these|those|files?|photos?|pictures?|images?|videos?|documents?|pdf|letter|attachment|page|scan|receipt|bill|invoice)\b|இது|இதை|இத|அது|அதை|இந்த|அந்த|போட்டோ|படம்|படத்|ஃபைல்|பைல்|வீடியோ|டாக்குமெண்ட்|यह|इस|ये|फोटो|फाइल", RegexOptions.IgnoreCase)] private static partial Regex Means();
    public static bool SpeaksOfIt(string text) => Means().IsMatch(text);

    [GeneratedRegex(@"^system\s+(copy\s+)?file\s+(\d{1,2})$", RegexOptions.IgnoreCase)] private static partial Regex Line();
    /// The model's lines: open "system file 1", open "system copy file 1". Null when it is neither.
    public static (bool Copies, int N)? FromLine(string name) => Line().Match(name.Trim()) is { Success: true } m ? (m.Groups[1].Success, int.Parse(m.Groups[2].Value)) : null;

    public static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count switch { 0 => "", 1 => all[0], <= 3 => string.Join(", ", all), _ => $"{all.Count} files" };
    }
}
