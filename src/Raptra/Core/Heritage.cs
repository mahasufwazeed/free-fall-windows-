using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Raptra.Native;

namespace Raptra.Core;

/// This app had another name before version 1.0. Who used it then finds everything again: settings, history, memory,
/// workflows, alarms, saved keys and connected phones. It is copied once, at the very first start. The old copies go when
/// the old program has gone and only if nothing changed in them since, so that "Forget everything" keeps its promise.
public static class Heritage
{
    const string OldName = "Freefall", Note = "moved.json";
    static readonly string[] Files = ["settings.json", "history.json", "memory.jsonl", "memory.copy.jsonl", "memory.damaged.jsonl", "memory.json", "alarms.json", "workflows.json", "unfinished.json"];
    /// Settings that are called something else now.
    static readonly (string Was, string Is)[] Renamed = [("ShowBuddy", "ShowCompanion"), ("BuddySpeed", "CompanionSpeed"), ("ModelSeesFreefall", "ModelSeesRaptra")];

    static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;

    /// Before anything else is read. A folder or a set of keys of one's own (tests, portable use) stays apart from it,
    /// unless RAPTRA_OLD_DATA and RAPTRA_OLD_VAULT say where the old ones are.
    public static void Begin()
    {
        var own = Env("RAPTRA_DATA") is null;
        var from = own ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), OldName) : Env("RAPTRA_OLD_DATA");
        if (from is null || !Directory.Exists(from)) return;
        var vault = own && Env("RAPTRA_VAULT") is null ? OldName : Env("RAPTRA_OLD_VAULT");
        try
        {
            var moved = Move(from, Paths.Data, vault);
            if (moved > 0) Log.Write($"moved in: {moved} things from the time before the new name");
            if (own && Gone() && Clear(from, Paths.Data, vault) is > 0 and var n) Log.Write($"moved in: {n} old copies removed");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { Log.Write($"moving in: {e.Message}"); }
    }

    static bool Gone()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\FreefallForWindows");
        return k?.GetValue("InstallLocation") is not string p || !File.Exists(Path.Combine(p, "Freefall.exe"));
    }

    static string Sum(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

    /// How many files and keys were taken over. Nothing happens where Raptra has settings already.
    public static int Move(string from, string to, string? vault)
    {
        if (File.Exists(Path.Combine(to, "settings.json")) || File.Exists(Path.Combine(to, Note)) || !File.Exists(Path.Combine(from, "settings.json"))) return 0;
        var had = new JsonObject();
        // The settings come last: while they are missing, a start that was cut short begins again.
        foreach (var name in Files.Reverse())
        {
            var was = Path.Combine(from, name);
            if (!File.Exists(was)) continue;
            had[name] = Sum(was);
            if (name == "settings.json") continue;
            File.Copy(was, Path.Combine(to, name), true);
            if (Sum(Path.Combine(to, name)) != (string?)had[name]) throw new IOException($"{name} did not arrive whole");
        }
        var keys = new JsonArray();
        if (vault is not null)
            foreach (var name in KeyVault.Names(vault))
                if (KeyVault.Read(name, vault) is { Length: > 0 } key && (KeyVault.Has(name) || KeyVault.Save(name, key) && KeyVault.Read(name) == key)) keys.Add(name);
        Paths.WriteAtomic(Path.Combine(to, Note), new JsonObject { ["files"] = had, ["keys"] = keys.DeepClone() }.ToJsonString());
        var settings = File.ReadAllText(Path.Combine(from, "settings.json"));
        Paths.WriteAtomic(Path.Combine(to, "settings.json"), Translate(settings));
        return had.Count + keys.Count;
    }

    public static string Translate(string settings)
    {
        if (JsonNode.Parse(settings) is not JsonObject o) return settings;
        foreach (var (was, now) in Renamed)
            if (o[was] is { } v && o[now] is null) { o.Remove(was); o[now] = v; }
        return o.ToJsonString(new() { WriteIndented = true });
    }

    /// The old copies of what was taken over. A file that is not as it was then belongs to somebody who still uses it.
    public static int Clear(string from, string to, string? vault)
    {
        var note = Path.Combine(to, Note);
        if (!File.Exists(note) || !File.Exists(Path.Combine(to, "settings.json")) || JsonNode.Parse(File.ReadAllText(note)) is not JsonObject o) return 0;
        var n = 0;
        foreach (var (name, sum) in o["files"]?.AsObject() ?? [])
            if (Files.Contains(name) && Path.Combine(from, name) is var f && File.Exists(f) && Sum(f) == (string?)sum) { File.Delete(f); n++; }
        if (vault is not null)
            foreach (var name in (o["keys"]?.AsArray() ?? []).Select(k => (string?)k ?? "").Where(k => k.Length > 0).ToList())
                if (KeyVault.Read(name, vault) is not null) { KeyVault.Delete(name, vault); n++; }
        // What the old program wrote for itself only.
        if (!File.Exists(Path.Combine(from, "settings.json")))
            foreach (var name in (string[])["freefall.log", "freefall.log.1", "running.txt"]) File.Delete(Path.Combine(from, name));
        if (Directory.Exists(from) && !Directory.EnumerateFileSystemEntries(from).Any()) Directory.Delete(from);
        File.Delete(note);
        return n;
    }
}
