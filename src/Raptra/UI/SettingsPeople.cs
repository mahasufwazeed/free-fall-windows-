using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Raptra.Core;

namespace Raptra.UI;

/// The page for the contacts.
public sealed partial class SettingsWindow
{
    Person? _person;
    string _peopleNote = "";

    void PeoplePage()
    {
        if (_person is { } e) { EditPerson(e); return; }
        var all = _app.Contacts;
        var m = Section("Your contacts");
        Add(m, Row(all.Count switch { 0 => "Nobody yet", 1 => "1 contact", var n => $"{n:N0} contacts" }, "Say “message Anna on WhatsApp: I am on my way”, “call Ravi”, “what is Anna's number?” or “Priya's number is …”. Raptra asks before it sends or calls. They are kept on this PC only.",
            Ui.Button("New contact", () => { _person = new(); Fill(); }, "Primary")));
        Add(m, Row("From a file", "Export your contacts on the phone, in Google Contacts or in Outlook as .vcf or .csv, and pick the file here. Who is here already is completed, not doubled.",
            Ui.Row(Ui.Button("Import", Import), Export(all.Count > 0))));
        if (_peopleNote.Length > 0) { var note = Ui.Text(_peopleNote, "Note", new(0, 10, 0, 0)); AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite); m.Children.Add(note); _peopleNote = ""; }

        if (all.Count > 0)
        {
            var t = Section("Everybody");
            var find = Named(new TextBox(), "Search the contacts");
            var hint = Ui.Text("Search by name, number or note", "Note", new(10, 0, 0, 0));
            (hint.IsHitTestVisible, hint.VerticalAlignment) = (false, VerticalAlignment.Center);
            var list = Ui.Column();
            list.Margin = new(0, 10, 0, 0);
            t.Children.Add(new Grid { Children = { find, hint } });
            t.Children.Add(list);
            void Show()
            {
                hint.Visibility = find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                list.Children.Clear();
                var some = all.Search(find.Text);
                foreach (var p in some.Take(60))
                {
                    var edit = Ui.Button("Edit", () => { _person = Same(p); Fill(); }, "Ghost");
                    AutomationProperties.SetName(edit, $"Edit {p.Name}");
                    Add(list, Row(p.Name + (p.Also.Count > 0 ? $" ({string.Join(", ", p.Also)})" : ""), p.Reached.Length > 0 ? p.Reached : "No number and no address yet", edit));
                }
                if (some.Count == 0) list.Children.Add(Ui.Text("Nobody like that.", "Note"));
                if (some.Count > 60) list.Children.Add(Ui.Text($"… and {some.Count - 60:N0} more. Type a part of the name.", "Note", new(0, 10, 0, 0)));
            }
            find.TextChanged += (_, _) => Show();
            Show();
        }

        var o = Section("How they are used");
        Toggle(o, "Tell the model who I mean", "When a request names somebody, their number, address and note go along with it to your model. Nobody else does. Off: only what Raptra does itself works with your contacts.", S.PeopleOn, x => { S.PeopleOn = x; _app.Save(); });
        var code = new TextBox { Text = S.CountryCode, Width = 90, MaxLength = 5 };
        code.LostFocus += (_, _) => { var c = new string([.. code.Text.Where(char.IsDigit)]); if (c == S.CountryCode) return; S.CountryCode = c; code.Text = c; _app.Save(); };
        Add(o, Row("Country code", Contacts.CodeHere() is { Length: > 0 } here ? $"For numbers without one. Empty: {here}, as Windows is set to." : "For numbers without one, such as 91 for India. WhatsApp needs it.", Named(code, "Country code")));

        if (all.Count == 0) return;
        var d = Section("Start over");
        Button gone = null!;
        var sure = false;
        gone = Ui.Button("Delete all contacts", () => { if (!sure) { sure = true; gone.Content = "Really delete all of them?"; return; } _app.Contacts.Clear(); Fill(); });
        Add(d, Row("Delete all of them", "From this PC, the copy too. Your phone and other programs keep theirs. This cannot be undone.", gone));
    }
    static Person Same(Person p) => new() { Id = p.Id, Name = p.Name, Also = [.. p.Also], Phones = [.. p.Phones], Mails = [.. p.Mails], Note = p.Note };

    void Import()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Contacts to import", Filter = "Contacts (*.vcf, *.csv)|*.vcf;*.csv", CheckFileExists = true };
        if (d.ShowDialog(this) != true) return;
        Import(d.FileName);
    }
    internal void Import(string file)
    {
        try
        {
            if (new FileInfo(file).Length > 60_000_000) { _peopleNote = "That file is too big for contacts."; Fill(); return; }
            var got = _app.Contacts.Import(Contacts.Read(file));
            _peopleNote = got is { New: 0, More: 0 } ? got.Left > 0 || _app.Contacts.Count == 0 ? "There are no contacts in that file." : "Everybody in that file is here already."
                : $"{(got.New == 1 ? "1 is new" : $"{got.New:N0} are new")}{(got.More > 0 ? $", {got.More:N0} were completed" : "")}.";
            Log.Write($"contacts: imported, {got.New} new, {got.More} completed, {got.Left} left out");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _peopleNote = "That file could not be read."; }
        Fill();
    }
    Button Export(bool some)
    {
        var b = Ui.Button("Export", () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Save the contacts", FileName = "contacts.vcf", Filter = "Contacts (*.vcf)|*.vcf" };
            if (d.ShowDialog(this) != true) return;
            try { File.WriteAllText(d.FileName, _app.Contacts.Card()); _peopleNote = $"Saved as {Path.GetFileName(d.FileName)}."; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _peopleNote = "The file could not be written there."; }
            Fill();
        }, "Ghost", new(6, 0, 0, 0));
        b.IsEnabled = some;
        return b;
    }

    void EditPerson(Person p)
    {
        var known = _app.Contacts.All.Any(x => x.Id == p.Id);
        var s = Section(known ? "Change this contact" : "New contact");
        TextBox Field(string name, string value, string? note, int most = 400) { var b = new TextBox { Text = value, Width = 340, MaxLength = most }; Add(s, Row(name, note, Named(b, name))); return b; }
        var who = Field("Name", p.Name, null, Contacts.MaxName);
        var also = Field("Also called", string.Join(", ", p.Also), "What you say for them: Mum, my sister, Annie. Several with commas.");
        var tel = Field("Phone", string.Join(", ", p.Phones), "With the country in front, such as +91. The first one is used.");
        var mail = Field("Mail", string.Join(", ", p.Mails), null);
        var note = Field("Note", p.Note, "For example: write to her in Tamil.", Contacts.MaxNote);
        var wrong = Ui.Text("", "Note", new(0, 10, 0, 0));
        AutomationProperties.SetLiveSetting(wrong, AutomationLiveSetting.Polite);
        static List<string> Several(TextBox b) => [.. b.Text.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        void Save()
        {
            if (who.Text.Trim().Length == 0) { wrong.Text = "It needs a name."; return; }
            if (Several(tel).FirstOrDefault(x => Contacts.NumberOf(x) is null) is { } badNumber) { wrong.Text = $"“{badNumber}” is not a phone number."; return; }
            if (Several(mail).FirstOrDefault(x => !Contacts.IsMail(x)) is { } badMail) { wrong.Text = $"“{badMail}” is not a mail address."; return; }
            (p.Name, p.Also, p.Phones, p.Mails, p.Note) = (who.Text, Several(also), Several(tel), Several(mail), note.Text);
            if (_app.Contacts.Put(p) is null) { wrong.Text = "It could not be saved. Is the disk full?"; return; }
            _person = null;
            Fill();
        }
        foreach (var b in (TextBox[])[who, also, tel, mail, note]) b.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Save(); };
        s.Children.Add(wrong);
        var buttons = Ui.Row(Ui.Button("Save", Save, "Primary"), Ui.Button("Cancel", () => { _person = null; Fill(); }, "Ghost", new(6, 0, 0, 0)));
        buttons.Margin = new(0, 14, 0, 0);
        if (known)
        {
            Button gone = null!;
            var sure = false;
            gone = Ui.Button("Delete", () => { if (!sure) { sure = true; gone.Content = $"Really delete {p.Name}?"; return; } _app.Contacts.Remove(p.Id); _person = null; Fill(); }, "Ghost", new(6, 0, 0, 0));
            buttons.Children.Add(gone);
        }
        s.Children.Add(buttons);
        Dispatcher.BeginInvoke(() => who.Focus(), System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
