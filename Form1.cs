using System.Drawing.Drawing2D;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace DeskLights;

public partial class Form1 : Form
{
    private enum GarlandPalette { Rgby, WarmYellow, Violet, Custom }
    private enum GarlandMode { Static, Twinkle, TwinkleAndSwap }

    private sealed class SavedSettings
    {
        public int Version { get; set; }
        public bool Enabled { get; set; } = true;
        public GarlandPalette Palette { get; set; } = GarlandPalette.Rgby;
        public GarlandMode Mode { get; set; } = GarlandMode.Twinkle;
        public string CustomColor { get; set; } = "#FF8A65";
        public int VerticalPosition { get; set; }
        public int FlickerSpeed { get; set; } = 100;
        public int Elasticity { get; set; } = 85;
        public int Sag { get; set; }
        public string Language { get; set; } = "System";
    }

    private readonly SavedSettings settings = LoadSettings();
    private readonly List<GarlandOverlay> overlays = [];
    private readonly NotifyIcon tray = new();
    private readonly ToggleSwitch enabledBox = new();
    private readonly CheckBox startupBox = new();
    private readonly ComboBox paletteBox = new();
    private readonly ComboBox modeBox = new();
    private readonly ComboBox languageBox = new();
    private readonly Label languageLabel = new();
    private readonly RoundedCard languageContainer = new() { Radius = 10 };
    private readonly ContextMenuStrip trayMenu = new();
    private ToolStripMenuItem? trayToggleItem;
    private readonly Button customColorButton = new();
    private readonly ModernSlider positionSlider = new();
    private readonly ModernSlider speedSlider = new();
    private readonly ModernSlider elasticitySlider = new();
    private readonly ModernSlider sagSlider = new();
    private readonly Label positionValue = new();
    private readonly Label speedValue = new();
    private readonly Label elasticityValue = new();
    private readonly Label sagValue = new();
    private readonly Panel settingsPanel = new();
    private readonly Panel titleBar = new();
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 20 };
    private Color customColor;
    private float elapsed;
    private Point previousCursorPosition;
    private bool hasPreviousCursorPosition;
    private bool syncingStartupBox;
    private readonly bool startInTray;
    private bool localizing;
    private bool IsEnglish => settings.Language == "English"
        || (settings.Language == "System" && !System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase));

    private static readonly Dictionary<string, string> EnglishText = new(StringComparer.Ordinal)
    {
        ["гирлянда на рабочем столе"] = "desktop lights", ["Настройки гирлянды"] = "Light settings",
        ["Цвет, движение и положение на экране"] = "Color, motion and screen position", ["Язык"] = "Language",
        ["Включить гирлянду"] = "Enable lights", ["Запускать при старте Windows"] = "Start with Windows",
        ["Не удалось изменить автозапуск: {0}"] = "Could not change startup setting: {0}",
        ["Цвет гирлянды"] = "Light color", ["Тёплый жёлтый"] = "Warm yellow", ["Фиолетовый"] = "Violet",
        ["Свой цвет…"] = "Custom color…", ["Свой RGB…"] = "Custom RGB…", ["Выбрать цвет…"] = "Choose color…",
        ["Режим гирлянды"] = "Light mode", ["Статично"] = "Static", ["Мерцание"] = "Twinkle",
        ["Мерцание с подменой"] = "Twinkle and swap", ["Положение по вертикали"] = "Vertical position",
        ["Скорость мерцания"] = "Twinkle speed", ["Упругость"] = "Elasticity", ["Провисание нити"] = "String sag",
        ["Открыть настройки"] = "Open settings", ["Выход"] = "Exit", ["Не удалось открыть настройки запуска Windows."] = "Could not open Windows startup settings.",
        ["Верх экрана"] = "Top of screen", ["Низ экрана"] = "Bottom of screen",
        ["% выше верхнего края"] = "% above the top edge", ["% высоты экрана"] = "% of screen height",
        ["% — нить натянута"] = "% — string is taut", ["% — длина между креплениями"] = "% — length between anchors",
        ["% длины нити"] = "% of string length"
    };

    private static readonly Color[] RgbyColors = [Color.FromArgb(242, 73, 73), Color.FromArgb(98, 202, 111), Color.FromArgb(91, 157, 245), Color.FromArgb(255, 207, 91)];
    private static readonly Color[] VioletColors = [Color.FromArgb(190, 132, 255), Color.FromArgb(134, 105, 235), Color.FromArgb(239, 133, 225), Color.FromArgb(111, 155, 255)];

    public Form1(bool startInTray = false)
    {
        InitializeComponent();
        this.startInTray = startInTray;
        customColor = ParseColor(settings.CustomColor, Color.FromArgb(255, 138, 101));
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        BuildSettingsWindow();
        BuildTrayIcon();
        ApplyLocalization();
        SyncSettingsToControls();
        RebuildOverlays();
        animationTimer.Tick += (_, _) =>
        {
            elapsed += animationTimer.Interval / 1000f * settings.FlickerSpeed / 100f;
            var cursor = Cursor.Position;
            var previousCursor = hasPreviousCursorPosition ? previousCursorPosition : cursor;
            foreach (var overlay in overlays)
            {
                overlay.StepPhysics(previousCursor, cursor, animationTimer.Interval / 1000f);
                overlay.Invalidate();
            }
            previousCursorPosition = cursor;
            hasPreviousCursorPosition = true;
        };
        animationTimer.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing && !allowExit)
            {
                e.Cancel = true;
                Hide();
                TopMost = false;
            }
            else
            {
                SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                animationTimer.Stop();
                tray.Visible = false;
                tray.Dispose();
                foreach (var overlay in overlays) overlay.Close();
            }
        };
        Shown += (_, _) =>
        {
            if (this.startInTray)
            {
                Hide();
                TopMost = false;
                return;
            }
            TopMost = true;
            BringToFront();
            Activate();
        };
    }

    private void BuildSettingsWindow()
    {
        Text = "Desk Lights — гирлянда";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = true;
        ClientSize = new Size(480, 560);
        MinimumSize = Size;
        MaximumSize = Size;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(243, 245, 249);

        titleBar.Dock = DockStyle.Top;
        titleBar.Height = 48;
        titleBar.BackColor = Color.White;
        var title = new Label { Text = "Desk Lights", Font = new Font("Segoe UI Semibold", 11), ForeColor = Color.FromArgb(39, 49, 67), AutoSize = true, Location = new Point(18, 15) };
        // Keep the language control in the fixed title bar so scrolling the settings cannot hide it.
        languageContainer.Location = new Point(184, 7);
        languageContainer.Size = new Size(208, 34);
        languageContainer.BackColor = Color.FromArgb(244, 246, 250);
        languageLabel.Text = "ЯЗЫК";
        languageLabel.Font = new Font("Segoe UI Semibold", 8.5f);
        languageLabel.ForeColor = Color.FromArgb(94, 107, 130);
        languageLabel.TextAlign = ContentAlignment.MiddleLeft;
        languageLabel.Size = new Size(48, 20);
        languageLabel.Location = new Point(10, 7);
        languageBox.DropDownStyle = ComboBoxStyle.DropDownList;
        languageBox.FlatStyle = FlatStyle.Flat;
        languageBox.Font = new Font("Segoe UI", 9);
        languageBox.BackColor = Color.FromArgb(244, 246, 250);
        languageBox.ForeColor = Color.FromArgb(39, 49, 67);
        languageBox.Items.AddRange(["System", "Русский", "English"]);
        languageBox.Location = new Point(60, 3);
        languageBox.Size = new Size(136, 28);
        languageBox.SelectedIndexChanged += (_, _) =>
        {
            if (localizing || languageBox.SelectedIndex < 0) return;
            settings.Language = languageBox.SelectedIndex switch { 1 => "Русский", 2 => "English", _ => "System" };
            SaveSettings();
            ApplyLocalization();
        };
        var minimizeButton = CreateTitleButton("—");
        minimizeButton.Location = new Point(400, 8);
        minimizeButton.Click += (_, _) => WindowState = FormWindowState.Minimized;
        var closeButton = CreateTitleButton("×");
        closeButton.Location = new Point(438, 8);
        closeButton.Click += (_, _) => Close();
        titleBar.Controls.AddRange([title, languageContainer, minimizeButton, closeButton]);
        languageContainer.Controls.Add(languageLabel);
        languageContainer.Controls.Add(languageBox);
        titleBar.MouseDown += BeginWindowDrag;
        title.MouseDown += BeginWindowDrag;

        settingsPanel.Dock = DockStyle.Fill;
        settingsPanel.AutoScroll = true;
        settingsPanel.BackColor = Color.FromArgb(243, 245, 249);
        Controls.Add(settingsPanel);
        Controls.Add(titleBar);
        titleBar.BringToFront();

        settingsPanel.Controls.Add(new Label { Text = "Настройки гирлянды", Font = new Font("Segoe UI Semibold", 17), ForeColor = Color.FromArgb(35, 44, 60), AutoSize = true, Location = new Point(20, 53) });
        settingsPanel.Controls.Add(new Label { Text = "Цвет, движение и положение на экране", Font = new Font("Segoe UI", 9.5f), ForeColor = Color.FromArgb(119, 130, 148), AutoSize = true, Location = new Point(22, 84) });

        var enableCard = CreateCard(114, 104);
        enableCard.Controls.Add(new Label { Text = "Включить гирлянду", Font = new Font("Segoe UI Semibold", 10), ForeColor = Color.FromArgb(48, 58, 76), AutoSize = true, Location = new Point(15, 22) });
        enabledBox.Location = new Point(367, 16);
        enableCard.Controls.Add(enabledBox);
        enabledBox.CheckedChanged += (_, _) => { settings.Enabled = enabledBox.Checked; ApplyEnabled(); SaveSettings(); };

        startupBox.Text = "Запускать при старте Windows";
        startupBox.AutoSize = true;
        startupBox.FlatStyle = FlatStyle.Flat;
        startupBox.BackColor = Color.White;
        startupBox.ForeColor = Color.FromArgb(65, 76, 96);
        startupBox.Font = new Font("Segoe UI", 9.5f);
        startupBox.Cursor = Cursors.Hand;
        startupBox.Location = new Point(13, 61);
        startupBox.CheckedChanged += (_, _) =>
        {
            if (syncingStartupBox) return;
            try
            {
                SetStartupRegistration(startupBox.Checked);
            }
            catch (Exception ex)
            {
                syncingStartupBox = true;
                startupBox.Checked = IsStartupRegistered();
                syncingStartupBox = false;
                MessageBox.Show(this, IsEnglish ? $"Could not change startup setting: {ex.Message}" : $"Не удалось изменить автозапуск: {ex.Message}", "Desk Lights", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
        enableCard.Controls.Add(startupBox);

        var paletteCard = CreateCard(230, 96);
        paletteCard.Controls.Add(CreateCardLabel("Цвет гирлянды", 15, 10));
        paletteBox.DropDownStyle = ComboBoxStyle.DropDownList;
        paletteBox.FlatStyle = FlatStyle.Flat;
        paletteBox.Font = new Font("Segoe UI", 9.5f);
        paletteBox.BackColor = Color.FromArgb(248, 249, 252);
        paletteBox.ForeColor = Color.FromArgb(48, 58, 76);
        paletteBox.Items.AddRange(IsEnglish ? ["RGBY", "Warm yellow", "Violet", "Custom color…"] : ["RGBY", "Тёплый жёлтый", "Фиолетовый", "Свой цвет…"]);
        paletteBox.Location = new Point(12, 39);
        paletteBox.Size = new Size(236, 30);
        paletteBox.SelectedIndexChanged += (_, _) =>
        {
            if (paletteBox.SelectedIndex < 0) return;
            settings.Palette = (GarlandPalette)paletteBox.SelectedIndex;
            if (settings.Palette == GarlandPalette.Custom) ChooseCustomColor();
            UpdateCustomButton(); SaveSettings(); InvalidateOverlays();
        };
        paletteCard.Controls.Add(paletteBox);

        customColorButton.Location = new Point(260, 39);
        customColorButton.Size = new Size(146, 30);
        customColorButton.Text = "Свой RGB…";
        customColorButton.FlatStyle = FlatStyle.Flat;
        customColorButton.FlatAppearance.BorderSize = 0;
        customColorButton.UseVisualStyleBackColor = false;
        customColorButton.Font = new Font("Segoe UI Semibold", 9);
        customColorButton.Cursor = Cursors.Hand;
        customColorButton.Click += (_, _) => ChooseCustomColor();
        paletteCard.Controls.Add(customColorButton);

        var modeCard = CreateCard(338, 82);
        modeCard.Controls.Add(CreateCardLabel("Режим гирлянды", 15, 9));
        modeBox.DropDownStyle = ComboBoxStyle.DropDownList;
        modeBox.FlatStyle = FlatStyle.Flat;
        modeBox.Font = new Font("Segoe UI", 9.5f);
        modeBox.BackColor = Color.FromArgb(248, 249, 252);
        modeBox.ForeColor = Color.FromArgb(48, 58, 76);
        modeBox.Items.AddRange(IsEnglish ? ["Static", "Twinkle", "Twinkle and swap"] : ["Статично", "Мерцание", "Мерцание с подменой"]);
        modeBox.Location = new Point(12, 34);
        modeBox.Size = new Size(394, 30);
        modeBox.SelectedIndexChanged += (_, _) => { if (modeBox.SelectedIndex < 0) return; settings.Mode = (GarlandMode)modeBox.SelectedIndex; UpdateSpeedControl(); SaveSettings(); InvalidateOverlays(); };
        modeCard.Controls.Add(modeBox);

        var positionCard = CreateSliderCard("Положение по вертикали", positionValue, positionSlider, 430);
        positionSlider.Minimum = -20; positionSlider.Maximum = 100; positionSlider.TickFrequency = 10;
        positionSlider.Size = new Size(394, 38);
        positionSlider.Scroll += (_, _) => { settings.VerticalPosition = positionSlider.Value; UpdatePositionValue(); PositionOverlays(); SaveSettings(); };

        var speedCard = CreateSliderCard("Скорость мерцания", speedValue, speedSlider, 532);
        speedSlider.Minimum = 25; speedSlider.Maximum = 300; speedSlider.TickFrequency = 25;
        speedSlider.Size = new Size(394, 38);
        speedSlider.Scroll += (_, _) => { settings.FlickerSpeed = speedSlider.Value; UpdateSpeedValue(); SaveSettings(); };

        var elasticityCard = CreateSliderCard("Упругость", elasticityValue, elasticitySlider, 634);
        elasticitySlider.Minimum = 0; elasticitySlider.Maximum = 100; elasticitySlider.TickFrequency = 10;
        elasticitySlider.Size = new Size(394, 38);
        elasticitySlider.Scroll += (_, _) => { settings.Elasticity = elasticitySlider.Value; UpdateElasticityValue(); SaveSettings(); };

        var sagCard = CreateSliderCard("Провисание нити", sagValue, sagSlider, 736);
        sagSlider.Minimum = -70; sagSlider.Maximum = 5; sagSlider.TickFrequency = 5;
        sagSlider.Size = new Size(394, 38);
        sagSlider.Scroll += (_, _) => { settings.Sag = sagSlider.Value; UpdateSagValue(); SaveSettings(); foreach (var overlay in overlays) overlay.UpdateSag(); };
    }

    private RoundedCard CreateCard(int top, int height)
    {
        var card = new RoundedCard { Location = new Point(18, top), Size = new Size(430, height), BackColor = Color.White, Radius = 14 };
        settingsPanel.Controls.Add(card);
        return card;
    }

    private Label CreateCardLabel(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        Location = new Point(x, y),
        Font = new Font("Segoe UI Semibold", 9.5f),
        ForeColor = Color.FromArgb(65, 76, 96)
    };

    private RoundedCard CreateSliderCard(string text, Label value, ModernSlider slider, int top)
    {
        var card = CreateCard(top, 94);
        card.Controls.Add(CreateCardLabel(text, 14, 11));
        value.AutoSize = false;
        value.Size = new Size(200, 21);
        value.TextAlign = ContentAlignment.MiddleRight;
        value.Location = new Point(216, 9);
        value.Font = new Font("Segoe UI", 9);
        value.ForeColor = Color.FromArgb(94, 107, 130);
        card.Controls.Add(value);
        slider.Location = new Point(12, 43);
        card.Controls.Add(slider);
        return card;
    }

    private static Button CreateTitleButton(string text)
    {
        var button = new Button { Text = text, Size = new Size(34, 30), FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Color.FromArgb(87, 98, 118), Font = new Font("Segoe UI", 12), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 242, 248);
        return button;
    }

    private void BeginWindowDrag(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width <= 0 || Height <= 0) return;
        using var path = RoundedCard.CreateRoundedPath(new Rectangle(0, 0, Width, Height), 16);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    private void BuildTrayIcon()
    {
        trayMenu.Items.Add("Открыть настройки", null, (_, _) => ShowSettings());
        trayToggleItem = (ToolStripMenuItem)trayMenu.Items.Add("Включить гирлянду", null, (_, _) => { settings.Enabled = !settings.Enabled; SyncSettingsToControls(); ApplyEnabled(); SaveSettings(); });
        trayToggleItem.CheckOnClick = true;
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Выход", null, (_, _) => { allowExit = true; Close(); });
        tray.Icon = Icon;
        tray.Text = "Desk Lights";
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => ShowSettings();
        tray.Visible = true;
        trayMenu.Opening += (_, _) => trayToggleItem.Checked = settings.Enabled;
    }

    private void ApplyLocalization()
    {
        localizing = true;
        try
        {
            languageBox.SelectedIndex = settings.Language switch { "Русский" => 1, "English" => 2, _ => 0 };
            paletteBox.Items.Clear();
            paletteBox.Items.AddRange(IsEnglish ? ["RGBY", "Warm yellow", "Violet", "Custom color…"] : ["RGBY", "Тёплый жёлтый", "Фиолетовый", "Свой цвет…"]);
            if (paletteBox.Items.Count > 0) paletteBox.SelectedIndex = (int)settings.Palette;
            modeBox.Items.Clear();
            modeBox.Items.AddRange(IsEnglish ? ["Static", "Twinkle", "Twinkle and swap"] : ["Статично", "Мерцание", "Мерцание с подменой"]);
            if (modeBox.Items.Count > 0) modeBox.SelectedIndex = (int)settings.Mode;
            LocalizeControls(this);
            LocalizeItems(trayMenu.Items);
            languageLabel.Text = IsEnglish ? "LANGUAGE" : "ЯЗЫК";
            UpdateCustomButton();
            Text = IsEnglish ? "Desk Lights — desktop lights" : "Desk Lights — гирлянда";
            UpdatePositionValue();
            UpdateSagValue();
        }
        finally { localizing = false; }
    }

    private void LocalizeControls(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control is ComboBox) continue;
            string original = control.Tag as string ?? control.Text;
            if (control.Tag is not string) control.Tag = original;
            control.Text = Translate(original);
            if (control.HasChildren) LocalizeControls(control);
        }
    }

    private void LocalizeItems(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripSeparator) continue;
            string original = item.Tag as string ?? item.Text ?? string.Empty;
            if (item.Tag is not string) item.Tag = original;
            item.Text = Translate(original);
            if (item is ToolStripMenuItem menuItem) LocalizeItems(menuItem.DropDownItems);
        }
    }

    private string Translate(string text) => IsEnglish && EnglishText.TryGetValue(text, out var translation) ? translation : text;

    private bool allowExit;

    private void ShowSettings()
    {
        Show();
        WindowState = FormWindowState.Normal;
        TopMost = true;
        BringToFront();
        Activate();
    }

    private void SyncSettingsToControls()
    {
        enabledBox.Checked = settings.Enabled;
        syncingStartupBox = true;
        startupBox.Checked = IsStartupRegistered();
        syncingStartupBox = false;
        paletteBox.SelectedIndex = (int)settings.Palette;
        modeBox.SelectedIndex = (int)settings.Mode;
        positionSlider.Value = Math.Clamp(settings.VerticalPosition, positionSlider.Minimum, positionSlider.Maximum);
        speedSlider.Value = Math.Clamp(settings.FlickerSpeed, speedSlider.Minimum, speedSlider.Maximum);
        elasticitySlider.Value = Math.Clamp(settings.Elasticity, elasticitySlider.Minimum, elasticitySlider.Maximum);
        sagSlider.Value = Math.Clamp(settings.Sag, sagSlider.Minimum, sagSlider.Maximum);
        UpdateSpeedControl(); UpdatePositionValue(); UpdateSpeedValue();
        UpdateElasticityValue(); UpdateSagValue();
        UpdateCustomButton();
    }

    private static bool IsStartupRegistered()
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: false);
        return runKey?.GetValue("DeskLights") is string;
    }

    private static void SetStartupRegistration(bool enabled)
    {
        const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var runKey = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(runKeyPath, writable: true)
            ?? throw new InvalidOperationException("Не удалось открыть настройки запуска Windows.");

        if (enabled)
            runKey.SetValue("DeskLights", $"\"{Application.ExecutablePath}\" --startup");
        else
            runKey.DeleteValue("DeskLights", throwOnMissingValue: false);
    }

    private void UpdatePositionValue() => positionValue.Text = IsEnglish ? positionSlider.Value switch
    {
        0 => "Top of screen", 100 => "Bottom of screen", < 0 => $"{positionSlider.Value}% above the top edge",
        var value => $"{value}% of screen height"
    } : positionSlider.Value switch
    {
        0 => "Верх экрана", 100 => "Низ экрана", < 0 => $"{positionSlider.Value}% выше верхнего края",
        var value => $"{value}% высоты экрана"
    };

    private void UpdateSpeedValue() => speedValue.Text = $"{speedSlider.Value}%";
    private void UpdateElasticityValue() => elasticityValue.Text = $"{elasticitySlider.Value}%";
    private void UpdateSagValue() => sagValue.Text = IsEnglish ? sagSlider.Value switch
    {
        < 0 => $"{sagSlider.Value}% — string is taut", 0 => "0% — anchor-to-anchor length",
        var value => $"+{value}% of string length"
    } : sagSlider.Value switch
    {
        < 0 => $"{sagSlider.Value}% — нить натянута",
        0 => "0% — длина между креплениями",
        var value => $"+{value}% длины нити"
    };
    private void UpdateSpeedControl() { speedSlider.Enabled = settings.Mode != GarlandMode.Static; speedValue.Enabled = speedSlider.Enabled; }

    private void UpdateCustomButton()
    {
        customColorButton.Enabled = settings.Palette == GarlandPalette.Custom;
        customColorButton.BackColor = customColorButton.Enabled ? customColor : Color.FromArgb(238, 241, 247);
        customColorButton.ForeColor = !customColorButton.Enabled ? Color.FromArgb(130, 140, 157) : customColor.GetBrightness() < .55f ? Color.White : Color.FromArgb(42, 51, 68);
        customColorButton.Text = IsEnglish
            ? (customColorButton.Enabled ? "Choose color…" : "Custom RGB…")
            : (customColorButton.Enabled ? "Выбрать цвет…" : "Свой RGB…");
    }

    private void ChooseCustomColor()
    {
        using var dialog = new ColorDialog { Color = customColor, FullOpen = true, AnyColor = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        customColor = dialog.Color;
        settings.CustomColor = $"#{customColor.R:X2}{customColor.G:X2}{customColor.B:X2}";
        UpdateCustomButton(); SaveSettings(); InvalidateOverlays();
    }

    private void RebuildOverlays()
    {
        foreach (var overlay in overlays) { overlay.Close(); overlay.Dispose(); }
        overlays.Clear();
        foreach (var screen in Screen.AllScreens)
        {
            var overlay = new GarlandOverlay(this) { Bounds = screen.Bounds };
            overlays.Add(overlay);
            overlay.Show();
        }
        PositionOverlays();
        ApplyEnabled();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        BeginInvoke(RebuildOverlays);
    }

    private void ApplyEnabled()
    {
        foreach (var overlay in overlays) overlay.Visible = settings.Enabled;
    }

    private void PositionOverlays() { foreach (var overlay in overlays) overlay.UpdatePosition(settings.VerticalPosition); }

    private void InvalidateOverlays() { foreach (var overlay in overlays) overlay.Invalidate(); }

    private Color GetBulbColor(int bulbIndex)
    {
        return settings.Palette switch
        {
            GarlandPalette.WarmYellow => Color.FromArgb(255, 197, 116),
            GarlandPalette.Violet => VioletColors[bulbIndex % VioletColors.Length],
            GarlandPalette.Custom => customColor,
            _ => RgbyColors[bulbIndex % RgbyColors.Length]
        };
    }

    private float GetBrightness(int bulbIndex)
    {
        if (settings.Mode == GarlandMode.Static) return .88f;
        var phase = settings.Mode == GarlandMode.TwinkleAndSwap ? (bulbIndex / 2) * 1.7f : bulbIndex * 1.31f;
        var wave = (MathF.Sin(elapsed * (settings.Mode == GarlandMode.TwinkleAndSwap ? 1.5f : 1.12f) + phase) + 1) / 2;
        var softness = wave * wave * (3 - 2 * wave);
        return .18f + softness * .82f;
    }

    private int GetColorIndex(int bulbIndex)
    {
        if (settings.Mode != GarlandMode.TwinkleAndSwap || settings.Palette != GarlandPalette.Rgby) return bulbIndex;
        var pair = bulbIndex / 2;
        var cycle = (int)MathF.Floor((elapsed * 1.5f + pair * 1.7f) / (MathF.PI * 2));
        return bulbIndex + ((cycle & 1) == 1 ? (bulbIndex % 2 == 0 ? 1 : -1) : 0);
    }

    private static SavedSettings LoadSettings()
    {
        try
        {
            var path = Path.Combine(Application.LocalUserAppDataPath, "settings.json");
            if (File.Exists(path))
            {
                var saved = JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(path)) ?? new();
                if (saved.Version < 2)
                {
                    // The previous defaults allowed a loose, visibly drooping cable.
                    if (saved.Elasticity == 50 && saved.Sag == 5)
                    {
                        saved.Elasticity = 85;
                        saved.Sag = 0;
                    }
                    saved.Version = 2;
                }
                if (saved.Version < 3)
                {
                    saved.Sag = Math.Clamp(saved.Sag, -70, 5);
                    saved.Version = 3;
                }
                return saved;
            }
        }
        catch { }
        return new() { Version = 3 };
    }

    private void SaveSettings()
    {
        try
        {
            settings.Version = 3;
            Directory.CreateDirectory(Application.LocalUserAppDataPath);
            File.WriteAllText(Path.Combine(Application.LocalUserAppDataPath, "settings.json"), JsonSerializer.Serialize(settings));
        }
        catch { }
    }

    private static Color ParseColor(string value, Color fallback) =>
        value.Length == 7 && value[0] == '#' && int.TryParse(value[1..], System.Globalization.NumberStyles.HexNumber, null, out var rgb)
            ? Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) : fallback;

    private sealed class RoundedCard : Panel
    {
        private int radius = 14;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Radius
        {
            get => radius;
            set { radius = Math.Max(2, value); ApplyRegion(); Invalidate(); }
        }

        public RoundedCard()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Resize += (_, _) => ApplyRegion();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = CreateRoundedPath(new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), radius);
            using var brush = new SolidBrush(BackColor);
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = CreateRoundedPath(new Rectangle(1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2)), radius);
            using var pen = new Pen(Color.FromArgb(229, 233, 241), 1);
            e.Graphics.DrawPath(pen, path);
        }

        private void ApplyRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using var path = CreateRoundedPath(new Rectangle(0, 0, Width, Height), radius);
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }

        internal static GraphicsPath CreateRoundedPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var arc = new Rectangle(bounds.X, bounds.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.X;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private sealed class ModernSlider : Control
    {
        private int minimum;
        private int maximum = 100;
        private int value;
        private int tickFrequency = 10;
        private bool dragging;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Minimum
        {
            get => minimum;
            set { minimum = value; if (maximum < minimum) maximum = minimum; Value = this.value; Invalidate(); }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Maximum
        {
            get => maximum;
            set { maximum = Math.Max(minimum, value); Value = this.value; Invalidate(); }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int TickFrequency
        {
            get => tickFrequency;
            set { tickFrequency = Math.Max(1, value); Invalidate(); }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => value;
            set { this.value = Math.Clamp(value, minimum, maximum); Invalidate(); }
        }

        public event EventHandler? Scroll;

        public ModernSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = true;
            AccessibleRole = AccessibleRole.Slider;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float left = 9;
            float right = Math.Max(left + 1, Width - 9);
            float y = 13;
            float fraction = maximum == minimum ? 0 : (value - minimum) / (float)(maximum - minimum);
            float thumbX = left + fraction * (right - left);
            Color accent = Enabled ? Color.FromArgb(83, 111, 232) : Color.FromArgb(171, 181, 199);
            using (var inactive = new Pen(Color.FromArgb(225, 230, 239), 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(inactive, left, y, right, y);
            using (var active = new Pen(accent, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(active, left, y, thumbX, y);

            for (int tick = minimum; tick <= maximum; tick += tickFrequency)
            {
                float tickX = left + ((tick - minimum) / (float)Math.Max(1, maximum - minimum)) * (right - left);
                using var tickBrush = new SolidBrush(Color.FromArgb(189, 198, 214));
                g.FillEllipse(tickBrush, tickX - 1.2f, 24, 2.4f, 2.4f);
                if (maximum - tick < tickFrequency) break;
            }

            using var thumbFill = new SolidBrush(Color.White);
            using var thumbOutline = new Pen(accent, Focused ? 2.5f : 2f);
            g.FillEllipse(thumbFill, thumbX - 8, y - 8, 16, 16);
            g.DrawEllipse(thumbOutline, thumbX - 8, y - 8, 16, 16);
            if (Focused)
            {
                using var focus = new Pen(Color.FromArgb(90, accent), 1);
                g.DrawEllipse(focus, thumbX - 11, y - 11, 22, 22);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            dragging = true;
            Capture = true;
            SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = e.Shift ? TickFrequency : 1;
            int next = e.KeyCode switch
            {
                Keys.Left or Keys.Down => Value - step,
                Keys.Right or Keys.Up => Value + step,
                Keys.PageDown => Value - TickFrequency * 5,
                Keys.PageUp => Value + TickFrequency * 5,
                Keys.Home => Minimum,
                Keys.End => Maximum,
                _ => Value
            };
            if (next != Value) { SetValue(next); e.Handled = true; }
            base.OnKeyDown(e);
        }

        private void SetFromX(int x)
        {
            float fraction = Math.Clamp((x - 9f) / Math.Max(1f, Width - 18f), 0f, 1f);
            SetValue(Minimum + (int)MathF.Round(fraction * (Maximum - Minimum)));
        }

        private void SetValue(int newValue)
        {
            int next = Math.Clamp(newValue, Minimum, Maximum);
            if (next == value) return;
            value = next;
            Invalidate();
            Scroll?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class ToggleSwitch : Control
    {
        private bool isChecked;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get => isChecked;
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public event EventHandler? CheckedChanged;

        public ToggleSwitch()
        {
            Size = new Size(48, 28);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = "Включить гирлянду";
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new Rectangle(2, 4, Width - 4, Height - 8);
            using var trackPath = RoundedCard.CreateRoundedPath(track, track.Height / 2);
            using var trackBrush = new SolidBrush(!Enabled ? Color.FromArgb(225, 229, 237) : Checked ? Color.FromArgb(83, 111, 232) : Color.FromArgb(213, 219, 230));
            e.Graphics.FillPath(trackBrush, trackPath);
            float knobX = Checked ? Width - 20 : 6;
            using var knobBrush = new SolidBrush(Color.White);
            e.Graphics.FillEllipse(knobBrush, knobX, 7, 14, 14);
        }
    }

    private sealed class GarlandOverlay : Form
    {
        private sealed class RopeState(float startX, float endX)
        {
            public float StartX { get; } = startX;
            public float EndX { get; } = endX;
            public PointF[] Points { get; set; } = [];
            public PointF[] Previous { get; set; } = [];
            public float RestLength { get; set; }
        }

        private readonly record struct CollisionContact(RopeState Rope, int Index, PointF RopePoint, PointF CursorPoint, float Distance, float Radius);
        private readonly Form1 owner;
        private RopeState[] ropes = [];
        private int ropeWidth;
        public GarlandOverlay(Form1 owner)
        {
            this.owner = owner;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(1, 2, 3);
            TransparencyKey = BackColor;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000020 | 0x00000080; return cp; }
        }

        public void UpdatePosition(int percentage)
        {
            Invalidate();
        }

        public void UpdateSag()
        {
            EnsureRopes();
            foreach (var rope in ropes) UpdateRestLength(rope);
            Invalidate();
        }

        public void StepPhysics(Point previousCursor, Point cursor, float deltaSeconds)
        {
            EnsureRopes();

            float elasticity = owner.settings.Elasticity / 100f;
            float damping = MathF.Pow(.91f + elasticity * .00035f, deltaSeconds / .04f);
            float gravity = 2400f * deltaSeconds * deltaSeconds;
            float anchorY = GetAnchorY();
            foreach (var rope in ropes)
            {
                UpdateRestLength(rope);
                for (int i = 1; i < rope.Points.Length - 1; i++)
                {
                    var current = rope.Points[i];
                    var velocity = new PointF((current.X - rope.Previous[i].X) * damping, (current.Y - rope.Previous[i].Y) * damping);
                    rope.Previous[i] = current;
                    rope.Points[i] = new PointF(current.X + velocity.X, current.Y + velocity.Y + gravity);
                }
            }

            // Sweep the pointer path in small steps, then spread each hit over nearby
            // particles so the connected string moves as one piece.
            var cursorStart = new PointF(previousCursor.X - Left, previousCursor.Y - Top);
            var cursorEnd = new PointF(cursor.X - Left, cursor.Y - Top);
            float pathX = cursorEnd.X - cursorStart.X;
            float pathY = cursorEnd.Y - cursorStart.Y;
            float pathLength = MathF.Sqrt(pathX * pathX + pathY * pathY);
            int substeps = Math.Clamp((int)MathF.Ceiling(pathLength / 8f), 1, 128);
            for (int step = 1; step <= substeps; step++)
            {
                float t = step / (float)substeps;
                var pointer = new PointF(cursorStart.X + pathX * t, cursorStart.Y + pathY * t);
                foreach (var rope in ropes)
                {
                    var contact = FindPointerContact(rope, pointer);
                    if (contact is { } hit) ApplyPointerContact(hit);
                }
            }

            foreach (var rope in ropes) SolveRope(rope, anchorY, elasticity);
        }

        private void SolveRope(RopeState rope, float anchorY, float elasticity)
        {
            int segmentCount = rope.Points.Length - 1;
            for (int iteration = 0; iteration < 100; iteration++)
            {
                rope.Points[0] = new PointF(rope.StartX, anchorY);
                rope.Points[^1] = new PointF(rope.EndX, anchorY);
                float largestError = 0;
                bool forward = (iteration & 1) == 0;
                for (int step = 0; step < segmentCount; step++)
                {
                    int i = forward ? step : segmentCount - 1 - step;
                    var a = rope.Points[i];
                    var b = rope.Points[i + 1];
                    float dx = b.X - a.X;
                    float dy = b.Y - a.Y;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    if (distance < .001f) continue;
                    float error = distance - rope.RestLength;
                    largestError = Math.Max(largestError, Math.Abs(error));
                    float correction = error / distance;
                    float moveX = dx * correction;
                    float moveY = dy * correction;
                    bool aPinned = i == 0;
                    bool bPinned = i + 1 == rope.Points.Length - 1;
                    if (aPinned) { b = new PointF(b.X - moveX, b.Y - moveY); }
                    else if (bPinned) { a = new PointF(a.X + moveX, a.Y + moveY); }
                    else
                    {
                        a = new PointF(a.X + moveX * .5f, a.Y + moveY * .5f);
                        b = new PointF(b.X - moveX * .5f, b.Y - moveY * .5f);
                    }
                    rope.Points[i] = a;
                    rope.Points[i + 1] = b;
                }
                if (largestError < .01f) break;
            }
            rope.Points[0] = new PointF(rope.StartX, anchorY);
            rope.Points[^1] = new PointF(rope.EndX, anchorY);
        }

        private CollisionContact? FindPointerContact(RopeState rope, PointF pointer)
        {
            CollisionContact? best = null;
            float bestScore = float.MaxValue;

            void Consider(int index, PointF center, float radius)
            {
                float dx = center.X - pointer.X;
                float dy = center.Y - pointer.Y;
                float distance = MathF.Sqrt(dx * dx + dy * dy);
                float score = distance / radius;
                if (score >= 1f || score >= bestScore) return;
                bestScore = score;
                best = new CollisionContact(rope, index, center, pointer, distance, radius);
            }

            for (int i = 1; i < rope.Points.Length - 1; i++)
                Consider(i, rope.Points[i], 12f);

            const int bulbSpacing = 26;
            int bulbCount = (int)MathF.Ceiling((rope.EndX - rope.StartX) / bulbSpacing);
            for (int bulb = 0; bulb < bulbCount; bulb++)
            {
                float x = rope.StartX + bulb * bulbSpacing + bulbSpacing * .5f;
                if (x >= rope.EndX) continue;
                float wireY = GetRopeY(rope, x);
                float index = (x - rope.StartX) / Math.Max(1f, rope.EndX - rope.StartX) * (rope.Points.Length - 1);
                int nodeIndex = Math.Clamp((int)MathF.Round(index), 1, rope.Points.Length - 2);
                Consider(nodeIndex, new PointF(x, wireY + 15), 14f);
            }
            return best;
        }

        private void ApplyPointerContact(CollisionContact contact)
        {
            float dx = contact.RopePoint.X - contact.CursorPoint.X;
            float dy = contact.RopePoint.Y - contact.CursorPoint.Y;
            float distance = MathF.Max(.01f, contact.Distance);
            float nx = dx / distance;
            float ny = dy / distance;
            float push = (contact.Radius - contact.Distance) * .75f;
            const float influenceWidth = 115f;
            var rope = contact.Rope;

            for (int i = 1; i < rope.Points.Length - 1; i++)
            {
                float alongRope = rope.Points[i].X - contact.RopePoint.X;
                float weight = MathF.Exp(-(alongRope * alongRope) / (2f * influenceWidth * influenceWidth));
                float moveX = nx * push * weight;
                float moveY = ny * push * weight;
                rope.Points[i] = new PointF(rope.Points[i].X + moveX, rope.Points[i].Y + moveY);
                rope.Previous[i] = new PointF(rope.Previous[i].X - moveX * .4f, rope.Previous[i].Y - moveY * .4f);
            }
        }

        private float GetAnchorY()
        {
            float extraLengthPercent = Math.Max(0, Math.Clamp(owner.settings.Sag, -70, 5));
            float slack = extraLengthPercent / 100f;
            float span = Math.Max(0, (Width - 8f) / 2f);
            float estimatedDroop = MathF.Sqrt(Math.Max(0, 3f * slack / 8f)) * span;
            float bottomClearance = Math.Min(Height * .45f, 28f + estimatedDroop);
            float usableHeight = Math.Max(0, Height - 1 - bottomClearance);
            int position = Math.Clamp(owner.settings.VerticalPosition, -20, 100);
            return position < 0 ? Height * (position / 100f) : position / 100f * usableHeight;
        }

        private void UpdateRestLength(RopeState rope)
        {
            int segments = Math.Max(2, (int)MathF.Ceiling((rope.EndX - rope.StartX) / 20f));
            float attachmentDistance = Math.Max(0, rope.EndX - rope.StartX);
            float extraLengthPercent = Math.Max(0, Math.Clamp(owner.settings.Sag, -70, 5));
            float cableLength = attachmentDistance * (1f + extraLengthPercent / 100f);
            rope.RestLength = cableLength / segments;
        }

        private void EnsureRopes()
        {
            if (ropes.Length == 2 && ropeWidth == Width && ropes.All(rope => rope.Points.Length > 0)) return;
            float midpoint = Width / 2f;
            float gap = Math.Min(8f, Width * .01f);
            ropes = [new RopeState(0, Math.Max(0, midpoint - gap / 2)), new RopeState(midpoint + gap / 2, Width - 1f)];
            ropeWidth = Width;
            float anchorY = GetAnchorY();
            foreach (var rope in ropes)
            {
                int segments = Math.Max(2, (int)MathF.Ceiling((rope.EndX - rope.StartX) / 20f));
                rope.Points = new PointF[segments + 1];
                rope.Previous = new PointF[segments + 1];
                float horizontalGap = (rope.EndX - rope.StartX) / segments;
                UpdateRestLength(rope);
                for (int i = 0; i <= segments; i++)
                {
                    rope.Points[i] = new PointF(rope.StartX + i * horizontalGap, anchorY);
                    rope.Previous[i] = rope.Points[i];
                }
            }
        }

        private float GetRopeY(RopeState rope, float x)
        {
            float normalized = Math.Clamp((x - rope.StartX) / Math.Max(1f, rope.EndX - rope.StartX), 0f, 1f);
            float index = Math.Clamp(normalized * (rope.Points.Length - 1), 0, rope.Points.Length - 1.001f);
            int first = (int)index;
            float fraction = index - first;
            return rope.Points[first].Y + (rope.Points[first + 1].Y - rope.Points[first].Y) * fraction;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!owner.settings.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            EnsureRopes();
            const int spacing = 26;
            using (var wire = new Pen(Color.FromArgb(100, 54, 72, 53), 1f))
            {
                foreach (var rope in ropes)
                {
                    g.DrawCurve(wire, rope.Points, .25f);
                }
            }

            int globalBulbIndex = 0;
            foreach (var rope in ropes)
            {
                int count = (int)MathF.Ceiling((rope.EndX - rope.StartX) / spacing);
                for (int i = 0; i < count; i++)
                {
                    float x = rope.StartX + i * spacing + spacing * .5f;
                    if (x >= rope.EndX) continue;
                    float wireY = GetRopeY(rope, x);
                    float y = wireY + 15;
                    float brightness = owner.GetBrightness(globalBulbIndex);
                    var color = owner.GetBulbColor(owner.GetColorIndex(globalBulbIndex));
                    using var glow = new SolidBrush(Color.FromArgb((int)(24 + brightness * 37), color));
                    using var halo = new SolidBrush(Color.FromArgb((int)(14 + brightness * 18), color));
                    using var bulb = new SolidBrush(Color.FromArgb((int)(85 + brightness * 170), color));
                    using var socket = new SolidBrush(Color.FromArgb(225, 59, 67, 55));
                    g.FillEllipse(halo, x - 6.5f, y - 5, 13, 15);
                    g.FillRectangle(socket, x - 2, wireY + 2, 4, 6);
                    g.FillRectangle(socket, x - 1.5f, wireY + 7, 3, 2);
                    g.FillEllipse(glow, x - 4, y - 2.5f, 8, 9.5f);
                    g.FillEllipse(bulb, x - 2.75f, y - 2, 5.5f, 7);
                    using var shine = new SolidBrush(Color.FromArgb((int)(70 + brightness * 80), Color.White));
                    g.FillEllipse(shine, x - 1.5f, y - 1, 1.5f, 2.5f);
                    globalBulbIndex++;
                }
            }

        }
    }
}
