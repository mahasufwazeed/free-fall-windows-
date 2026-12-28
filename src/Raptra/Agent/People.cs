using System.IO;
using Microsoft.Win32;
using Raptra.Core;
using Raptra.Native;

namespace Raptra.Agent;

/// The contacts: what the user says about people, and writing to them or calling them. A message is written into the app
/// first, then Raptra asks, and only then it is sent. What cannot be checked is never sent, but left there ready.
public sealed partial class AppState
{
    public Contacts Contacts { get; } = Contacts.Load();
    /// How a link such as whatsapp:// is opened. Tests put their own window there.
    internal Action<string> Launch = Opener.Shell;
    internal Func<string, bool> Handles = scheme => { try { using var k = Registry.ClassesRoot.OpenSubKey(scheme); return k?.GetValue("URL Protocol") is not null; } catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; } };
    internal string Messenger = "whatsapp";

    public string CountryCode => S.CountryCode.Length > 0 ? S.CountryCode : Contacts.CodeHere();

    /// What is known that fits a request: the memory, and the people it names.
    string Known(string? request)
    {
        var people = request is null || !S.PeopleOn ? "" : string.Join("\n", Contacts.Named(request).Select(p => "- " + Contacts.ForModel(p)));
        if (people.Length > 0) people = $"From the user's contacts:\n{people}";
        var notes = S.MemoryOn ? Memory.Context(request, MemoryRoom - people.Length) : "";
        return people.Length > 0 && notes.Length > 0 ? $"{people}\n{notes}" : people + notes;
    }

    List<Person> Meant(string name, bool spoken) => Contacts.Find(name, strict: true) is { Count: > 0 } sure ? sure : spoken ? Contacts.Find(name) : [];

    /// True when it was about somebody in the contacts, or somebody to add.
    bool TryPeople(string text, bool spoken)
    {
        if (Confirming is not null || Question is not null) return false;
        if (PeopleTalk.Parse(text, n => Meant(n, spoken).Count > 0) is not { } t) return false;
        Log.Write($"contacts: {t.What.ToString().ToLowerInvariant()}"); // never who
        _ = Answer(t, spoken);
        return true;
        async System.Threading.Tasks.Task Answer(PeopleTalk t, bool spoken) { var (_, said) = await People(t, spoken); if (said.Length > 0) Reply(said, said.Contains('\n') ? said[..said.IndexOf('\n')] : null); }
    }

    /// Does it, and says what came of it.
    async System.Threading.Tasks.Task<(bool Ok, string Said)> People(PeopleTalk t, bool spoken)
    {
        if (t.What == PeopleTalk.Wish.List)
        {
            var all = Contacts.All;
            if (all.Count == 0) return (true, "You have no contacts here yet. Add them in Settings > Contacts, or say “add contact Anna”, and her number.");
            SettingsWanted?.Invoke("Contacts");
            return (true, all.Count == 1 ? "You have 1 contact" : $"You have {all.Count} contacts");
        }
        var found = t.What == PeopleTalk.Wish.Add ? [.. Contacts.Find(t.Name, strict: true).Where(p => p.Also.Prepend(p.Name).Any(n => n.Equals(t.Name, StringComparison.OrdinalIgnoreCase)))] : Meant(t.Name, spoken);
        if (t.What == PeopleTalk.Wish.Add)
        {
            var p = found is [var one] ? one : new Person { Name = t.Name.Length > 1 && char.IsLower(t.Name[0]) ? System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.Name) : t.Name };
            var had = found.Count == 1;
            var list = Contacts.IsMail(t.Text) ? p.Mails : p.Phones;
            var value = Contacts.IsMail(t.Text) ? t.Text : Contacts.NumberOf(t.Text)!;
            list.Remove(value);
            list.Insert(0, value); // the newest is the one to use
            if (Contacts.Put(p) is null) return (false, "That could not be saved.");
            Changed(nameof(Contacts));
            return (true, $"{(had ? "Changed" : "Saved")}: {p.Name}, {value}");
        }
        if (found.Count == 0) return (false, $"There is nobody called {t.Name} in your contacts.");
        if (found.Count > 1) return (false, $"There are {found.Count}: {string.Join(", ", found.Take(6).Select(p => p.Name))}. Please say the whole name.");
        var who = found[0];
        string None(string what) => $"There is no {what} for {who.Name} yet. Say “{who.Name}'s {what} is …”.";
        switch (t.What)
        {
            case PeopleTalk.Wish.Number: return who.Phones.Count == 0 ? (false, None("number")) : (true, $"{who.Name}: {string.Join(", ", who.Phones)}");
            case PeopleTalk.Wish.Mail: return who.Mails.Count == 0 ? (false, None("mail")) : (true, $"{who.Name}: {string.Join(", ", who.Mails)}");
            case PeopleTalk.Wish.Who: return (true, string.Join("\n", new[] { who.Name + (who.Also.Count > 0 ? $" ({string.Join(", ", who.Also)})" : ""), string.Join(", ", who.Phones), string.Join(", ", who.Mails), who.Note }.Where(x => x.Length > 0)));
            case PeopleTalk.Wish.Remove:
                if (!await AskHere($"Delete {who.Name} from your contacts?", who.Reached)) return (false, "Nothing was deleted.");
                Contacts.Remove(who.Id);
                Changed(nameof(Contacts));
                return (true, $"{who.Name} is deleted.");
        }
        // From here on something happens on the screen.
        if (_locked) return (false, "The PC is locked. Unlock it first.");
        if (S.PrivateMode) return (false, "Raptra is in Private mode and works in one app only.");
        if (Mode is Mode.DryRun or Mode.Guide) return (true, $"Planned: {(t.What == PeopleTalk.Wish.Call ? "call" : "write to")} {who.Name}. Switch to Strike or Shadow and I do it.");
        try
        {
            if (t.What == PeopleTalk.Wish.Write)
            {
                if (who.Mail is not { } to) return (false, None("mail"));
                Launch($"mailto:{to}{(t.Text.Length > 0 ? "?body=" + Uri.EscapeDataString(t.Text) : "")}");
                return (true, $"The mail to {who.Name} is open. Look it over and send it.");
            }
            if (who.Phone is not { } number) return (false, None("number"));
            if (t.What == PeopleTalk.Wish.Call)
            {
                if (!Handles("tel")) return (false, $"No program on this PC makes calls. {who.Name}: {number}");
                if (!t.Now && !await AskHere($"Call {who.Name}?", number)) return (false, "I did not call.");
                Launch("tel:" + number);
                return (true, $"Calling {who.Name}");
            }
            return await Message(who, number, t);
        }
        catch (LineException) { return (false, "Windows could not open the program for that."); }
    }

    async System.Threading.Tasks.Task<(bool Ok, string Said)> Message(Person who, string number, PeopleTalk t)
    {
        if (t.Via == "sms")
        {
            if (!Handles("sms")) return (false, $"No program on this PC sends text messages. Say “message {who.Name} on WhatsApp”.");
            Launch($"sms:{number}{(t.Text.Length > 0 ? "?body=" + Uri.EscapeDataString(t.Text) : "")}");
            return (true, $"The message to {who.Name} is open. Look it over and send it.");
        }
        if (Contacts.Whole(number, CountryCode) is not { } whole) return (false, $"WhatsApp needs {who.Name}'s number with the country, such as +91. Change it in Settings > Contacts.");
        var link = $"phone={whole}{(t.Text.Length > 0 ? "&text=" + Uri.EscapeDataString(t.Text) : "")}";
        var app = Handles("whatsapp");
        Launch(app ? $"whatsapp://send?{link}" : $"https://web.whatsapp.com/send?{link}");
        if (t.Text.Length == 0) return (true, $"The chat with {who.Name} is open");
        var ready = $"The message to {who.Name} is written in WhatsApp. Look it over and press Enter there.";
        if (!app || !await Waiting(t.Text, true, 9000)) return (true, ready);
        if (!t.Now && !await AskHere($"Send this to {who.Name} on WhatsApp?", t.Text)) return (false, "It was not sent. The words are still in WhatsApp.");
        // Between the question and the answer the user may have gone somewhere else.
        if (_session is not { Open: true } s || !await Waiting(t.Text, true, 1500)) return (true, ready);
        await s.Direct(new Quick(Do.Keys, "enter"), true);
        return await Waiting(t.Text, false, 3000) ? (true, $"Sent to {who.Name}") : (false, $"I pressed Enter, but the words are still there. Please check the chat with {who.Name}.");
    }

    /// Whether the field with the keyboard, in the messenger in front, holds these words (or no longer does).
    async System.Threading.Tasks.Task<bool> Waiting(string words, bool there, int ms)
    {
        static string Bare(string s) => string.Concat(s.Where(char.IsLetterOrDigit));
        var want = Bare(words);
        if (want.Length == 0) return false;
        return await System.Threading.Tasks.Task.Run(async () =>
        {
            var uia = new Uia();
            for (var end = Environment.TickCount64 + ms; ; await System.Threading.Tasks.Task.Delay(250))
            {
                try
                {
                    if (WindowList.Front() is { } w && (Processes.Exe(w.Pid) + WindowList.All().FirstOrDefault(x => x.Hwnd == w.Hwnd).Title).Contains(Messenger, StringComparison.OrdinalIgnoreCase) && uia.Focused() is { IsField: true, Password: false } f
                        && Bare(f.Value ?? "").Contains(want) == there) return true;
                }
                catch (Exception e) when (e is UiaException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException) { }
                if (Environment.TickCount64 > end) return false;
            }
        });
    }

    /// The Live model asks for something only the app knows or does: the memory and the contacts.
    void ISessionHost.Own(string id, string what, string name, string text) => On(() => _ = Own(id, what, name, text));
    async System.Threading.Tasks.Task Own(string id, string what, string name, string text)
    {
        (bool Ok, string Said) r;
        try
        {
            r = what switch
            {
                "remember" when !S.MemoryOn => (false, "Memory is off. The user can turn it on in Settings > Memory."),
                "remember" => Memory.Tell(text) is { } n ? (true, $"kept: {n.Text}") : (false, "Passwords, codes and keys are not kept."),
                "recall" when !S.MemoryOn => (false, "Memory is off. The user can turn it on in Settings > Memory."),
                "recall" => (true, string.Join("\n", (text.Trim().Length == 0 ? Memory.Facts.Take(20) : Memory.Find(text, 10, strict: true)).Select(n => $"{n.At.ToLocalTime():yyyy-MM-dd}: {n.Text}{(n.Result is { } x ? $" → {x}" : "")}")) is { Length: > 0 } l ? l : "nothing about that"),
                "find" when !S.PeopleOn => (false, "Contacts are not shared with the model. The user can change that in Settings > Contacts."),
                "find" => Contacts.Find(name) is { Count: > 0 } p ? (true, string.Join("\n", p.Take(6).Select(Contacts.ForModel))) : (false, "nobody of that name in the contacts"),
                "message" or "mail" or "call" => await People(new(what switch { "mail" => PeopleTalk.Wish.Write, "call" => PeopleTalk.Wish.Call, _ => PeopleTalk.Wish.Message }, name, text, what == "message" ? "whatsapp" : ""), true),
                _ => (false, "unknown"),
            };
            if (what == "remember" && r.Ok) { Changed(nameof(Memory)); if (Confirming is null) Say(Status.Idle, "I will remember that", 3); }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { r = (false, "that did not work"); Log.Write($"live: {what}: {e.GetType().Name}: {e.Message}"); }
        _session?.OwnAnswer(id, r.Ok, r.Said);
    }

    // Live: what was said, and answers to questions

    TalkBook? _book;
    void BeginTalk()
    {
        _book = new() { Over = t => { if (!S.MemoryOn) return; if (Memory.Talked(t, FrontApp()) is not null) Changed(nameof(Memory)); } };
        (_youAtQuestion, _liveSaid, _liveSaidAt) = ("", "", 0);
    }
    string? FrontApp() { try { return _session?.Worked() is { } h && h != 0 ? Processes.Exe(WindowList.OwnerOf(h).Pid) : null; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; } }

    /// What had been said when the question came up, and what was said since.
    string _youAtQuestion = "", _liveSaid = "";
    long _liveSaidAt;
    void HeardInLive(string all)
    {
        if (Confirming is null || _call is not null && !LiveOn) return;
        var since = SaidNow.After(_youAtQuestion, all).Trim();
        if (since.Length == 0 || since == _liveSaid) return;
        (_liveSaid, _liveSaidAt) = (since, Environment.TickCount64);
        _answerDue = Environment.TickCount64 + 2500; // the clock of the question waits for the rest of the sentence
    }
    /// With every tick. The words arrive one by one: "yes" may go on with "but not this one", so only a pause makes it an answer.
    void LookAfterLiveAnswer()
    {
        if (_liveSaidAt == 0 || Environment.TickCount64 - _liveSaidAt < 700) return;
        var said = _liveSaid;
        _liveSaidAt = 0;
        if (Confirming is not { } c) return;
        var a = said.Length > 200 ? null : Quick.Parse(said, Quick_Around());
        if (a is [{ What: Do.Yes }] && c.HandsOnly) { Log.Write("answer: a spoken yes is not enough for a password or a payment"); Say(Status.Waiting, "Click Allow or press the key for this"); return; }
        if (a is [{ What: Do.Yes or Do.No or Do.Stop } q]) { AnswerConfirm(q.What == Do.Yes, "you, by voice in Live"); return; }
        Log.Write($"answer: {said.Length} characters were heard that are neither yes nor no");
        _unclear++;
        Say(Status.Waiting, Unclear);
    }
}
