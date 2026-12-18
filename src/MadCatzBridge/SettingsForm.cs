using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

/// <summary>Settings window: status, live inputs, pedal and force feedback settings.</summary>
sealed class SettingsForm : Form
{
    readonly Bridge _bridge;
    readonly Settings _s;
    readonly Label _statusText = new() { AutoSize = true, MaximumSize = new Size(400, 0) };
    readonly Panel _statusDot = new() { Size = new Size(14, 14), Margin = new Padding(3, 4, 6, 3) };
    readonly Bar _steer = new() { Centered = true }, _throttle = new(), _brake = new();
    readonly Label _buttons = new() { AutoSize = true, Text = "—" };
    readonly TrackBar _gain = new() { Minimum = 0, Maximum = 150, TickFrequency = 25, SmallChange = 5, LargeChange = 25, Width = 260 };
    readonly TrackBar _damper = new() { Minimum = 0, Maximum = 100, TickFrequency = 25, SmallChange = 5, LargeChange = 25, Width = 260 };
    readonly Label _gainVal = new() { AutoSize = true }, _damperVal = new() { AutoSize = true };
    readonly CheckBox _invert = new() { Text = L.T("Invertir fuerza", "Invert force"), AutoSize = true };
    readonly ComboBox _thrCurve = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    readonly ComboBox _brkCurve = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    readonly TrackBar _deadzone = new() { Minimum = 0, Maximum = 10, TickFrequency = 1, SmallChange = 1, LargeChange = 2, Width = 260 };
    readonly Label _deadzoneVal = new() { AutoSize = true };
    readonly CheckBox _autostart = new() { Text = L.T("Iniciar con Windows", "Start with Windows"), AutoSize = true };
    readonly CheckBox _menuSafe = new() { Text = L.T("Pedales compatibles con menús (AMS2)", "Menu-safe pedals (AMS2)"), AutoSize = true };
    readonly CheckBox _rename = new() { Text = L.T("Mostrar como \"Mad Catz Racing Wheel\" en los juegos", "Show as \"Mad Catz Racing Wheel\" in games"), AutoSize = true };
    readonly ComboBox _language =new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    readonly Label _testHint = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 50 };
    bool _dpadTrusted, _loading;

    /// <summary>Set by the tray app: restarts MadCatzBridge (to apply a language change).</summary>
    public Action? Restart;

    static readonly (string label, float exp)[] Curves =
    {
        (L.T("Lineal", "Linear"), 1f), (L.T("Suave", "Soft"), 1.5f), (L.T("Más suave", "Softer"), 2f),
        (L.T("Muy suave", "Very soft"), 2.5f), (L.T("Máxima", "Maximum"), 3f),
    };
    static readonly (string label, string code)[] Languages =
        { (L.T("Automático (Windows)", "Automatic (Windows)"), "auto"), ("Español", "es"), ("English", "en") };

    static readonly string CalibrationHelp = L.T(
        "Si el acelerador o el freno llegan al 100 % mucho antes del fondo, recalibra el volante:\n\n" +
        "1. Cierra MadCatzBridge (clic derecho en el icono → Salir) y desconecta el USB del volante, dejándolo conectado a la corriente.\n\n" +
        "2. Mantén presionados cruceta izquierda + cruceta derecha + X y, sin soltarlos, vuelve a conectar el USB. " +
        "La luz sobre el botón Xbox parpadea.\n\n" +
        "3. Aprieta y suelta todas las levas, y pisa a fondo y suelta el acelerador y el freno, un par de veces cada uno.\n\n" +
        "4. Presiona View + Menu para salir del modo calibración.\n\n" +
        "5. Abre MadCatzBridge y comprueba aquí que las barras recorren todo el pedal.",
        "If the throttle or brake reach 100 % well before the end of travel, recalibrate the wheel:\n\n" +
        "1. Close MadCatzBridge (right-click the icon → Exit) and unplug the wheel's USB cable, leaving it connected to power.\n\n" +
        "2. Hold d-pad left + d-pad right + X and, while holding them, plug the USB cable back in. " +
        "The light above the Xbox button blinks.\n\n" +
        "3. Squeeze and release all paddles, and fully press and release the throttle and brake, a couple of times each.\n\n" +
        "4. Press View + Menu to leave calibration mode.\n\n" +
        "5. Open MadCatzBridge and check here that the bars follow the whole pedal travel.");

    // Buttons shown in the live view: (name, byte, bit) of input report 0x20
    static readonly (string name, int b, int bit)[] Buttons =
    {
        ("A", 0, 4), ("B", 0, 5), ("X", 0, 6), ("Y", 0, 7),
        (L.T("Leva izq.", "L paddle"), 1, 4), (L.T("Leva der.", "R paddle"), 1, 5),
        ("View", 0, 3), ("Menu", 0, 2), ("↑", 1, 0), ("↓", 1, 1), ("←", 1, 2), ("→", 1, 3),
    };

    public SettingsForm(Bridge bridge, Icon icon)
    {
        _bridge = bridge; _s = bridge.Settings;
        Text = L.T("MadCatzBridge — configuración", "MadCatzBridge — settings");
        Icon = icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9f);
        Padding = new Padding(12);

        var root = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        Controls.Add(root);

        // --- Status ---
        var status = Row(); status.Controls.Add(_statusDot); status.Controls.Add(_statusText);
        root.Controls.Add(Group(L.T("Estado", "Status"), status));

        // --- Live wheel ---
        var live = Table(2);
        AddRow(live, L.T("Volante", "Steering"), _steer);
        AddRow(live, L.T("Acelerador", "Throttle"), _throttle);
        AddRow(live, L.T("Freno", "Brake"), _brake);
        AddRow(live, L.T("Botones", "Buttons"), _buttons);
        root.Controls.Add(Group(L.T("Volante y pedales", "Wheel and pedals"), live));

        // --- Pedals ---
        var ped = Table(3);
        foreach (var cb in new[] { _thrCurve, _brkCurve }) foreach (var (label, _) in Curves) cb.Items.Add(label);
        AddRow(ped, L.T("Curva acelerador", "Throttle curve"), _thrCurve);
        AddRow(ped, L.T("Curva freno", "Brake curve"), _brkCurve);
        AddRow(ped, L.T("Zona muerta", "Dead zone"), _deadzone, _deadzoneVal);
        var pedHint = Hint(L.T("Una curva más suave da más control al principio del recorrido. La zona muerta ignora el ruido del pedal en reposo.",
                               "A softer curve gives finer control at the start of the travel. The dead zone ignores pedal noise at rest."));
        ped.Controls.Add(pedHint, 1, ped.RowCount++); ped.SetColumnSpan(pedHint, 2);
        var calib = new Button { Text = L.T("Cómo calibrar los pedales...", "How to calibrate the pedals..."), AutoSize = true };
        calib.Click += (_, _) => MessageBox.Show(this, CalibrationHelp, L.T("Calibrar pedales", "Calibrate pedals"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        ped.Controls.Add(calib, 1, ped.RowCount++); ped.SetColumnSpan(calib, 2);
        ped.Controls.Add(_menuSafe, 0, ped.RowCount++); ped.SetColumnSpan(_menuSafe, 2);
        var safeHint = Hint(L.T("Úsalo si los menús del juego se mueven solos: el acelerador pasa del eje Y al eje Rz. Reasigna el acelerador en el juego.",
                                "Use it if the game's menus scroll on their own: the throttle moves from the Y axis to Rz. Rebind the throttle in game."));
        ped.Controls.Add(safeHint, 0, ped.RowCount++); ped.SetColumnSpan(safeHint, 2);
        root.Controls.Add(Group(L.T("Pedales", "Pedals"), ped));

        // --- Force feedback ---
        var ffb = Table(3);
        AddRow(ffb, L.T("Fuerza", "Force"), _gain, _gainVal);
        AddRow(ffb, L.T("Amortiguación", "Damper"), _damper, _damperVal);
        ffb.Controls.Add(new Label(), 0, 2); ffb.Controls.Add(_invert, 1, 2);
        var invHint = Hint(L.T("Si en el juego el volante se va hacia un lado en vez de volver al centro, cambia esta opción.",
                               "If in game the wheel runs off to one side instead of returning to center, toggle this option."));
        ffb.Controls.Add(invHint, 1, 3); ffb.SetColumnSpan(invHint, 2);

        var testRow = Row();
        var left = new Button { Text = L.T("◀  Empujar a la izquierda", "◀  Push left"), AutoSize = true };
        var right = new Button { Text = L.T("Empujar a la derecha  ▶", "Push right  ▶"), AutoSize = true };
        left.Click += (_, _) => Test(-0.4f);
        right.Click += (_, _) => Test(+0.4f);
        testRow.Controls.Add(left); testRow.Controls.Add(right);
        ffb.Controls.Add(new Label { Text = L.T("Probar", "Test"), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        ffb.Controls.Add(testRow, 1, 4); ffb.SetColumnSpan(testRow, 2);
        ffb.Controls.Add(_testHint, 1, 5); ffb.SetColumnSpan(_testHint, 2);
        root.Controls.Add(Group("Force feedback", ffb));

        // --- General ---
        var gen = Table(2);
        foreach (var (label, _) in Languages) _language.Items.Add(label);
        AddRow(gen, L.T("Idioma", "Language"), _language);
        gen.Controls.Add(_autostart, 0, gen.RowCount++); gen.SetColumnSpan(_autostart, 2);
        gen.Controls.Add(_rename, 0, gen.RowCount++); gen.SetColumnSpan(_rename, 2);
        var renameHint = Hint(L.T("Cambia el nombre que muestran los juegos DirectInput (vuelve a abrir el juego). Puede que tengas que reasignar los controles.",
                                  "Changes the name DirectInput games show (reopen the game). You may need to rebind your controls."));
        gen.Controls.Add(renameHint, 0, gen.RowCount++); gen.SetColumnSpan(renameHint, 2);
        var links = Row();
        var log = new Button { Text = L.T("Abrir registro", "Open log"), AutoSize = true };
        var joy = new Button { Text = L.T("Abrir joy.cpl", "Open joy.cpl"), AutoSize = true };
        log.Click += (_, _) => Open(Program.LogPath);
        joy.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("control.exe", "joy.cpl") { UseShellExecute = true }); } catch { } };
        links.Controls.Add(log); links.Controls.Add(joy);
        gen.Controls.Add(links, 0, gen.RowCount++); gen.SetColumnSpan(links, 2);
        root.Controls.Add(Group("General", gen));

        // --- Footer ---
        var foot = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Width = 420, Margin = new Padding(3, 6, 3, 0) };
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foot.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foot.Controls.Add(new Label
        {
            AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, MaximumSize = new Size(330, 0),
            Text = $"v{typeof(Program).Assembly.GetName().Version?.ToString(3)} · " +
                   L.T("En el juego: X = volante, Y (o Rz) = acelerador, Z = freno",
                       "In game: X = steering, Y (or Rz) = throttle, Z = brake"),
        }, 0, 0);
        var close = new Button { Text = L.T("Cerrar", "Close"), AutoSize = true, Anchor = AnchorStyles.Right };
        close.Click += (_, _) => Close();
        foot.Controls.Add(close, 1, 0);
        root.Controls.Add(foot);
        CancelButton = close;

        // --- Events ---
        Reload();
        _gain.ValueChanged += (_, _) => { if (_loading) return; _s.Gain = _gain.Value / 100f; Changed(); };
        _damper.ValueChanged += (_, _) => { if (_loading) return; _s.Damper = _damper.Value / 100f; Changed(); };
        _invert.CheckedChanged += (_, _) => { if (_loading) return; _s.Invert = _invert.Checked; Changed(); };
        _thrCurve.SelectedIndexChanged += (_, _) => { if (_loading) return; _s.ThrottleCurve = Curves[_thrCurve.SelectedIndex].exp; Changed(); };
        _brkCurve.SelectedIndexChanged += (_, _) => { if (_loading) return; _s.BrakeCurve = Curves[_brkCurve.SelectedIndex].exp; Changed(); };
        _deadzone.ValueChanged += (_, _) => { if (_loading) return; _s.PedalDeadzone = _deadzone.Value / 100f; Changed(); };
        _autostart.CheckedChanged += (_, _) => { if (!_loading) TrayApp.SetAutostart(_autostart.Checked); };
        _menuSafe.CheckedChanged += (_, _) => { if (_loading) return; _s.MenuSafePedals = _menuSafe.Checked; Changed(); };
        _rename.CheckedChanged += (_, _) => { if (_loading) return; _s.RenameDevice = _rename.Checked; _s.Save(); DeviceName.Apply(_s.RenameDevice); };
        _language.SelectedIndexChanged +=(_, _) => { if (!_loading) LanguageChanged(); };

        _bridge.StatusChanged += OnStatus;
        OnStatusUi(_bridge.Status, _bridge.StatusText);
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); _bridge.StatusChanged -= OnStatus; };
    }

    /// <summary>Loads all controls from the settings (also reflects changes made from the tray menu).</summary>
    public void Reload()
    {
        _loading = true;
        static int Nearest(float exp) => Array.IndexOf(Curves, Curves.OrderBy(c => MathF.Abs(c.exp - exp)).First());
        _gain.Value = Math.Clamp((int)MathF.Round(_s.Gain * 100), 0, 150);
        _damper.Value = Math.Clamp((int)MathF.Round(_s.Damper * 100), 0, 100);
        _invert.Checked = _s.Invert;
        _thrCurve.SelectedIndex = Nearest(_s.ThrottleCurve);
        _brkCurve.SelectedIndex = Nearest(_s.BrakeCurve);
        _deadzone.Value = Math.Clamp((int)MathF.Round(_s.PedalDeadzone * 100), 0, 10);
        _autostart.Checked = TrayApp.IsAutostart();
        _rename.Checked = _s.RenameDevice;
        _menuSafe.Checked = _s.MenuSafePedals;
        _menuSafe.Enabled = _bridge.HasRz;
        _language.SelectedIndex = Math.Max(0, Array.FindIndex(Languages, l => l.code == _s.Language));
        _loading = false;
        UpdateLabels();
    }

    void Changed()
    {
        _s.Save();
        _bridge.ApplySettings();
        UpdateLabels();
    }

    void LanguageChanged()
    {
        _s.Language = Languages[_language.SelectedIndex].code;
        _s.Save();
        // Ask in the newly chosen language
        L.Init(_s.Language);
        var answer = MessageBox.Show(this,
            L.T("El idioma se aplica al reiniciar MadCatzBridge. ¿Reiniciar ahora?", "The language applies after restarting MadCatzBridge. Restart now?"),
            "MadCatzBridge", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer == DialogResult.Yes) Restart?.Invoke();
    }

    void UpdateLabels()
    {
        _gainVal.Text = $"{_gain.Value} %";
        _damperVal.Text = _damper.Value == 0 ? L.T("Ninguna", "None") : $"{_damper.Value} %";
        _deadzoneVal.Text = $"{_deadzone.Value} %";
    }

    void Test(float force)
    {
        _testHint.Text = _bridge.TestForce(force, 600)
            ? (force < 0 ? L.T("Debería girar hacia la izquierda.", "It should turn left.") : L.T("Debería girar hacia la derecha.", "It should turn right."))
            : L.T("El volante no está conectado.", "The wheel is not connected.");
    }

    void OnStatus(Bridge.State st, string text) { if (IsHandleCreated) BeginInvoke(() => OnStatusUi(st, text)); }

    void OnStatusUi(Bridge.State st, string text)
    {
        _statusText.Text = text;
        _statusDot.BackColor = TrayApp.ColorFor(st);
    }

    void Tick()
    {
        bool on = _bridge.Status == Bridge.State.Connected;
        var w = _bridge.Wheel;
        string game = L.T("juego", "game");
        _steer.Value = on ? (w.Steering - 32767.5f) / 32767.5f : 0;
        float thr = _s.MapPedal(w.Throttle, _s.ThrottleCurve), brk = _s.MapPedal(w.Brake, _s.BrakeCurve);
        _throttle.Value = on ? thr : 0; _throttle.Raw = on ? w.Throttle / 65535f : 0;
        _brake.Value = on ? brk : 0; _brake.Raw = on ? w.Brake / 65535f : 0;
        _steer.Label = on ? $"{(w.Steering - 32767.5f) / 32767.5f * 450:+0;-0;0}°" : "";
        _throttle.Label = on ? $"{game} {thr * 100:0} %   ·   pedal {w.Throttle * 100 / 65535} %" : "";
        _brake.Label = on ? $"{game} {brk * 100:0} %   ·   pedal {w.Brake * 100 / 65535} %" : "";
        var pressed = new List<string>();
        if (on && w.Raw.Length >= 2)
        {
            if ((w.Raw[1] & 0x0F) == 0) _dpadTrusted = true; // the d-pad reads 0x0A at power-up until it is used
            foreach (var (name, b, bit) in Buttons)
                if ((w.Raw[b] >> bit & 1) != 0 && !(b == 1 && bit < 4 && !_dpadTrusted)) pressed.Add(name);
            if (_bridge.GuidePressed) pressed.Add("Xbox");
            // Bits not in the map (helps discover new buttons)
            for (int b = 0; b < 2; b++)
                for (int bit = 0; bit < 8; bit++)
                    if ((w.Raw[b] >> bit & 1) != 0 && !Buttons.Any(x => x.b == b && x.bit == bit) && !(b == 0 && bit < 2))
                        pressed.Add($"?{b}.{bit}?");
        }
        string t = pressed.Count > 0 ? string.Join("  ", pressed) : "—";
        if (_buttons.Text != t) _buttons.Text = t;
    }

    // ---------- layout helpers ----------

    static Label Hint(string text) => new() { AutoSize = true, MaximumSize = new Size(380, 0), ForeColor = SystemColors.GrayText, Text = text };

    static FlowLayoutPanel Row() => new() { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0) };

    static TableLayoutPanel Table(int cols)
    {
        var t = new TableLayoutPanel { ColumnCount = cols, AutoSize = true };
        for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return t;
    }

    static void AddRow(TableLayoutPanel t, string label, params Control[] cells)
    {
        int r = t.RowCount++;
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, r);
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i].Anchor = AnchorStyles.Left;
            t.Controls.Add(cells[i], i + 1, r);
        }
    }

    static GroupBox Group(string title, Control content)
    {
        var g = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(420, 0), Padding = new Padding(8, 4, 8, 6) };
        content.Dock = DockStyle.Fill;
        g.Controls.Add(content);
        return g;
    }

    static void Open(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }

    /// <summary>Simple horizontal bar; centered for the steering.</summary>
    sealed class Bar : Control
    {
        float _value, _raw;
        string _label = "";
        public bool Centered;
        /// <summary>Raw reading (thin line under the bar), to compare with what the game receives.</summary>
        public float Raw { get => _raw; set { if (_raw != value) { _raw = value; Invalidate(); } } }
        public float Value { get => _value; set { if (_value != value) { _value = value; Invalidate(); } } }
        public string Label { get => _label; set { if (_label != value) { _label = value; Invalidate(); } } }

        public Bar()
        {
            Size = new Size(260, 18);
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            g.FillRectangle(SystemBrushes.ControlLight, r);
            using var fill = new SolidBrush(Color.FromArgb(52, 152, 219));
            if (Centered)
            {
                int mid = Width / 2, len = (int)(Math.Clamp(_value, -1f, 1f) * (Width / 2f));
                g.FillRectangle(fill, len >= 0 ? new Rectangle(mid, 1, len, Height - 2) : new Rectangle(mid + len, 1, -len, Height - 2));
                g.DrawLine(SystemPens.ControlDark, mid, 0, mid, Height);
            }
            else
            {
                g.FillRectangle(fill, 1, 1, (int)(Math.Clamp(_value, 0f, 1f) * (Width - 2)), Height - 2);
                using var rawBrush = new SolidBrush(Color.FromArgb(230, 126, 34));
                g.FillRectangle(rawBrush, 1, Height - 4, (int)(Math.Clamp(_raw, 0f, 1f) * (Width - 2)), 3);
            }
            g.DrawRectangle(SystemPens.ControlDark, r);
            if (_label.Length > 0)
                TextRenderer.DrawText(g, _label, Font, r, SystemColors.ControlText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
