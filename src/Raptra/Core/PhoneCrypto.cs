using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Raptra.Core;

/// What travels between the phone and this PC. The relay in the middle is a public post office: it sees who posts how much
/// and when, never what. Every packet is sealed with AES-256-GCM; whatever does not open is thrown away unread.
///
/// Both sides hold the same secret of 32 bytes. It came from the QR code (once) and from the PC itself after that.
/// hello   (phone): 1 | phone key 65 | nonce 12 | sealed with the secret
/// welcome (PC):    2 | session 8 | PC key 65 | nonce 12 | sealed with the secret, bound to both keys
/// data    (both):  3 | session 8 | number 8 | sealed with this session's own key, one for each direction
/// note    (PC):    4 | nonce 12 | sealed with the secret. The relay keeps it for a phone that comes while the PC is not
///                  there: since when, and why. Whoever sends an old one again can only make the phone say something old.
/// The keys of a session come from both one-time keys and the secret. What was recorded earlier is worth nothing in a later
/// session, and it cannot be read afterwards, not even with the secret.
public static class PhoneCrypto
{
    public const int SecretBytes = 32, KeyBytes = 65, SessionBytes = 8;
    public const byte Hello = 1, Welcome = 2, Data = 3, Note = 4;

    /// Where a side listens at the relay: 128 bits nobody can guess, and nothing in it says whose it is.
    public static string Topic(byte[] secret, string side) => Convert.ToHexStringLower(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes($"freefall topic {side}")).AsSpan(0, 16));

    static byte[] Derive(byte[] ikm, byte[] salt, string info, int length, params byte[][] more) => HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, length, salt, [.. Encoding.UTF8.GetBytes(info), .. more.SelectMany(m => m)]);

    public static byte[] Seal(byte[] key, byte[] nonce, ReadOnlySpan<byte> plain, ReadOnlySpan<byte> bound)
    {
        var o = new byte[plain.Length + 16];
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(nonce, plain, o.AsSpan(0, plain.Length), o.AsSpan(plain.Length), bound);
        return o;
    }
    public static byte[]? Open(byte[] key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> box, ReadOnlySpan<byte> bound)
    {
        if (box.Length < 16) return null;
        var o = new byte[box.Length - 16];
        try { using var gcm = new AesGcm(key, 16); gcm.Decrypt(nonce, box[..^16], box[^16..], o, bound); return o; }
        catch (CryptographicException) { return null; }
    }

    public static byte[] SayNote(byte[] secret, byte[] about)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        return [Note, .. nonce, .. Seal(Derive(secret, [], "freefall note", 32), nonce, about, [Note])];
    }
    public static byte[]? ReadNote(byte[] secret, byte[] p) => p.Length > 1 + 12 + 16 && p[0] == Note ? Open(Derive(secret, [], "freefall note", 32), p.AsSpan(1, 12), p.AsSpan(13), [Note]) : null;

    static byte[] Public(ECDiffieHellman k) { var q = k.ExportParameters(false).Q; return [4, .. q.X!, .. q.Y!]; }
    static byte[] Agree(ECDiffieHellman mine, ReadOnlySpan<byte> theirs)
    {
        if (theirs.Length != KeyBytes || theirs[0] != 4) throw new CryptographicException("not a key");
        using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = theirs[1..33].ToArray(), Y = theirs[33..].ToArray() } }); // refuses a point that is not on the curve
        return mine.DeriveRawSecretAgreement(other.PublicKey);
    }

    /// The phone's first packet, and what it needs to understand the answer.
    public static (byte[] Packet, ECDiffieHellman Key) SayHello(byte[] secret, byte[] about)
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] head = [Hello, .. Public(key)];
        var nonce = RandomNumberGenerator.GetBytes(12);
        return ([.. head, .. nonce, .. Seal(Derive(secret, [], "freefall hello", 32), nonce, about, head)], key);
    }

    /// The PC's side of it: null when it was not said with this secret.
    public static (byte[] Packet, PhoneSession Session, byte[] About)? Answer(byte[] secret, byte[] hello, byte[] about)
    {
        if (hello.Length < 1 + KeyBytes + 12 + 16 || hello[0] != Hello) return null;
        var head = hello[..(1 + KeyBytes)];
        if (Open(Derive(secret, [], "freefall hello", 32), hello.AsSpan(head.Length, 12), hello.AsSpan(head.Length + 12), head) is not { } said) return null;
        try
        {
            using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var (phone, pc) = (head[1..], Public(key));
            var s = Begin(secret, Agree(key, phone), phone, pc, false);
            var nonce = RandomNumberGenerator.GetBytes(12);
            byte[] h = [Welcome, .. s.Id, .. pc];
            return ([.. h, .. nonce, .. Seal(Derive(secret, [], "freefall welcome", 32), nonce, about, [.. h, .. phone])], s, said);
        }
        catch (CryptographicException) { return null; }
    }

    public static (PhoneSession Session, byte[] About)? Welcomed(byte[] secret, ECDiffieHellman mine, byte[] welcome)
    {
        const int at = 1 + SessionBytes + KeyBytes;
        if (welcome.Length < at + 12 + 16 || welcome[0] != Welcome) return null;
        var (phone, pc) = (Public(mine), welcome[(1 + SessionBytes)..at]);
        if (Open(Derive(secret, [], "freefall welcome", 32), welcome.AsSpan(at, 12), welcome.AsSpan(at + 12), [.. welcome[..at], .. phone]) is not { } said) return null;
        try { var s = Begin(secret, Agree(mine, pc), phone, pc, true); return s.Id.AsSpan().SequenceEqual(welcome.AsSpan(1, SessionBytes)) ? (s, said) : null; }
        catch (CryptographicException) { return null; }
    }

    static PhoneSession Begin(byte[] secret, byte[] shared, byte[] phone, byte[] pc, bool isPhone)
    {
        var k = Derive(shared, secret, "freefall session", 64, phone, pc);
        return new(SHA256.HashData([.. phone, .. pc])[..SessionBytes], isPhone ? k[..32] : k[32..], isPhone ? k[32..] : k[..32]);
    }
}

/// One conversation. Each packet has a number that is used once: a copy that somebody sends again does not open.
public sealed class PhoneSession(byte[] id, byte[] send, byte[] receive)
{
    public byte[] Id { get; } = id;
    /// Two relays deliver out of order, and a piece of a file lets hundreds of pieces of sound go first.
    const int Window = 1024;
    ulong _next, _highest;
    readonly ulong[] _seen = new ulong[Window / 64]; // the numbers up to the highest that came, in a ring
    readonly Lock _gate = new();

    static byte[] Nonce(ulong n) { var b = new byte[12]; BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(4), n); return b; }

    public byte[] Pack(ReadOnlySpan<byte> plain)
    {
        ulong n;
        lock (_gate) n = ++_next;
        var head = new byte[17];
        head[0] = PhoneCrypto.Data;
        Id.CopyTo(head, 1);
        BinaryPrimitives.WriteUInt64BigEndian(head.AsSpan(9), n);
        return [.. head, .. PhoneCrypto.Seal(send, Nonce(n), plain, head)];
    }

    public bool Mine(byte[] p) => p.Length > 17 + 15 && p[0] == PhoneCrypto.Data && p.AsSpan(1, 8).SequenceEqual(Id);

    public byte[]? Unpack(byte[] p)
    {
        if (!Mine(p)) return null;
        var n = BinaryPrimitives.ReadUInt64BigEndian(p.AsSpan(9));
        lock (_gate) if (Known(n)) return null;
        if (PhoneCrypto.Open(receive, Nonce(n), p.AsSpan(17), p.AsSpan(0, 17)) is not { } plain) return null;
        lock (_gate)
        {
            if (Known(n)) return null;
            if (n > _highest)
            {
                if (n - _highest >= Window) Array.Clear(_seen); else for (var i = _highest + 1; i < n; i++) _seen[i % Window / 64] &= ~(1UL << (int)(i % 64));
                _highest = n;
            }
            _seen[n % Window / 64] |= 1UL << (int)(n % 64);
        }
        return plain;
    }
    bool Known(ulong n) => n == 0 || (n <= _highest && (_highest - n >= Window || (_seen[n % Window / 64] >> (int)(n % 64) & 1) == 1));
}

/// What the QR code says: the secret, the PC's name, and the relays when they are not the usual ones.
public sealed record PairCode(byte[] Secret, string Pc, string Relays)
{
    public override string ToString() => $"raptra://pair?s={Base64(Secret)}&n={Uri.EscapeDataString(Pc)}{(Relays.Length > 0 ? $"&r={Uri.EscapeDataString(Relays)}" : "")}";
    /// Raptra for an iPhone is a page. What stands behind the # never leaves the phone: no browser sends it to the server.
    public const string Web = "https://mahasufwazeed.github.io/raptra/";
    public static string ForWeb(string code) => Web + "#" + code[(code.IndexOf('?') + 1)..];
    public static string Base64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[]? Bytes(string? s)
    {
        if (s is null) return null;
        try { s = s.Replace('-', '+').Replace('_', '/'); return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4)); } catch (FormatException) { return null; }
    }
}

/// Where the two meet. "host:port" is TLS; "tcp://host:port" is not, for a relay at home (the packets are sealed anyway).
/// "wss://host/path": the same inside a web socket.
public sealed record RelayAddress(string Host, int Port, bool Tls, string? User, string? Password, string? Web = null)
{
    /// Two of them, run by different companies, free and without an account. Both are used at once, so one may be down.
    public const string Usual = "broker.emqx.io:8883, broker.hivemq.com:8883";
    /// Many guest, company and mobile networks let nothing through but web pages, which is port 443. These two free ones can be
    /// reached there. The PC listens at them, too; a phone goes there only when it does not find its PC at the usual ones.
    public const string Spare = "wss://public:public@public.cloud.shiftr.io/mqtt, wss://demo@demo.tbmq.io/mqtt";

    /// The ways into this relay, the usual one first. `Web`: through a web socket at this path.
    public IReadOnlyList<(int Port, string? Web)> Doors => (Web, Port, Host.ToLowerInvariant()) switch
    {
        (null, 8883, "broker.emqx.io") => [(8883, null), (8084, "/mqtt")],
        (null, 8883, "broker.hivemq.com") => [(8883, null), (8884, "/mqtt")],
        _ => [(Port, Web)],
    };

    /// `spare`: also the ones for networks that let little through. Never beside a relay of the user's own.
    public static List<RelayAddress> All(string? text, bool spare = false)
    {
        var o = new List<RelayAddress>();
        foreach (var part in (string.IsNullOrWhiteSpace(text) ? spare ? $"{Usual}, {Spare}" : Usual : text).Split([',', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) if (Read(part) is { } r && !o.Contains(r)) o.Add(r);
        return o;
    }
    public static RelayAddress? Read(string s)
    {
        var scheme = s.IndexOf("://", StringComparison.Ordinal) is > 0 and var i ? s[..i].ToLowerInvariant() : "";
        if (scheme.Length > 0) s = s[(scheme.Length + 3)..];
        var (tls, web) = (scheme is not ("tcp" or "ws"), scheme is "ws" or "wss");
        string? user = null, password = null, path = null;
        if (s.LastIndexOf('@') is >= 0 and var at) { var who = s[..at].Split(':', 2); (user, password, s) = (Uri.UnescapeDataString(who[0]), who.Length > 1 ? Uri.UnescapeDataString(who[1]) : null, s[(at + 1)..]); }
        if (web) { var slash = s.IndexOf('/'); path = slash >= 0 && slash < s.Length - 1 ? s[slash..] : "/mqtt"; if (slash >= 0) s = s[..slash]; }
        var c = s.TrimEnd('/').Split(':');
        var port = web ? tls ? 443 : 80 : tls ? 8883 : 1883;
        if (c.Length > 2 || c[0].Length == 0 || Uri.CheckHostName(c[0]) == UriHostNameType.Unknown || (c.Length == 2 && (!int.TryParse(c[1], out port) || port is < 1 or > 65535))) return null;
        return new(c[0], port, tls, user, password, path);
    }
    public override string ToString() => $"{Host}:{Port}"; // never the password
}
