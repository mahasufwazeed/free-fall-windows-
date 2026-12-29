using System.Buffers.Binary;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Raptra.Core;

/// Where a phone's browser takes messages for the Raptra page while it is closed: an address at Apple, Google, Mozilla or
/// Microsoft, and the keys that only that browser has the other half of.
public sealed record PushPlace(string Endpoint, string P256dh, string Auth)
{
    /// Only the services of the browsers themselves. A phone must not be able to send this PC anywhere else.
    public static bool Known(string endpoint) => Uri.TryCreate(endpoint, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo.Length == 0
        && (u.Host is "fcm.googleapis.com" or "updates.push.services.mozilla.com" || u.Host.EndsWith(".push.apple.com", StringComparison.Ordinal) || u.Host.EndsWith(".notify.windows.com", StringComparison.Ordinal));

    public static PushPlace? Read(JsonElement m)
    {
        var p = new PushPlace(m.Str("endpoint"), m.Str("p256dh"), m.Str("auth"));
        try { return p.Endpoint.Length <= 1000 && (Known(p.Endpoint) || Anywhere) && WebPush.Raw(p.P256dh) is { Length: 65 } k && k[0] == 4 && WebPush.Raw(p.Auth).Length == 16 ? p : null; }
        catch (FormatException) { return null; }
    }
    /// For tests, which have a service of their own.
    internal static bool Anywhere { get; set; }
}

/// A message to a browser that is closed (RFC 8030, 8291, 8292). The service that carries it sees an address and a length, never the words.
public static class WebPush
{
    static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };

    public static byte[] Raw(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').TrimEnd('=') + new string('=', (4 - s.TrimEnd('=').Length % 4) % 4));
    public static string Url(ReadOnlySpan<byte> b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// This PC's own key pair: a browser takes messages from the one it has said yes to, and from nobody else.
    public static string NewKey() { using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256); return Convert.ToBase64String(k.ExportPkcs8PrivateKey()); }
    static ECDsa Key(string key) { var k = ECDsa.Create(); k.ImportPkcs8PrivateKey(Convert.FromBase64String(key), out _); return k; }
    static byte[] Point(ECPoint q) => [4, .. q.X!, .. q.Y!];
    public static string Public(string key) { using var k = Key(key); return Url(Point(k.ExportParameters(false).Q)); }

    /// Who sends it, signed. `about`: the page this is for.
    public static string Signed(string key, string endpoint, string about, DateTimeOffset now)
    {
        var u = new Uri(endpoint);
        var body = Url("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"u8) + "." + Url(JsonSerializer.SerializeToUtf8Bytes(new { aud = $"{u.Scheme}://{u.Authority}", exp = now.AddHours(12).ToUnixTimeSeconds(), sub = about }));
        using var k = Key(key);
        return body + "." + Url(k.SignData(Encoding.ASCII.GetBytes(body), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    public static byte[] Pack(ReadOnlySpan<byte> text, PushPlace to, ECDiffieHellman? mine = null, byte[]? salt = null)
    {
        var theirs = Raw(to.P256dh);
        using var made = mine is null ? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256) : null;
        mine ??= made!;
        salt ??= RandomNumberGenerator.GetBytes(16);
        using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = theirs[1..33], Y = theirs[33..65] } });
        var own = Point(mine.ExportParameters(false).Q);
        var shared = mine.DeriveRawSecretAgreement(other.PublicKey);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, Raw(to.Auth), [.. "WebPush: info\0"u8, .. theirs, .. own]);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, key, salt);
        using var aes = new AesGcm(HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, "Content-Encoding: aes128gcm\0"u8.ToArray()), 16);
        byte[] plain = [.. text, 2];
        var o = new byte[16 + 4 + 1 + 65 + plain.Length + 16];
        salt.CopyTo(o, 0);
        BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(16), 4096);
        o[20] = 65;
        own.CopyTo(o, 21);
        aes.Encrypt(HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "Content-Encoding: nonce\0"u8.ToArray()), plain, o.AsSpan(86, plain.Length), o.AsSpan(86 + plain.Length, 16));
        return o;
    }

    /// The status the service answers with. 404 and 410: the browser does not take any more. 0: nobody was reached.
    public static async Task<int> Send(string key, PushPlace to, string about, byte[] text, int seconds)
    {
        using var r = new HttpRequestMessage(HttpMethod.Post, to.Endpoint) { Content = new ByteArrayContent(Pack(text, to)) };
        r.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        r.Content.Headers.ContentEncoding.Add("aes128gcm");
        r.Headers.TryAddWithoutValidation("Authorization", $"vapid t={Signed(key, to.Endpoint, about, DateTimeOffset.UtcNow)}, k={Public(key)}");
        r.Headers.TryAddWithoutValidation("TTL", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        r.Headers.TryAddWithoutValidation("Urgency", "high");
        try { using var a = await Http.SendAsync(r); return (int)a.StatusCode; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return 0; }
    }
}
