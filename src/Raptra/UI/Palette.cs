namespace Raptra.UI;

using Raptra.Agent;

/// The colours of the brand, for a light and a dark window.
public static class Palette
{
    public static readonly (string Name, string Light, string Dark)[] All =
    [
        ("Ink", "#0A0C0F", "#F2F5EC"),
        ("Ink2", "#474E48", "#A7AEA4"),
        ("Ink3", "#5F675E", "#7F877E"),
        ("Surface", "#F3F5EE", "#0E1114"),
        ("Sunken", "#E8EBE1", "#15191D"),
        ("Raised", "#FDFEFA", "#1D2227"),
        ("Chosen", "#FDFEFA", "#20270F"),
        ("Edge", "#260A0C0F", "#26F2F5EC"),
        ("Accent", "#12161A", "#C8FF2E"), // what is filled: buttons, switches
        ("OnAccent", "#C8FF2E", "#0A0C0F"),
        ("Mark", "#6A9700", "#C8FF2E"), // thin lines and bars
        ("AccentText", "#4D6B00", "#C8FF2E"),
        ("Pulse", "#6A9700", "#C8FF2E"),
        ("Cool", "#0B6FA8", "#4FD8FF"),
        ("Muse", "#6A3FE0", "#A98BFF"),
        ("Wait", "#8A5A00", "#FFC233"),
        ("Good", "#0B7A4E", "#3EF0A0"),
        ("Bad", "#C4263A", "#FF6B78"),
    ];
}

public static class StatusLook
{
    /// The colour of the raptor's eyes, for thin lines and small signs.
    public static string BrushOf(Status s, Link link) => s switch
    {
        Status.Waiting or Status.Paused => "Wait", Status.Error => "Bad", Status.Done => "Good", Status.Listening => "Cool", Status.Thinking => "Muse", Status.Working => "Pulse",
        _ => link switch { Link.Connected => "Good", Link.Connecting => "Wait", Link.Problem => "Bad", _ => "Ink3" },
    };
}
