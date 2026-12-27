using System.Globalization;

namespace Freefall.Core;

public readonly record struct RectD(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
    public bool Contains(double px, double py) => px >= X && py >= Y && px < Right && py < Bottom;
    public RectD? Intersect(RectD b)
    {
        double x1 = Math.Max(X, b.X), y1 = Math.Max(Y, b.Y), x2 = Math.Min(Right, b.Right), y2 = Math.Min(Bottom, b.Bottom);
        return x2 > x1 && y2 > y1 ? new RectD(x1, y1, x2 - x1, y2 - y1) : null;
    }
}

/// How the pixels of one frame map to physical screen pixels.
public readonly record struct Mapping(RectD Region, int Width, int Height)
{
    public (double X, double Y) ToScreen(long px, long py)
    {
        if (px < 0 || py < 0 || px >= Width || py >= Height) throw new LineException("point outside the frame");
        return (Region.X + (px + 0.5) * Region.W / Width, Region.Y + (py + 0.5) * Region.H / Height);
    }
    /// Element rectangles, rounded like the other clients.
    public long[] ToFrame(RectD r)
    {
        double sx = Width / Region.W, sy = Height / Region.H;
        return
        [
            (long)Math.Round((r.X - Region.X) * sx, MidpointRounding.AwayFromZero), (long)Math.Round((r.Y - Region.Y) * sy, MidpointRounding.AwayFromZero),
            (long)Math.Round(r.W * sx, MidpointRounding.AwayFromZero), (long)Math.Round(r.H * sy, MidpointRounding.AwayFromZero),
        ];
    }
    /// A frame rectangle back on the screen (drawings may reach past the edge).
    public RectD RectToScreen(double x, double y, double w, double h) =>
        new(Region.X + x * Region.W / Width, Region.Y + y * Region.H / Height, w * Region.W / Width, h * Region.H / Height);
    public (double X, double Y) PointToScreen(double x, double y) =>
        (Region.X + x * Region.W / Width, Region.Y + y * Region.H / Height);
}

public enum EventKind { Move, ButtonDown, ButtonUp, Scroll, KeyDown, KeyUp, Unicode, Sleep }

public sealed record InputEvent(EventKind Kind)
{
    public double X { get; init; }
    public double Y { get; init; }
    public MouseButton Button { get; init; }
    public long Dx { get; init; }
    public long Dy { get; init; }
    public string Key { get; init; } = "";
    public string Text { get; init; } = "";
    public int Ms { get; init; }

    public override string ToString() => Kind switch
    {
        EventKind.Move => string.Create(CultureInfo.InvariantCulture, $"mouse_move {X:F1} {Y:F1}"),
        EventKind.ButtonDown => $"mouse_down {Button.ToString().ToLowerInvariant()}",
        EventKind.ButtonUp => $"mouse_up {Button.ToString().ToLowerInvariant()}",
        EventKind.Scroll => $"scroll {Dx} {Dy}",
        EventKind.KeyDown => $"key_down {Key}",
        EventKind.KeyUp => $"key_up {Key}",
        EventKind.Unicode => $"unicode {Text.EnumerateRunes().Count()} chars",
        _ => $"sleep {Ms}",
    };
}

/// What the agent holds down right now (drive mode), so a stop can let go of it. One thread presses while others ask.
public sealed class Held
{
    readonly List<string> _keys = [];
    readonly List<MouseButton> _buttons = [];
    (double, double)? _pointer, _pressedAt;
    readonly Lock _gate = new();

    public IReadOnlyList<string> Keys { get { lock (_gate) return [.. _keys]; } }
    public bool IsEmpty { get { lock (_gate) return _keys.Count == 0 && _buttons.Count == 0; } }
    public static MouseButton? ButtonOf(string key) => key switch
    {
        "mouse_left" => MouseButton.Left, "mouse_right" => MouseButton.Right, "mouse_middle" => MouseButton.Middle, _ => null,
    };

    public void Apply(InputEvent e)
    {
        lock (_gate) switch (e.Kind)
        {
            case EventKind.KeyDown when !_keys.Contains(e.Key): _keys.Add(e.Key); break;
            case EventKind.KeyUp: _keys.Remove(e.Key); break;
            case EventKind.Move: _pointer = (e.X, e.Y); break;
            case EventKind.ButtonDown when !_buttons.Contains(e.Button):
                if (_buttons.Count == 0) _pressedAt = _pointer;
                _buttons.Add(e.Button);
                break;
            case EventKind.ButtonUp:
                _buttons.Remove(e.Button);
                if (_buttons.Count == 0) _pressedAt = null;
                break;
        }
    }

    public List<string> Names() { lock (_gate) return [.. _keys, .. _buttons.Select(b => $"mouse_{b.ToString().ToLowerInvariant()}")]; }

    /// Everything up: buttons first, then keys in reverse. `back` first returns a held
    /// button to where it went down, since a button acts where it is let go.
    public List<InputEvent> ReleaseEvents(bool back)
    {
        var o = new List<InputEvent>();
        lock (_gate)
        {
            if (back && _buttons.Count > 0 && _pressedAt is var (x, y)) o.Add(new(EventKind.Move) { X = x, Y = y });
            o.AddRange(_buttons.Select(b => new InputEvent(EventKind.ButtonUp) { Button = b }));
            o.AddRange(Enumerable.Reverse(_keys).Select(k => new InputEvent(EventKind.KeyUp) { Key = k }));
        }
        return o;
    }

    public void Clear() { lock (_gate) { _keys.Clear(); _buttons.Clear(); _pressedAt = null; } }
}

public static class Planner
{
    public const int ScrollPxPerLine = 40, LinesPerNotch = 3;

    /// Wheel lines for a scroll in screenshot pixels: positive is up/left.
    public static long ScrollLines(long pixels)
    {
        var lines = (long)Math.Round(pixels / (double)ScrollPxPerLine, MidpointRounding.ToEven);
        return lines == 0 ? -Math.Sign(pixels) : -lines;
    }

    static InputEvent At(Mapping m, long x, long y)
    {
        var (sx, sy) = m.ToScreen(x, y);
        return new(EventKind.Move) { X = sx, Y = sy };
    }

    static IEnumerable<InputEvent> Clicks(MouseButton b, int n) => Enumerable.Range(0, n).SelectMany(_ =>
        new[] { new InputEvent(EventKind.ButtonDown) { Button = b }, new InputEvent(EventKind.ButtonUp) { Button = b } });

    public static List<InputEvent> Plan(Line l, Mapping m)
    {
        switch (l.Verb)
        {
            case Verb.Move: return [At(m, l.X, l.Y)];
            case Verb.Click: return [At(m, l.X, l.Y), .. Clicks(l.Button, l.Count)];
            case Verb.Double: return [At(m, l.X, l.Y), .. Clicks(MouseButton.Left, 2)];
            case Verb.Drag:
            {
                // Windows apps start a drag only after real movement, so the way there has steps.
                var (a, b) = (At(m, l.X, l.Y), At(m, l.X2, l.Y2));
                var o = new List<InputEvent> { a, new(EventKind.ButtonDown), new(EventKind.Sleep) { Ms = 60 } };
                const int steps = 12;
                for (var i = 1; i <= steps; i++)
                {
                    o.Add(new(EventKind.Move) { X = a.X + (b.X - a.X) * i / steps, Y = a.Y + (b.Y - a.Y) * i / steps });
                    o.Add(new(EventKind.Sleep) { Ms = 12 });
                }
                o.Add(new(EventKind.ButtonUp));
                return o;
            }
            case Verb.Scroll:
                return [At(m, l.X, l.Y), new(EventKind.Scroll) { Dx = ScrollLines(l.X2), Dy = ScrollLines(l.Y2) }];
            case Verb.Type: return [new(EventKind.Unicode) { Text = l.Text }];
            case Verb.Press:
                return [.. l.Keys.Select(k => new InputEvent(EventKind.KeyDown) { Key = k }),
                        .. l.Keys.Reverse().Select(k => new InputEvent(EventKind.KeyUp) { Key = k })];
            case Verb.Hold or Verb.Release:
            {
                var down = l.Verb == Verb.Hold;
                if (!down && l.Keys[0] == "all") return [];
                return Held.ButtonOf(l.Keys[0]) is { } b
                    ? [new(down ? EventKind.ButtonDown : EventKind.ButtonUp) { Button = b }]
                    : [new(down ? EventKind.KeyDown : EventKind.KeyUp) { Key = l.Keys[0] }];
            }
            case Verb.Wait: return [new(EventKind.Sleep) { Ms = l.Ms }];
            default: return [];
        }
    }
}
