using System.Drawing.Drawing2D;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace DeskLights;

public partial class Form1 : Form
{
    private static readonly Color AcrylicKey = Color.FromArgb(1, 2, 3);
    private const int WindowCornerRadius = 22;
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
        public bool AcrylicEnabled { get; set; } = true;
        public string Theme { get; set; } = "Light";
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
    private readonly Button acrylicButton = new();
    private readonly Button themeButton = new();
    private readonly ToolTip windowToolTip = new();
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
    private readonly ModernScrollPanel settingsPanel = new();
    private readonly Panel titleBar = new();
    private readonly WindowFrameOverlay windowFrame = new();
    private readonly System.Windows.Forms.Timer animationTimer = new() { Interval = 20 };
    private Color customColor;
    private float elapsed;
    private Point previousCursorPosition;
    private bool hasPreviousCursorPosition;
    private bool syncingStartupBox;
    private readonly bool startInTray;
    private bool localizing;
    private bool acrylicAvailable;
    private bool IsDarkTheme => settings.Theme == "Dark";
    private Color PageColor => IsDarkTheme ? Color.FromArgb(25, 30, 39) : Color.FromArgb(243, 245, 249);
    private Color SurfaceColor => IsDarkTheme ? Color.FromArgb(34, 41, 52) : Color.White;
    private Color InputColor => IsDarkTheme ? Color.FromArgb(29, 36, 47) : Color.FromArgb(248, 249, 252);
    private Color PrimaryTextColor => IsDarkTheme ? Color.FromArgb(235, 239, 247) : Color.FromArgb(39, 49, 67);
    private Color SecondaryTextColor => IsDarkTheme ? Color.FromArgb(174, 185, 202) : Color.FromArgb(94, 107, 130);
    private Color BorderColor => IsDarkTheme ? Color.FromArgb(78, 91, 109) : Color.FromArgb(190, 198, 210);
    private Color HoverColor => IsDarkTheme ? Color.FromArgb(48, 57, 71) : Color.FromArgb(239, 242, 248);
    private const string SecondaryTextRole = "DeskLights.SecondaryText";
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
        ApplyTheme();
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
        BackColor = PageColor;

        titleBar.Dock = DockStyle.Top;
        titleBar.Height = 48;
        titleBar.BackColor = SurfaceColor;
        titleBar.SizeChanged += (_, _) => UpdateTopRoundedTitleBarRegion();
        titleBar.Paint += PaintTopWindowFrame;
        var title = new Label { Text = "Desk Lights", Font = new Font("Segoe UI Semibold", 11), ForeColor = Color.FromArgb(39, 49, 67), AutoSize = true, Location = new Point(18, 15) };
        // Keep the language control in the fixed title bar so scrolling the settings cannot hide it.
        languageContainer.Location = new Point(164, 7);
        languageContainer.Size = new Size(166, 34);
        languageContainer.BackColor = InputColor;
        languageLabel.Text = "ЯЗЫК";
        languageLabel.Font = new Font("Segoe UI Semibold", 8.5f);
        languageLabel.ForeColor = SecondaryTextColor;
        languageLabel.AccessibleDescription = SecondaryTextRole;
        languageLabel.TextAlign = ContentAlignment.MiddleLeft;
        languageLabel.Size = new Size(57, 20);
        languageLabel.Location = new Point(7, 7);
        languageBox.DropDownStyle = ComboBoxStyle.DropDownList;
        languageBox.FlatStyle = FlatStyle.Flat;
        languageBox.Font = new Font("Segoe UI", 9);
        languageBox.BackColor = InputColor;
        languageBox.ForeColor = PrimaryTextColor;
        languageBox.Items.AddRange(["System", "Русский", "English"]);
        languageBox.Location = new Point(64, 3);
        languageBox.Size = new Size(95, 28);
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
        themeButton.Text = "◐";
        themeButton.Location = new Point(330, 8);
        themeButton.Size = new Size(30, 30);
        themeButton.FlatStyle = FlatStyle.Flat;
        themeButton.FlatAppearance.BorderSize = 0;
        themeButton.Font = new Font("Segoe UI Symbol", 11);
        themeButton.Cursor = Cursors.Hand;
        themeButton.AccessibleName = "Toggle dark theme";
        themeButton.Click += (_, _) =>
        {
            settings.Theme = IsDarkTheme ? "Light" : "Dark";
            SaveSettings();
            RefreshAcrylicForTheme();
        };
        acrylicButton.Text = "◈";
        acrylicButton.Location = new Point(362, 8);
        acrylicButton.Size = new Size(32, 30);
        acrylicButton.FlatStyle = FlatStyle.Flat;
        acrylicButton.FlatAppearance.BorderSize = 0;
        acrylicButton.Font = new Font("Segoe UI Symbol", 11);
        acrylicButton.Cursor = Cursors.Hand;
        acrylicButton.AccessibleName = "Acrylic background";
        acrylicButton.Click += (_, _) =>
        {
            settings.AcrylicEnabled = !settings.AcrylicEnabled;
            ApplyAcrylic();
            UpdateAcrylicButton();
            SaveSettings();
        };
        windowToolTip.SetToolTip(acrylicButton, "Acrylic background");
        titleBar.Controls.AddRange([title, languageContainer, themeButton, acrylicButton, minimizeButton, closeButton]);
        languageContainer.Controls.Add(languageLabel);
        languageContainer.Controls.Add(languageBox);
        titleBar.MouseDown += BeginWindowDrag;
        title.MouseDown += BeginWindowDrag;

        settingsPanel.Dock = DockStyle.Fill;
        settingsPanel.AutoScroll = false;
        settingsPanel.BackColor = PageColor;
        settingsPanel.HandleCreated += (_, _) => ApplyAcrylic();
        Controls.Add(settingsPanel);
        Controls.Add(titleBar);
        titleBar.BringToFront();

        var introCard = CreateCard(46, 64);
        introCard.Controls.Add(new Label { Text = "Настройки гирлянды", Font = new Font("Segoe UI Semibold", 17), ForeColor = PrimaryTextColor, AutoSize = true, Location = new Point(14, 4) });
        introCard.Controls.Add(new Label { Text = "Цвет, движение и положение на экране", Font = new Font("Segoe UI", 9.5f), ForeColor = SecondaryTextColor, AccessibleDescription = SecondaryTextRole, AutoSize = true, Location = new Point(16, 36) });

        var enableCard = CreateCard(114, 104);
        enableCard.Controls.Add(new Label { Text = "Включить гирлянду", Font = new Font("Segoe UI Semibold", 10), ForeColor = Color.FromArgb(48, 58, 76), AutoSize = true, Location = new Point(15, 22) });
        enabledBox.Location = new Point(367, 16);
        enableCard.Controls.Add(enabledBox);
        enabledBox.CheckedChanged += (_, _) => { settings.Enabled = enabledBox.Checked; ApplyEnabled(); SaveSettings(); };

        startupBox.Text = "Запускать при старте Windows";
        startupBox.AutoSize = true;
        startupBox.FlatStyle = FlatStyle.Flat;
        startupBox.BackColor = SurfaceColor;
        startupBox.ForeColor = SecondaryTextColor;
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
        paletteBox.BackColor = InputColor;
        paletteBox.ForeColor = PrimaryTextColor;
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
        modeBox.BackColor = InputColor;
        modeBox.ForeColor = PrimaryTextColor;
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

        windowFrame.BackColor = Color.Transparent;
        windowFrame.Enabled = false;
        windowFrame.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        windowFrame.Bounds = ClientRectangle;
        Controls.Add(windowFrame);
        windowFrame.BringToFront();
    }

    private RoundedCard CreateCard(int top, int height)
    {
        var card = new RoundedCard { Location = new Point(18, top), Size = new Size(430, height), BackColor = SurfaceColor, Radius = 14 };
        settingsPanel.Controls.Add(card);
        return card;
    }

    private void RefreshAcrylicForTheme()
    {
        if (settings.AcrylicEnabled && IsHandleCreated)
        {
            try
            {
                SetAccentPolicy(Handle, new AccentPolicy { State = 0 });
                DwmFlush();
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        }

        ApplyAcrylic();
        Invalidate(true);
        Update();
    }

    private Label CreateCardLabel(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        Location = new Point(x, y),
        Font = new Font("Segoe UI Semibold", 9.5f),
        ForeColor = PrimaryTextColor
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
        value.ForeColor = SecondaryTextColor;
        value.AccessibleDescription = SecondaryTextRole;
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
        bool restoreAcrylic = acrylicAvailable && settings.AcrylicEnabled;
        animationTimer.Stop();
        try
        {
            // Windows 10's acrylic compositor can lag during a native move. Use its
            // lighter live blur while moving, then restore acrylic when the move ends.
            if (restoreAcrylic) ApplyDragBackdrop();
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
        finally
        {
            if (restoreAcrylic && !IsDisposed) ApplyAcrylic();
            previousCursorPosition = Cursor.Position;
            hasPreviousCursorPosition = true;
            if (!IsDisposed) animationTimer.Start();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateRoundedRegion();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyAcrylic();
    }

    private void ApplyAcrylic()
    {
        acrylicAvailable = false;
        if (settingsPanel.IsHandleCreated && settings.AcrylicEnabled && Environment.OSVersion.Version.Build >= 17134)
        {
            try
            {
                var policy = new AccentPolicy
                {
                    State = 4, // ACCENT_ENABLE_ACRYLICBLURBEHIND (Windows 10 1803+)
                    Flags = 2,
                    GradientColor = GetAcrylicGradientColor()
                };
                acrylicAvailable = SetAccentPolicy(Handle, policy);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        }

        if (!acrylicAvailable && IsHandleCreated)
        {
            try
            {
                SetAccentPolicy(Handle, new AccentPolicy { State = 0 });
                settingsPanel.BackColor = PageColor;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        }

        settingsPanel.BackColor = acrylicAvailable ? AcrylicKey : PageColor;
        BackColor = acrylicAvailable ? AcrylicKey : PageColor;
        TransparencyKey = acrylicAvailable ? AcrylicKey : Color.Empty;
        if (acrylicAvailable)
        {
            try { DwmFlush(); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        }
        ApplyTheme();
        UpdateRoundedRegion();
        if (IsHandleCreated && !IsDisposed) BeginInvoke(UpdateRoundedRegion);
        Invalidate();
    }

    private void ApplyTheme()
    {
        BackColor = acrylicAvailable ? AcrylicKey : PageColor;
        titleBar.BackColor = SurfaceColor;
        settingsPanel.BackColor = acrylicAvailable ? AcrylicKey : PageColor;
        ApplyThemeToControl(this);
        languageContainer.BackColor = InputColor;
        languageBox.BackColor = InputColor;
        UpdateCustomButton();
        UpdateAcrylicButton();
        UpdateThemeButton();
        windowFrame.Invalidate();
        Invalidate(true);
    }

    private void ApplyThemeToControl(Control control)
    {
        switch (control)
        {
            case RoundedCard card:
                card.BackColor = ReferenceEquals(card, languageContainer) ? InputColor : SurfaceColor;
                break;
            case Label label:
                label.ForeColor = label.AccessibleDescription == SecondaryTextRole ? SecondaryTextColor : PrimaryTextColor;
                break;
            case CheckBox checkBox:
                checkBox.BackColor = SurfaceColor;
                checkBox.ForeColor = SecondaryTextColor;
                break;
            case ComboBox comboBox:
                comboBox.BackColor = InputColor;
                comboBox.ForeColor = PrimaryTextColor;
                break;
            case Button button:
                button.BackColor = SurfaceColor;
                button.ForeColor = SecondaryTextColor;
                button.FlatAppearance.MouseOverBackColor = HoverColor;
                break;
        }

        foreach (Control child in control.Controls) ApplyThemeToControl(child);
    }

    private void UpdateAcrylicButton()
    {
        if (acrylicButton.IsDisposed) return;
        acrylicButton.BackColor = acrylicAvailable
            ? (IsDarkTheme ? Color.FromArgb(53, 65, 88) : Color.FromArgb(218, 228, 246))
            : SurfaceColor;
        acrylicButton.ForeColor = acrylicAvailable
            ? (IsDarkTheme ? Color.FromArgb(174, 193, 239) : Color.FromArgb(57, 82, 145))
            : SecondaryTextColor;
        windowToolTip.SetToolTip(acrylicButton, IsEnglish
            ? (acrylicAvailable ? "Turn off acrylic background" : "Turn on acrylic background")
            : (acrylicAvailable ? "Выключить акриловый фон" : "Включить акриловый фон"));
    }

    private void UpdateThemeButton()
    {
        themeButton.BackColor = SurfaceColor;
        themeButton.ForeColor = SecondaryTextColor;
        themeButton.FlatAppearance.MouseOverBackColor = HoverColor;
        windowToolTip.SetToolTip(themeButton, IsEnglish
            ? (IsDarkTheme ? "Switch to light theme" : "Switch to dark theme")
            : (IsDarkTheme ? "Включить светлую тему" : "Включить тёмную тему"));
    }

    private void UpdateRoundedRegion()
    {
        // WinForms can briefly report a zero/tiny client area while minimizing.
        // Keep the last valid masks until the window is restored and laid out again.
        if (WindowState == FormWindowState.Minimized || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        bool rounded = !settings.AcrylicEnabled;
        var windowBounds = new Rectangle(Point.Empty, ClientSize);
        using var path = RoundedCard.CreateRoundedPath(windowBounds, WindowCornerRadius);
        var previous = Region;
        Region = rounded ? new Region(path) : new Region(windowBounds);
        previous?.Dispose();
        if (IsHandleCreated)
        {
            if (rounded)
            {
                IntPtr nativeRegion = CreateRoundRectRgn(0, 0, ClientSize.Width, ClientSize.Height, WindowCornerRadius * 2, WindowCornerRadius * 2);
                if (nativeRegion == IntPtr.Zero) return;
                if (SetWindowRgn(Handle, nativeRegion, true) == 0) DeleteObject(nativeRegion);
            }
            else
            {
                SetWindowRgn(Handle, IntPtr.Zero, true);
            }
        }
        UpdateTopRoundedTitleBarRegion();
        // Keep the frame in the exact client bounds. Using the window's outer
        // Width/Height here adds the non-client edge twice on borderless forms.
        windowFrame.Bounds = new Rectangle(Point.Empty, ClientSize);
        settingsPanel.UpdateRoundedClip(rounded ? WindowCornerRadius : 0);
        windowFrame.UpdateFrameShape(rounded ? WindowCornerRadius : 0);
        // Dock/layout operations can reorder child HWNDs; keep the outline above
        // the title bar and scroll surface so it remains one continuous frame.
        windowFrame.BringToFront();
    }

    private void UpdateTopRoundedTitleBarRegion()
    {
        if (titleBar.Width <= 0 || titleBar.Height <= 0) return;
        if (settings.AcrylicEnabled)
        {
            var oldRegion = titleBar.Region;
            titleBar.Region = new Region(titleBar.ClientRectangle);
            oldRegion?.Dispose();
            return;
        }
        int radius = Math.Min(WindowCornerRadius, Math.Min(titleBar.Width / 2, titleBar.Height));
        if (radius <= 0) return;
        int diameter = radius * 2;
        using var path = new GraphicsPath();
        path.StartFigure();
        path.AddArc(0, 0, diameter, diameter, 180, 90);
        path.AddLine(radius, 0, titleBar.Width - radius, 0);
        path.AddArc(titleBar.Width - diameter, 0, diameter, diameter, 270, 90);
        path.AddLine(titleBar.Width, radius, titleBar.Width, titleBar.Height);
        path.AddLine(titleBar.Width, titleBar.Height, 0, titleBar.Height);
        path.AddLine(0, titleBar.Height, 0, radius);
        path.CloseFigure();
        var old = titleBar.Region;
        titleBar.Region = new Region(path);
        old?.Dispose();
    }

    private void PaintTopWindowFrame(object? sender, PaintEventArgs e)
    {
        // The full rectangular acrylic frame is drawn by the top-level overlay.
        if (settings.AcrylicEnabled) return;
        if (titleBar.Width < 4 || titleBar.Height < 4) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int radius = Math.Min(WindowCornerRadius, Math.Min(titleBar.Width / 2, titleBar.Height));
        if (radius <= 0)
        {
            using var squarePen = new Pen(GetAdaptiveBorderColor(), 2f);
            e.Graphics.DrawLine(squarePen, 1, 1, titleBar.Width - 2, 1);
            e.Graphics.DrawLine(squarePen, 1, 1, 1, titleBar.Height - 1);
            e.Graphics.DrawLine(squarePen, titleBar.Width - 2, 1, titleBar.Width - 2, titleBar.Height - 1);
            return;
        }
        float right = titleBar.Width - 1.5f;
        float bottom = titleBar.Height - 1;
        using var path = new GraphicsPath();
        path.StartFigure();
        path.AddArc(1, 1, radius * 2, radius * 2, 180, 90);
        path.AddLine(1 + radius, 1, right - radius, 1);
        path.AddArc(right - radius * 2, 1, radius * 2, radius * 2, 270, 90);
        path.AddLine(right, radius + 1, right, bottom);
        path.StartFigure();
        path.AddLine(1.5f, radius + 1, 1.5f, bottom);
        using var pen = new Pen(GetAdaptiveBorderColor(), 2f);
        e.Graphics.DrawPath(pen, path);
    }

    private Color GetAdaptiveBorderColor() => IsDarkTheme
        ? Color.FromArgb(78, 91, 109)
        : Color.FromArgb(139, 149, 164);

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy { public int State; public int Flags; public int GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int SizeOfData; }

    private static bool SetAccentPolicy(IntPtr handle, AccentPolicy policy)
    {
        IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>());
        try
        {
            Marshal.StructureToPtr(policy, memory, false);
            var data = new WindowCompositionAttributeData { Attribute = 19, Data = memory, SizeOfData = Marshal.SizeOf<AccentPolicy>() };
            return SetWindowCompositionAttribute(handle, ref data);
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    private void ApplyDragBackdrop()
    {
        // ACCENT_ENABLE_BLURBEHIND was removed from newer Windows 11 builds.
        // Keep the moving background live there with a transparent gradient instead.
        var blurPolicy = new AccentPolicy
        {
            State = 3,
            Flags = 2,
            GradientColor = GetDragBlurGradientColor()
        };
        if (Environment.OSVersion.Version.Build < 22621 && SetAccentPolicy(Handle, blurPolicy)) return;

        var transparentPolicy = new AccentPolicy
        {
            State = 2,
            Flags = 2,
            GradientColor = GetDragBlurGradientColor()
        };
        SetAccentPolicy(Handle, transparentPolicy);
    }

    private int GetAcrylicGradientColor() => MakeAccentColor(IsDarkTheme ? Color.FromArgb(31, 38, 49) : Color.FromArgb(244, 247, 252), 0x90);

    private int GetDragBlurGradientColor() => MakeAccentColor(IsDarkTheme ? Color.FromArgb(31, 38, 49) : Color.FromArgb(244, 247, 252), 0xB8);

    private static int MakeAccentColor(Color tint, byte alpha) => unchecked((int)(
        ((uint)alpha << 24) | ((uint)tint.B << 16) | ((uint)tint.G << 8) | tint.R));

    [DllImport("user32.dll", EntryPoint = "SetWindowCompositionAttribute")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetColorizationColor(out uint colorizationColor, out bool colorOpaqueBlend);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int ellipseWidth, int ellipseHeight);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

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
            UpdateThemeButton();
            UpdateAcrylicButton();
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
        customColorButton.BackColor = customColorButton.Enabled ? customColor : InputColor;
        customColorButton.ForeColor = !customColorButton.Enabled ? SecondaryTextColor : customColor.GetBrightness() < .55f ? Color.White : PrimaryTextColor;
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
            settings.Version = 4;
            Directory.CreateDirectory(Application.LocalUserAppDataPath);
            File.WriteAllText(Path.Combine(Application.LocalUserAppDataPath, "settings.json"), JsonSerializer.Serialize(settings));
        }
        catch { }
    }

    private static Color ParseColor(string value, Color fallback) =>
        value.Length == 7 && value[0] == '#' && int.TryParse(value[1..], System.Globalization.NumberStyles.HexNumber, null, out var rgb)
            ? Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255) : fallback;

    private sealed class ModernScrollPanel : Panel
    {
        private readonly Dictionary<Control, int> originalTop = [];
        private int scrollOffset;
        private int targetScrollOffset;
        private int maxScroll;
        private int thumbGrabOffset;
        private bool draggingThumb;
        private bool thumbHovered;
        private int cornerRadius = 22;
        private readonly System.Windows.Forms.Timer scrollTimer = new() { Interval = 15 };

        public ModernScrollPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            scrollTimer.Tick += (_, _) => AdvanceScrollAnimation();
        }

        protected override void OnControlAdded(ControlEventArgs e)
        {
            base.OnControlAdded(e);
            if (e.Control is not { } control) return;
            originalTop[control] = control.Top + scrollOffset;
            AttachMouseWheel(control);
            RecalculateScrollRange();
        }

        protected override void OnControlRemoved(ControlEventArgs e)
        {
            if (e.Control is { } control) originalTop.Remove(control);
            base.OnControlRemoved(e);
            RecalculateScrollRange();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRoundedClip(cornerRadius);
            RecalculateScrollRange();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBy((int)Math.Round(-e.Delta * .42));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || maxScroll <= 0 || e.X < Width - 22) return;
            Rectangle thumb = GetThumbBounds();
            if (thumb.Contains(e.Location))
            {
                draggingThumb = true;
                thumbGrabOffset = e.Y - thumb.Top;
                Capture = true;
                return;
            }

            ScrollBy(e.Y < thumb.Top ? -ClientSize.Height : ClientSize.Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                Rectangle track = GetTrackBounds();
                Rectangle thumb = GetThumbBounds();
                int travel = Math.Max(1, track.Height - thumb.Height);
                int thumbTop = Math.Clamp(e.Y - thumbGrabOffset, track.Top, track.Bottom - thumb.Height);
                SetScrollOffset((int)Math.Round((thumbTop - track.Top) * (double)maxScroll / travel));
                return;
            }

            bool hover = GetThumbBounds().Contains(e.Location) || (maxScroll > 0 && e.X >= Width - 22);
            if (hover != thumbHovered)
            {
                thumbHovered = hover;
                Invalidate(GetTrackBounds());
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !draggingThumb) return;
            draggingThumb = false;
            Capture = false;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (thumbHovered && !draggingThumb)
            {
                thumbHovered = false;
                Invalidate(GetTrackBounds());
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (maxScroll <= 0 || Height < 1) return;
            Rectangle track = GetTrackBounds();
            Rectangle thumb = GetThumbBounds();
            bool dark = FindForm() is Form1 form && form.IsDarkTheme;
            Color thumbColor = dark
                ? (thumbHovered || draggingThumb ? Color.FromArgb(150, 166, 188) : Color.FromArgb(82, 96, 116))
                : (thumbHovered || draggingThumb ? Color.FromArgb(132, 145, 164) : Color.FromArgb(199, 207, 218));
            using var brush = new SolidBrush(thumbColor);
            using var path = RoundedCard.CreateRoundedPath(thumb, Math.Max(2, thumb.Width / 2));
            e.Graphics.FillPath(brush, path);
        }

        public void UpdateRoundedClip(int radius)
        {
            cornerRadius = radius;
            if (Width <= 0 || Height <= 0) return;
            if (radius <= 0)
            {
                var previous = Region;
                Region = new Region(ClientRectangle);
                previous?.Dispose();
                Invalidate();
                return;
            }
            int r = Math.Min(radius, Math.Min(Width / 2, Height / 2));
            using var path = CreateBottomRoundedPath(new Rectangle(0, 0, Width, Height), r);
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }

        private void AttachMouseWheel(Control control)
        {
            control.MouseWheel += (_, e) => ScrollBy((int)Math.Round(-e.Delta * .42));
            control.ControlAdded += (_, e) =>
            {
                if (e.Control is { } child) AttachMouseWheel(child);
            };
            foreach (Control child in control.Controls) AttachMouseWheel(child);
        }

        private void RecalculateScrollRange()
        {
            int contentBottom = originalTop.Count == 0 ? 0 : originalTop.Max(pair => pair.Value + pair.Key.Height);
            maxScroll = Math.Max(0, contentBottom + 14 - ClientSize.Height);
            targetScrollOffset = Math.Clamp(targetScrollOffset, 0, maxScroll);
            if (scrollOffset > maxScroll) SetScrollOffset(maxScroll);
            Invalidate();
        }

        private void ScrollBy(int amount)
        {
            targetScrollOffset = Math.Clamp(targetScrollOffset + amount, 0, maxScroll);
            if (targetScrollOffset == scrollOffset) return;
            if (!scrollTimer.Enabled) scrollTimer.Start();
        }

        private void AdvanceScrollAnimation()
        {
            int distance = targetScrollOffset - scrollOffset;
            if (distance == 0)
            {
                scrollTimer.Stop();
                return;
            }

            int step = Math.Min(28, Math.Max(1, (int)Math.Ceiling(Math.Abs(distance) * .34)));
            if (Math.Abs(distance) <= step) SetScrollOffset(targetScrollOffset, preserveTarget: true);
            else SetScrollOffset(scrollOffset + Math.Sign(distance) * step, preserveTarget: true);
            if (scrollOffset == targetScrollOffset) scrollTimer.Stop();
        }

        private void SetScrollOffset(int value, bool preserveTarget = false)
        {
            int next = Math.Clamp(value, 0, maxScroll);
            int delta = next - scrollOffset;
            if (delta == 0) return;
            if (!preserveTarget) scrollTimer.Stop();
            scrollOffset = next;
            if (!preserveTarget) targetScrollOffset = next;

            var oldBounds = new List<Rectangle>(originalTop.Count);
            SuspendLayout();
            try
            {
                foreach (var pair in originalTop)
                {
                    Control card = pair.Key;
                    if (card.IsDisposed) continue;
                    oldBounds.Add(card.Bounds);
                    if (card.IsHandleCreated) SendMessage(card.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
                    card.Top = pair.Value - scrollOffset;
                }
            }
            finally
            {
                ResumeLayout(false);
                foreach (Control card in originalTop.Keys)
                {
                    if (card.IsDisposed || !card.IsHandleCreated) continue;
                    SendMessage(card.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                    card.Invalidate(true);
                }
            }
            foreach (Rectangle bounds in oldBounds) Invalidate(bounds);
            Invalidate(GetTrackBounds());
        }

        private static GraphicsPath CreateBottomRoundedPath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            int r = Math.Min(radius, Math.Min(bounds.Width / 2, bounds.Height / 2));
            if (r <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.StartFigure();
            path.AddLine(bounds.Left, bounds.Top, bounds.Right, bounds.Top);
            path.AddLine(bounds.Right, bounds.Top, bounds.Right, bounds.Bottom - r);
            path.AddArc(bounds.Right - r * 2, bounds.Bottom - r * 2, r * 2, r * 2, 0, 90);
            path.AddLine(bounds.Right - r, bounds.Bottom, bounds.Left + r, bounds.Bottom);
            path.AddArc(bounds.Left, bounds.Bottom - r * 2, r * 2, r * 2, 90, 90);
            path.AddLine(bounds.Left, bounds.Bottom - r, bounds.Left, bounds.Top);
            path.CloseFigure();
            return path;
        }

        private Rectangle GetTrackBounds() => new(Width - 11, 9, 6, Math.Max(1, Height - 18));

        private Rectangle GetThumbBounds()
        {
            Rectangle track = GetTrackBounds();
            int contentHeight = maxScroll + ClientSize.Height;
            int thumbHeight = maxScroll <= 0 || contentHeight <= 0
                ? track.Height
                : Math.Clamp((int)Math.Round(track.Height * ClientSize.Height / (double)contentHeight), Math.Min(34, track.Height), track.Height);
            int travel = Math.Max(0, track.Height - thumbHeight);
            int thumbTop = maxScroll == 0 ? track.Top : track.Top + (int)Math.Round(travel * scrollOffset / (double)maxScroll);
            return new Rectangle(track.X, thumbTop, track.Width, thumbHeight);
        }
    }

    private sealed class WindowFrameOverlay : Control
    {
        private int radius = WindowCornerRadius;

        public WindowFrameOverlay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            TabStop = false;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateFrameShape(radius);
        }

        public void UpdateFrameShape(int cornerRadius)
        {
            radius = cornerRadius;
            if (Width <= 0 || Height <= 0) return;
            using var outerPath = RoundedCard.CreateRoundedPath(new Rectangle(0, 0, Width, Height), radius);
            int inset = 4;
            using var innerPath = RoundedCard.CreateRoundedPath(
                new Rectangle(inset, inset, Math.Max(1, Width - inset * 2), Math.Max(1, Height - inset * 2)),
                radius <= 0 ? 0 : Math.Max(2, radius - inset));
            using var frameRegion = new Region(outerPath);
            frameRegion.Exclude(innerPath);
            var old = Region;
            Region = frameRegion.Clone();
            old?.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 4 || Height < 4 || FindForm() is not Form1 owner) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var pen = new Pen(owner.GetAdaptiveBorderColor(), 2.0f);
            if (radius <= 0)
            {
                e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            }
            else
            {
                using var path = RoundedCard.CreateRoundedPath(new Rectangle(1, 1, Width - 3, Height - 3), radius);
                e.Graphics.DrawPath(pen, path);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) // WM_NCHITTEST: pass edge input to the controls beneath this paint-only layer.
            {
                m.Result = (IntPtr)(-1); // HTTRANSPARENT
                return;
            }
            base.WndProc(ref m);
        }
    }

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
            Color border = FindForm() is Form1 form ? form.BorderColor : Color.FromArgb(229, 233, 241);
            using var pen = new Pen(border, 1);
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
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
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
            var dark = (FindForm() as Form1)?.IsDarkTheme == true;
            Color accent = Enabled ? Color.FromArgb(83, 111, 232) : Color.FromArgb(171, 181, 199);
            Color trackColor = dark ? Color.FromArgb(67, 79, 97) : Color.FromArgb(225, 230, 239);
            Color tickColor = dark ? Color.FromArgb(99, 112, 132) : Color.FromArgb(189, 198, 214);
            Color thumbColor = dark ? Color.FromArgb(44, 53, 67) : Color.White;
            using (var inactive = new Pen(trackColor, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(inactive, left, y, right, y);
            using (var active = new Pen(accent, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(active, left, y, thumbX, y);

            for (int tick = minimum; tick <= maximum; tick += tickFrequency)
            {
                float tickX = left + ((tick - minimum) / (float)Math.Max(1, maximum - minimum)) * (right - left);
                using var tickBrush = new SolidBrush(tickColor);
                g.FillEllipse(tickBrush, tickX - 1.2f, 24, 2.4f, 2.4f);
                if (maximum - tick < tickFrequency) break;
            }

            using var thumbFill = new SolidBrush(thumbColor);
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
            var dark = (FindForm() as Form1)?.IsDarkTheme == true;
            using var trackBrush = new SolidBrush(!Enabled
                ? (dark ? Color.FromArgb(57, 67, 82) : Color.FromArgb(225, 229, 237))
                : Checked ? Color.FromArgb(83, 111, 232)
                : (dark ? Color.FromArgb(74, 86, 103) : Color.FromArgb(213, 219, 230)));
            e.Graphics.FillPath(trackBrush, trackPath);
            float knobX = Checked ? Width - 20 : 6;
            using var knobBrush = new SolidBrush(dark ? Color.FromArgb(228, 233, 242) : Color.White);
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
            // Keep the color-key background untouched by translucent brushes while
            // smoothing the opaque wire and bulb silhouettes.
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            EnsureRopes();
            const int spacing = 26;
            using (var wire = new Pen(Color.FromArgb(35, 38, 35), 1f))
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
                    // A small metal socket and elongated glass drop, matching the
                    // classic string-light bulbs in the supplied reference image.
                    using var socketShadow = new SolidBrush(Color.FromArgb(21, 24, 23));
                    using var socketMetal = new LinearGradientBrush(
                        new RectangleF(x - 1.8f, wireY + 1, 3.6f, 5),
                        Color.FromArgb(91, 83, 55), Color.FromArgb(205, 177, 112),
                        LinearGradientMode.Horizontal);
                    g.FillRectangle(socketShadow, x - 2, wireY + 1, 4, 5);
                    g.FillRectangle(socketMetal, x - 1.6f, wireY + 2, 3.2f, 3);
                    using (var socketRim = new Pen(Color.FromArgb(225, 199, 139), .7f))
                        g.DrawLine(socketRim, x - 1.7f, wireY + 4.7f, x + 1.7f, wireY + 4.7f);

                    float bulbTop = wireY + 5;
                    using var bulbPath = new GraphicsPath();
                    bulbPath.StartFigure();
                    bulbPath.AddBezier(x - 1.25f, bulbTop, x - 1.5f, bulbTop + 1.6f, x - 4.2f, bulbTop + 5.3f, x - 3.1f, bulbTop + 8.3f);
                    bulbPath.AddBezier(x - 3.1f, bulbTop + 8.3f, x - 2.2f, bulbTop + 11.6f, x + 2.2f, bulbTop + 11.6f, x + 3.1f, bulbTop + 8.3f);
                    bulbPath.AddBezier(x + 3.1f, bulbTop + 8.3f, x + 4.2f, bulbTop + 5.3f, x + 1.5f, bulbTop + 1.6f, x + 1.25f, bulbTop);
                    bulbPath.CloseFigure();
                    float lightLevel = .55f + brightness * .45f;
                    Color glassColor = Color.FromArgb(
                        (int)(color.R * lightLevel), (int)(color.G * lightLevel), (int)(color.B * lightLevel));
                    Color highlightColor = Color.FromArgb(
                        Math.Min(255, (int)(glassColor.R + 55)),
                        Math.Min(255, (int)(glassColor.G + 55)),
                        Math.Min(255, (int)(glassColor.B + 55)));
                    using var glass = new PathGradientBrush(bulbPath)
                    {
                        CenterPoint = new PointF(x - .8f, bulbTop + 6.3f),
                        CenterColor = highlightColor,
                        SurroundColors = [glassColor]
                    };
                    g.FillPath(glass, bulbPath);
                    using var bulbEdge = new Pen(Color.FromArgb(color.R / 2, color.G / 2, color.B / 2), 1f);
                    g.DrawPath(bulbEdge, bulbPath);
                    using var shine = new Pen(Color.White, 1f);
                    g.DrawLine(shine, x - 1.6f, bulbTop + 3.2f, x - 2.1f, bulbTop + 6.3f);
                    globalBulbIndex++;
                }
            }

        }
    }
}
