using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Raptra.Core;

public enum Mode { DryRun, Background, Drive, Guide }

public static class Modes
{
    public static string Wire(this Mode m) => m switch { Mode.DryRun => "dry-run", Mode.Background => "background", Mode.Drive => "drive", _ => "guide" };
    public static Mode? Parse(string? s) => s switch { "dry-run" => Mode.DryRun, "background" => Mode.Background, "drive" => Mode.Drive, "guide" => Mode.Guide, _ => null };
    /// The names on the screen. What goes over the wire keeps the brain's own words.
    public static string Title(this Mode m) => m switch { Mode.DryRun => "Scout", Mode.Background => "Shadow", Mode.Drive => "Strike", _ => "Coach" };
    public static string Note(this Mode m) => m switch
    {
        Mode.DryRun => "Looks and plans every step. Touches nothing.",
        Mode.Background => "Works inside apps, unseen. Your mouse and keyboard stay yours.",
        Mode.Drive => "Takes the real mouse and keyboard. Esc twice stops it.",
        _ => "Shows you where and why. The clicks are yours.",
    };
}

public enum MediaKind : byte { Screen = 1, MicPcm = 2, VoicePcm = 3 }

public static class Media
{
    public const int HeaderSize = 13, SampleRate = 24000;

    public static byte[] Pack(MediaKind kind, double ts, uint seq, ReadOnlySpan<byte> payload)
    {
        var b = new byte[HeaderSize + payload.Length];
        b[0] = (byte)kind;
        BinaryPrimitives.WriteDoubleBigEndian(b.AsSpan(1), ts);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(9), seq);
        payload.CopyTo(b.AsSpan(HeaderSize));
        return b;
    }

    public static bool TryUnpack(byte[] b, out MediaKind kind, out uint seq, out ReadOnlyMemory<byte> payload)
    {
        kind = default; seq = 0; payload = default;
        if (b.Length < HeaderSize || b[0] is < 1 or > 3) return false;
        kind = (MediaKind)b[0];
        seq = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(9));
        payload = b.AsMemory(HeaderSize);
        return true;
    }
}

public static class Wire
{
    static readonly JsonSerializerOptions Compact = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Envelope(string type, string? session, double ts, JsonObject data) => new JsonObject
    {
        ["type"] = type, ["id"] = "c_" + Guid.NewGuid().ToString("N"), ["session"] = session, ["ts"] = Math.Max(0, ts), ["data"] = data,
    }.ToJsonString(Compact);

    public static string Str(this JsonElement e, string name, string fallback = "") =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!, JsonValueKind.Number => v.GetRawText(), _ => fallback,
        } : fallback;
    public static string? StrOrNull(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    public static double? Num(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    public static bool Flag(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    public static JsonElement? Obj(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
    public static IEnumerable<JsonElement> Items(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];
}

/// Proves both ways, without sending the secret, that this app and the brain it
/// started belong together. Until the brain has answered, nothing else is sent.
public static class Owner
{
    public const string TokenEnv = "FREEFALL_OWNER_TOKEN";
    public static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string Proof(string token, bool brain, string nonce) => Convert.ToHexStringLower(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes($"freefall owner {(brain ? "brain" : "app")}\n{nonce}")));
    public static bool Matches(string? a, string b) =>
        a is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}

/// One command as it arrived.
public sealed record WireCommand(string Id, string Raw, uint? FrameSeq, Mode? Mode, string? Table, int? ElementN, bool AxOnly, bool Confirmed, string? ImagePng)
{
    public static WireCommand From(JsonElement e)
    {
        var el = e.Obj("element");
        return new(e.Str("cmd_id"), e.Str("line"), (uint?)(e.Num("frame_seq") ?? e.Num("seq")), Modes.Parse(e.StrOrNull("mode")),
            el?.StrOrNull("table"), (int?)el?.Num("n"), e.Flag("ax_only"), e.Flag("confirmed"), e.Obj("image")?.StrOrNull("png"));
    }
}

public sealed record CommandResult(string Id, bool Ok, double At, string? Error, JsonObject? Observed)
{
    public JsonObject ToJson()
    {
        var o = new JsonObject { ["cmd_id"] = Id, ["ok"] = Ok, ["at"] = At };
        if (Error is not null) o["error"] = Error;
        if (Observed is not null) o["observed"] = Observed;
        return o;
    }
}
