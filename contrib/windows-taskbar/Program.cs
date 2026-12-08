using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var one = new Mutex(true, "SpotifastTaskbar.single", out bool first);
        if (!first) return;
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.Run(new Host());
    }
}

/// Hidden top-level window: gets the broadcasts a taskbar child never receives, and owns the strip.
sealed class Host : Form
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly Media media;
    readonly System.Windows.Forms.Timer tick = new() { Interval = 250 };
    readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    Strip? strip;
    IntPtr lastBar;
    string lastKey = "";
    volatile int limit = -1;
    volatile bool scanning;
    int count;

    public Host()
    {
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
        Opacity = 0;
        Text = "SpotifastTaskbar";
        media = new Media(this);
        media.Changed += () => strip?.Render();
        tick.Tick += (_, _) => Track();
        Load += async (_, _) => { MoveRunValue(); Track(); tick.Start(); await media.Start(); };
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= 0x08000080; return c; }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == taskbarCreated) Track();
        else if (m.Msg == 0x1A) strip?.Render();
    }

    static bool Centred()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
        return (k?.GetValue("TaskbarAl") as int? ?? 1) != 0;
    }

    /// The Widgets button's spot: the left end of a centred taskbar, beside the tray on a left-aligned one.
    void Track()
    {
        var bar = Native.FindWindow("Shell_TrayWnd", null);
        if (bar == IntPtr.Zero || !Native.GetWindowRect(bar, out var r)) return;
        if (strip != null && !Native.IsWindow(strip.Handle)) { strip.ReleaseHandle(); strip = null; }
        if (strip != null && bar != lastBar) { strip.DestroyHandle(); strip = null; }
        var tray = Native.FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
        Native.RECT tr = r;
        bool hasTray = tray != IntPtr.Zero && Native.GetWindowRect(tray, out tr);
        bool centred = Centred();
        if (count++ % 8 == 0) Scan(bar, centred);

        float sc = Native.GetDpiForWindow(bar) / 96f;
        int bw = r.R - r.L, bh = r.B - r.T, gap = (int)(4 * sc), x, y, w, h;
        if (bw >= bh)
        {
            int want = (int)(300 * sc), edge = hasTray ? tr.L - r.L : bw, used = limit;
            int room = want;
            if (used > 0) room = (centred ? used - r.L : edge - (used - r.L)) - 2 * gap;
            w = Math.Min(want, room);
            if (w < (int)(44 * sc)) w = 0;
            h = bh;
            x = centred ? gap : edge - w - gap;
            y = 0;
        }
        else
        {
            w = bw;
            h = (int)(48 * sc);
            x = 0;
            y = (hasTray ? tr.T - r.T : bh) - h;
        }
        if (w <= 0 || h <= 0)
        {
            if (strip != null) Native.ShowWindow(strip.Handle, 0);
            lastKey = "";
            return;
        }
        if (strip == null)
        {
            strip = new Strip(media, this);
            try { strip.Create(bar); }
            catch (Exception) { strip = null; return; }
            lastBar = bar;
            lastKey = "";
        }
        string key = $"{x},{y},{w},{h},{sc}";
        strip.Place(x, y, w, h, sc, key != lastKey);
        lastKey = key;
    }

    /// Where the taskbar's own buttons end. UI Automation can be slow, so it never runs on the UI thread.
    void Scan(IntPtr h, bool centred)
    {
        if (scanning) return;
        scanning = true;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var e = AutomationElement.FromHandle(h);
                var which = new OrCondition(
                    new PropertyCondition(AutomationElement.ClassNameProperty, "ToggleButton"),
                    new PropertyCondition(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer"));
                double v = centred ? double.MaxValue : 0;
                foreach (AutomationElement b in e.FindAll(TreeScope.Descendants, which))
                {
                    var q = b.Current.BoundingRectangle;
                    if (q.IsEmpty || q.Width <= 0) continue;
                    v = centred ? Math.Min(v, q.Left) : Math.Max(v, q.Right);
                }
                if (v > 0 && v < double.MaxValue) limit = (int)v;
            }
            catch (Exception) { }
            finally { scanning = false; }
        });
    }

    public static void Open()
    {
        // The Spotifast beside this program, else the usual install.
        var exe = Path.Combine(AppContext.BaseDirectory, "spotifast.exe");
        if (!File.Exists(exe)) exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Spotifast\spotifast.exe");
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); } catch (Exception) { }
    }

    // A shortcut in the Startup folder rather than a Run value: Windows skipped
    // this program's Run value at sign-in.
    static string StartupLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Spotifast taskbar.lnk");

    static void MakeStartupLink()
    {
        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = ((dynamic)shell).CreateShortcut(StartupLink);
        link.TargetPath = Environment.ProcessPath;
        link.WorkingDirectory = AppContext.BaseDirectory;
        link.Description = "Spotifast now playing on the taskbar";
        link.Save();
    }

    /// Moves a Run value left by an older version to the Startup folder.
    static void MoveRunValue()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue("SpotifastTaskbar") == null) return;
            if (!File.Exists(StartupLink)) MakeStartupLink();
            k.DeleteValue("SpotifastTaskbar", false);
        }
        catch (Exception) { }
    }

    public void ShowMenu()
    {
        var m = new ContextMenuStrip();
        m.Items.Add("Open Spotifast", null, (_, _) => Open());
        bool on = File.Exists(StartupLink);
        var start = new ToolStripMenuItem("Start with Windows") { Checked = on };
        start.Click += (_, _) =>
        {
            try { if (on) File.Delete(StartupLink); else MakeStartupLink(); }
            catch (Exception e) { MessageBox.Show("Could not change Start with Windows: " + e.Message, "Spotifast taskbar"); }
        };
        m.Items.Add(start);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Close this widget", null, (_, _) => { tick.Stop(); strip?.DestroyHandle(); strip = null; Application.Exit(); });
        m.Closed += (_, _) => BeginInvoke(() => m.Dispose());
        Native.SetForegroundWindow(Handle);
        m.Show(Cursor.Position);
    }
}
