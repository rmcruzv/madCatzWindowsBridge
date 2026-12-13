using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

/// <summary>System tray icon: wheel status and quick settings.</summary>
sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "MadCatzBridge";

    readonly Bridge _bridge;
    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _status, _invert, _autostart;
    readonly Control _ui = new();
    readonly CancellationTokenSource _cts = new();
    readonly Thread _worker;
    readonly Dictionary<Bridge.State, Icon> _icons = new();
    Bridge.State _lastNotified = Bridge.State.Starting;
    SettingsForm? _form;

    public TrayApp(Bridge bridge)
    {
        _bridge = bridge;
        _ui.CreateControl();
        var s = bridge.Settings;

        _status = new ToolStripMenuItem(bridge.StatusText) { Enabled = false };
        _invert = new ToolStripMenuItem(L.T("Invertir fuerza", "Invert force"), null, (_, _) =>
        {
            s.Invert = !s.Invert; Save();
        });
        _autostart = new ToolStripMenuItem(L.T("Iniciar con Windows", "Start with Windows"), null, (_, _) =>
        {
            SetAutostart(!IsAutostart()); _form?.Reload();
        });

        var menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem(L.T("Configuración...", "Settings..."), null, (_, _) => ShowSettings());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add(_status);
        menu.Opening += (_, _) => { _invert.Checked = s.Invert; _autostart.Checked = IsAutostart(); };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Choice(L.T("Fuerza", "Force"), new[] { ("25 %", .25f), ("50 %", .5f), ("75 %", .75f), ("100 %", 1f), ("125 %", 1.25f), ("150 %", 1.5f) },
            () => s.Gain, v => s.Gain = v));
        menu.Items.Add(Choice(L.T("Amortiguación", "Damper"), new[]
            {
                (L.T("Ninguna", "None"), 0f), (L.T("Baja", "Low"), .15f), (L.T("Media", "Medium"), .3f), (L.T("Alta", "High"), .5f),
            },
            () => s.Damper, v => s.Damper = v));
        menu.Items.Add(_invert);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_autostart);
        menu.Items.Add(L.T("Abrir registro", "Open log"), null, (_, _) => OpenFile(Program.LogPath));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(L.T("Salir", "Exit"), null, (_, _) => ExitThread());

        _icon = new NotifyIcon { Icon = IconFor(Bridge.State.Starting), Text = "MadCatzBridge", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        bridge.StatusChanged += (st, text) => _ui.BeginInvoke(() => OnStatus(st, text));
        if (s.IsNew) { s.Save(); _ui.BeginInvoke(ShowSettings); } // first run: show where everything is

        // If the app is opened again (Start menu), the running instance shows its window.
        new Thread(() =>
        {
            while (WaitHandle.WaitAny(new[] { Program.ShowSignal, _cts.Token.WaitHandle }) == 0)
                _ui.BeginInvoke(ShowSettings);
        }) { IsBackground = true, Name = "ShowSignal" }.Start();

        _worker = new Thread(() =>
        {
            try { _bridge.Run(_cts.Token); }
            catch (Exception e) { Program.Log($"Error: {e}"); _ui.BeginInvoke(() => OnStatus(Bridge.State.VJoyMissing, "Error: " + e.Message)); }
        }) { IsBackground = true, Name = "Bridge" };
        _worker.Start();
    }

    ToolStripMenuItem Choice(string title, (string label, float value)[] options, Func<float> get, Action<float> set)
    {
        var root = new ToolStripMenuItem(title);
        foreach (var (label, value) in options)
        {
            var item = new ToolStripMenuItem(label) { Tag = value };
            item.Click += (_, _) =>
            {
                set(value); Save();
                foreach (ToolStripMenuItem i in root.DropDownItems) i.Checked = (float)i.Tag! == value;
            };
            root.DropDownItems.Add(item);
        }
        root.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripMenuItem i in root.DropDownItems) i.Checked = MathF.Abs((float)i.Tag! - get()) < 0.001f;
        };
        return root;
    }

    /// <summary>Starts a new instance (it waits for this one to exit) and exits.</summary>
    void RestartApp()
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restart") { UseShellExecute = false }); } catch { return; }
        ExitThread();
    }

    void Save() { _bridge.Settings.Save(); _bridge.ApplySettings(); _form?.Reload(); }

    void ShowSettings()
    {
        if (_form == null || _form.IsDisposed)
        {
            _form = new SettingsForm(_bridge, IconFor(Bridge.State.Connected)) { Restart = RestartApp };
            _form.FormClosed += (_, _) => _form = null;
            _form.Show();
        }
        if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;
        _form.Activate();
    }

    public static Color ColorFor(Bridge.State st) => st switch
    {
        Bridge.State.Connected => Color.FromArgb(46, 204, 113),
        Bridge.State.Waiting or Bridge.State.Starting => Color.FromArgb(160, 160, 160),
        _ => Color.FromArgb(231, 76, 60),
    };

    void OnStatus(Bridge.State st, string text)
    {
        _status.Text = text;
        _icon.Icon = IconFor(st);
        _icon.Text = ("MadCatzBridge: " + text) is var t && t.Length > 127 ? t[..127] : t;
        // Balloon notifications only for important changes.
        bool important = st is Bridge.State.VJoyMissing or Bridge.State.VJoyConfig or Bridge.State.VJoyBusy or Bridge.State.NoDriver or Bridge.State.NoResponse
            || (st == Bridge.State.Connected && _lastNotified != Bridge.State.Connected && _lastNotified != Bridge.State.Starting);
        if (important && st != _lastNotified)
            _icon.ShowBalloonTip(4000, "MadCatzBridge", text, st == Bridge.State.Connected ? ToolTipIcon.Info : ToolTipIcon.Warning);
        if (st != Bridge.State.Waiting) _lastNotified = st;
    }

    /// <summary>Draws a simple steering wheel; the color shows the state.</summary>
    Icon IconFor(Bridge.State st)
    {
        if (_icons.TryGetValue(st, out var cached)) return cached;
        Color c = ColorFor(st);
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(c, 4f);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            g.DrawLine(pen, 5, 15, 27, 15);
            g.DrawLine(pen, 16, 15, 16, 28);
            using var hub = new SolidBrush(c);
            g.FillEllipse(hub, 11, 10, 10, 10);
        }
        var icon = Icon.FromHandle(bmp.GetHicon());
        _icons[st] = icon;
        return icon;
    }

    static void OpenFile(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    public static bool IsAutostart()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(RunName) is string;
    }

    public static void SetAutostart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(RunName, false);
    }

    protected override void ExitThreadCore()
    {
        _form?.Close();
        _icon.Visible = false;
        _cts.Cancel();
        _worker.Join(3000); // leaves the wheel without force before exiting
        _icon.Dispose();
        base.ExitThreadCore();
    }
}
