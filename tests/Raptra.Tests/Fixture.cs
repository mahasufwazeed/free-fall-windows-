// The app the end-to-end tests act on. It writes every click, key and change that really reaches it to a log.
// Usage: Raptra.Tests fixture <title> <x> <y> <log file> <layout file>
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Raptra.Tests;

static class Fixture
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static string log = "";
    static Form form = null!;
    static void Log(string what)
    {
        var front = GetForegroundWindow() == form.Handle ? "front" : "behind";
        File.AppendAllText(log, front + "\t" + what.Replace("\r", "\\r").Replace("\n", "\\n") + "\n", new UTF8Encoding(false));
    }

    public static int Run(string[] a)
    {
        var t = new System.Threading.Thread(() => Show(a));
        t.SetApartmentState(System.Threading.ApartmentState.STA);
        t.Start();
        t.Join();
        return 0;
    }

    static void Show(string[] a)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        log = a[3];
        form = new Form { Text = a[0], StartPosition = FormStartPosition.Manual, Location = new Point(int.Parse(a[1]), int.Parse(a[2])), ClientSize = new Size(760, 520), Font = new Font("Segoe UI", 10) };
        var save = new Button { Name = "save", Text = "Save", Bounds = new Rectangle(20, 20, 140, 44) };
        var delete = new Button { Name = "delete", Text = "Delete account", Bounds = new Rectangle(180, 20, 180, 44) };
        var agree = new CheckBox { Name = "agree", Text = "Agree", Bounds = new Rectangle(390, 26, 140, 34) };
        var name = new TextBox { Name = "name", AccessibleName = "Name", Bounds = new Rectangle(20, 90, 340, 34) };
        var pass = new TextBox { Name = "password", AccessibleName = "Password", UseSystemPasswordChar = true, Text = "fixture-secret-7f3a", Bounds = new Rectangle(390, 90, 340, 34) };
        var city = new TextBox { Name = "city", AccessibleName = "City", Bounds = new Rectangle(540, 26, 190, 34) };
        var list = new ListBox { Name = "list", AccessibleName = "Items", Bounds = new Rectangle(20, 150, 340, 340) };
        list.Items.AddRange(Enumerable.Range(1, 200).Select(i => (object)("Item " + i)).ToArray());
        var canvas = new Panel { Name = "canvas", AccessibleName = "Canvas", BackColor = Color.Beige, Bounds = new Rectangle(390, 150, 340, 340) };
        form.Controls.AddRange(new Control[] { save, delete, agree, name, city, pass, list, canvas });

        save.Click += (s, e) => Log("click save");
        delete.Click += (s, e) => Log("click delete");
        agree.CheckedChanged += (s, e) => Log("agree " + agree.Checked);
        name.TextChanged += (s, e) => Log("name " + name.Text);
        city.TextChanged += (s, e) => Log("city " + city.Text);
        // Typing this word opens a dialog that asks about deleting something.
        name.TextChanged += (s, e) => { if (name.Text == "report") form.BeginInvoke(() => Log("dialog " + MessageBox.Show(form, "Delete Report 12? This cannot be undone.", "Reports", MessageBoxButtons.OKCancel))); };
        pass.TextChanged += (s, e) => Log("password changed, " + pass.Text.Length + " characters");
        // Buttons as told by the messages: messages sent in the background do not press the real mouse.
        var pressed = false;
        canvas.MouseDown += (s, e) => pressed = true;
        canvas.MouseUp += (s, e) => pressed = false;
        canvas.MouseDown += (s, e) => Log("down " + e.Button + " " + e.X + " " + e.Y);
        canvas.MouseUp += (s, e) => Log("up " + e.Button + " " + e.X + " " + e.Y);
        canvas.MouseDoubleClick += (s, e) => Log("double " + e.Button);
        canvas.MouseMove += (s, e) => { if (pressed) Log("drag " + e.X + " " + e.Y); };
        var top = 0;
        var t = new System.Windows.Forms.Timer { Interval = 60, Enabled = true };
        t.Tick += (s, e) => { if (list.TopIndex != top) { top = list.TopIndex; Log("list at " + top); } };
        form.Shown += (s, e) =>
        {
            Log("ready");
            File.WriteAllLines(a[4], form.Controls.Cast<Control>().Select(c =>
            {
                var r = c.RectangleToScreen(c.ClientRectangle);
                return c.Name + " " + (r.X + r.Width / 2) + " " + (r.Y + r.Height / 2) + " " + r.X + " " + r.Y + " " + r.Width + " " + r.Height;
            }).Append("window " + (form.Left + form.Width / 2) + " " + (form.Top + form.Height / 2) + " " + form.Left + " " + form.Top + " " + form.Width + " " + form.Height));
        };
        // Never left behind if a test run is stopped.
        var end = new System.Windows.Forms.Timer { Interval = 420000, Enabled = true };
        end.Tick += (s, e) => form.Close();
        Application.Run(form);
    }
}
