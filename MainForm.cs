using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using DayZPulseLauncher.Controls;
using DayZPulseLauncher.Models;
using DayZPulseLauncher.Services;

namespace DayZPulseLauncher;

/// <summary>
/// Главное окно лаунчера. Рисуется по раскладке (<see cref="LayoutInfo"/>):
/// экраны дают пункты меню, а блоки на них — содержимое. Раскладку собирает
/// графический конструктор в панели; если её нет, берётся встроенная
/// (<see cref="LayoutDefaults"/>). Поведение блоков «зашито»: список серверов
/// сам знает про моды и запуск, магазин сам рисует карточки и т.д.
/// </summary>
public sealed class MainForm : Form
{
    // -------------------------------------------------------------- палитра

    private static readonly Color Bg = Color.FromArgb(11, 13, 17);
    private static readonly Color Side = Color.FromArgb(15, 18, 23);
    private static readonly Color Card = Color.FromArgb(20, 24, 30);
    private static readonly Color Card2 = Color.FromArgb(28, 33, 41);
    private static readonly Color Line = Color.FromArgb(39, 45, 55);
    private static readonly Color Txt = Color.FromArgb(233, 238, 244);
    private static readonly Color Txt2 = Color.FromArgb(150, 162, 176);
    private static readonly Color Txt3 = Color.FromArgb(104, 116, 132);
    private static readonly Color Ok = Color.FromArgb(127, 227, 154);
    private static readonly Color Warn = Color.FromArgb(233, 196, 106);

    private Color _accent = Color.FromArgb(224, 53, 43);

    // -------------------------------------------------------------- каркас

    private BackdropPanel _root = null!;
    private readonly Panel _sidebar = new();
    private readonly Panel _screens = new();
    private readonly Panel _titleStrip = new();
    private readonly Dictionary<string, Panel> _screenPanels = new(StringComparer.OrdinalIgnoreCase);

    private readonly PictureBox _logo = new();
    private readonly Label _projectTitle = new();
    private readonly Label _projectSub = new();
    private readonly Label _profileName = new();
    private readonly Label _profileSub = new();
    private readonly List<(FlatButton Button, string View)> _nav = [];

    // Блок «шапка» на экране.
    private readonly Label _statVersion = new();
    private readonly Label _statServer = new();
    private readonly Label _statMap = new();

    // Блок «список серверов».
    private TextBox _search = null!;
    private FlowLayoutPanel _chips = null!;
    private FlowLayoutPanel _rows = null!;
    private ScrollHost _rowsHost = null!;
    private Label _serversCount = null!;

    // Блок «обновление/проверки».
    private Label _updateCaption = null!;
    private Label _updateHint = null!;
    private AccentProgress _updateBar = null!;
    private FlatButton _updateButton = null!;
    private FlowLayoutPanel _fileRows = null!;
    private ScrollHost _filesHost = null!;

    // Блок «магазин».
    private FlowLayoutPanel _shopRows = null!;
    private ScrollHost _shopHost = null!;

    // Блок «настройки».
    private TextBox _playerName = null!;
    private CheckBox _accept = null!;
    private TextBox _configUrl = null!;
    private FlatButton _loadConfig = null!;
    private Label _gamePath = null!;

    // Блок «поддержка/новости».
    private Label _supportText = null!;
    private Label _newsText = null!;

    // -------------------------------------------------------------- состояние

    private LauncherConfig? _config;
    private LayoutInfo _layout = LayoutDefaults.Create();
    private ServerEntry? _selected;
    private LocalSettings _settings = new();
    private string _workshopRoot = "";
    private string _gameExe = "";
    private Image? _background;
    private string _currentView = "";
    private string _chip = "";

    private readonly Dictionary<string, Image> _covers = new();
    private readonly Dictionary<string, Image> _shopImages = new();

    public MainForm()
    {
        Text = "DayZ Pulse Launcher";

        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(1);

        Width = 1180;
        Height = 720;
        MinimumSize = new Size(980, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Txt;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;
        KeyPreview = true;

        BuildShell();
        Shown += async (_, _) => await InitializeAsync();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            var dark = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }

            var round = 2;
            DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        }
        catch
        {
            // Оформление не критично.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_NCHITTEST = 0x0084;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if ((int)m.Result == HTCLIENT)
            {
                const int grip = 6;
                var raw = m.LParam.ToInt32();
                var screen = new Point((short)(raw & 0xFFFF), (short)((raw >> 16) & 0xFFFF));
                var p = PointToClient(screen);

                var left = p.X <= grip;
                var right = p.X >= ClientSize.Width - grip;
                var top = p.Y <= grip;
                var bottom = p.Y >= ClientSize.Height - grip;

                var hit = (left, right, top, bottom) switch
                {
                    (true, _, true, _) => HTTOPLEFT,
                    (_, true, true, _) => HTTOPRIGHT,
                    (true, _, _, true) => HTBOTTOMLEFT,
                    (_, true, _, true) => HTBOTTOMRIGHT,
                    (true, _, _, _) => HTLEFT,
                    (_, true, _, _) => HTRIGHT,
                    (_, _, true, _) => HTTOP,
                    (_, _, _, true) => HTBOTTOM,
                    _ => HTCLIENT
                };

                if (hit != HTCLIENT)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }

            return;
        }

        base.WndProc(ref m);
    }

    private void DragWindow()
    {
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    // ================================================================== каркас

    private void BuildShell()
    {
        _root = new BackdropPanel(() => _background) { Dock = DockStyle.Fill, Padding = new Padding(1) };
        Controls.Add(_root);

        _screens.Dock = DockStyle.Fill;
        _screens.BackColor = Bg;

        BuildSidebar();

        _root.Controls.Add(_screens);
        _root.Controls.Add(_sidebar);

        BuildTitleStrip();

        RenderLayout(_layout);
    }

    /// <summary>
    /// Полоса с кнопками окна (свернуть/закрыть) и областью перетаскивания —
    /// заменяет системный заголовок. Плавающая, поверх содержимого справа.
    /// </summary>
    private void BuildTitleStrip()
    {
        _titleStrip.Dock = DockStyle.Top;
        _titleStrip.Height = 40;
        _titleStrip.BackColor = Color.Transparent;
        _titleStrip.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        var close = WindowButton("✕");
        close.Click += (_, _) => Close();

        var min = WindowButton("—");
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;

        close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        min.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        void Place()
        {
            close.SetBounds(_titleStrip.ClientSize.Width - 46, 0, 46, 40);
            min.SetBounds(_titleStrip.ClientSize.Width - 92, 0, 46, 40);
        }

        _titleStrip.Resize += (_, _) => Place();
        _titleStrip.Controls.Add(close);
        _titleStrip.Controls.Add(min);
        Place();

        _root.Controls.Add(_titleStrip);
    }

    private static FlatButton WindowButton(string glyph) => new()
    {
        Text = glyph,
        ForeColor = Txt2,
        Font = new Font("Segoe UI", 10f),
        Radius = 0,
        HoverBack = Color.FromArgb(70, 255, 255, 255),
        DownBack = Color.FromArgb(120, 255, 255, 255)
    };

    private void BuildSidebar()
    {
        _sidebar.Dock = DockStyle.Left;
        _sidebar.Width = 232;
        _sidebar.BackColor = Side;

        // Профиль игрока внизу.
        var profile = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = Side };
        profile.Paint += (_, e) =>
        {
            var g = e.Graphics;
            using var pen = new Pen(Line);
            g.DrawLine(pen, 16, 0, profile.Width - 16, 0);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(_accent);
            g.FillEllipse(brush, 16, 18, 32, 32);
            TextRenderer.DrawText(g, "☺", new Font("Segoe UI", 12f), new Rectangle(16, 18, 32, 32),
                Color.FromArgb(12, 12, 12), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };

        _profileName.AutoSize = false;
        _profileName.ForeColor = Txt;
        _profileName.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _profileName.SetBounds(58, 16, 166, 20);
        _profileName.Text = "Игрок";

        _profileSub.AutoSize = false;
        _profileSub.ForeColor = Txt3;
        _profileSub.Font = new Font("Segoe UI", 8f);
        _profileSub.SetBounds(58, 36, 166, 18);
        _profileSub.Text = "не подключён";

        profile.Controls.Add(_profileName);
        profile.Controls.Add(_profileSub);

        // Шапка проекта.
        var head = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Side };
        head.Paint += (_, e) =>
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawLine(pen, 16, head.Height - 1, head.Width - 16, head.Height - 1);
        };

        _logo.SizeMode = PictureBoxSizeMode.Zoom;
        _logo.BackColor = Side;
        _logo.SetBounds(18, 22, 40, 40);
        _logo.Visible = false;

        _projectTitle.AutoSize = false;
        _projectTitle.ForeColor = Txt;
        _projectTitle.BackColor = Side;
        _projectTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        _projectTitle.SetBounds(18, 26, 200, 24);
        _projectTitle.Text = "DayZ Pulse";

        _projectSub.AutoSize = false;
        _projectSub.ForeColor = Txt3;
        _projectSub.BackColor = Side;
        _projectSub.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        _projectSub.SetBounds(18, 50, 200, 16);
        _projectSub.Text = "ЛАУНЧЕР";

        head.Controls.Add(_logo);
        head.Controls.Add(_projectTitle);
        head.Controls.Add(_projectSub);

        // Пункты меню заполняются из раскладки (см. RenderLayout).
        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Side,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(12, 12, 12, 0),
            Name = "nav"
        };

        _sidebar.Controls.Add(nav);
        _sidebar.Controls.Add(profile);
        _sidebar.Controls.Add(head);
    }

    private FlowLayoutPanel NavPanel => (FlowLayoutPanel)_sidebar.Controls["nav"]!;

    // ================================================================== рендер раскладки

    /// <summary>Строит экраны и блоки по раскладке.</summary>
    private void RenderLayout(LayoutInfo layout)
    {
        _layout = layout;

        foreach (var panel in _screenPanels.Values)
        {
            panel.Dispose();
        }

        _screenPanels.Clear();
        _screens.Controls.Clear();

        var nav = NavPanel;
        nav.Controls.Clear();
        _nav.Clear();

        foreach (var screen in layout.Screens)
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Visible = false };
            foreach (var block in screen.Blocks)
            {
                var control = RenderBlock(block);
                if (control is not null)
                {
                    control.SetBounds(block.X, block.Y, Math.Max(20, block.W), Math.Max(20, block.H));
                    panel.Controls.Add(control);
                }
            }

            _screens.Controls.Add(panel);
            _screenPanels[screen.Id] = panel;

            var icon = string.IsNullOrWhiteSpace(screen.Icon) ? "•" : screen.Icon;
            var item = CreateNavButton($"{icon}   {screen.Title}", screen.Id);
            item.Size = new Size(208, 42);
            item.Margin = new Padding(0, 0, 0, 4);
            nav.Controls.Add(item);
            _nav.Add((item, screen.Id));
        }

        if (!string.IsNullOrEmpty(_currentView) && _screenPanels.ContainsKey(_currentView))
        {
            ShowView(_currentView);
        }
        else if (layout.Screens.Count > 0)
        {
            ShowView(layout.Screens[0].Id);
        }
    }

    /// <summary>Создаёт контрол для блока по его типу. Неизвестный — пропускается.</summary>
    private Control? RenderBlock(BlockInfo block) => block.Type switch
    {
        BlockTypes.Header => RenderHeaderBlock(block),
        BlockTypes.ServerList => RenderServerListBlock(block),
        BlockTypes.Checks => RenderChecksBlock(block),
        BlockTypes.Shop => RenderShopBlock(block),
        BlockTypes.Settings => RenderSettingsBlock(block),
        BlockTypes.Support => RenderSupportBlock(block),
        BlockTypes.News => RenderNewsBlock(block),
        BlockTypes.Text => RenderTextBlock(block),
        BlockTypes.Image => RenderImageBlock(block),
        BlockTypes.Button => RenderButtonBlock(block),
        BlockTypes.Spacer => new Panel { BackColor = Color.Transparent },
        _ => null
    };

    // ---------- блок «шапка» ----------

    private Control RenderHeaderBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Side };
        panel.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        var title = new Label
        {
            Text = "DayZ Pulse",
            AutoSize = true,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            Location = new Point(24, 10),
            Name = "headerTitle"
        };
        title.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        var subtitle = new Label
        {
            Text = "лаунчер сообщества",
            AutoSize = true,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f),
            Location = new Point(26, 34),
            Name = "headerSub"
        };
        subtitle.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        // Плитки со сведениями справа (переопределяется в ApplyConfig).
        _statVersion.Text = "версия —";
        _statServer.Text = "сервер —";
        _statMap.Text = "карта —";

        var stats = new Panel { Dock = DockStyle.Right, Width = 400, BackColor = Color.Transparent, Name = "headerStats" };
        stats.Paint += (_, e) => PaintStatTiles(e.Graphics, stats.ClientSize);
        stats.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        panel.Controls.Add(stats);
        panel.Controls.Add(title);
        panel.Controls.Add(subtitle);
        return panel;
    }

    private void PaintStatTiles(Graphics g, Size size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var parts = new[] { _statVersion.Text, _statServer.Text, _statMap.Text };
        var x = size.Width - 12;
        const int w = 122;

        using var f = new Font("Segoe UI", 8f);

        for (var i = parts.Length - 1; i >= 0; i--)
        {
            var bx = x - w;
            using (var card = new SolidBrush(Card))
            {
                g.FillRectangle(card, bx, 10, w - 8, size.Height - 20);
            }

            TextRenderer.DrawText(g, parts[i], f, new Rectangle(bx, 10, w - 8, size.Height - 20),
                Txt2, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            x -= w;
        }
    }

    // ---------- блок «список серверов» ----------

    private Control RenderServerListBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Bg };

        _search = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card,
            ForeColor = Txt,
            PlaceholderText = "Поиск по названию, карте или адресу…"
        };
        _search.SetBounds(0, 0, 340, 30);
        _search.TextChanged += (_, _) => RenderServers();

        _serversCount = new Label
        {
            AutoSize = false,
            ForeColor = Txt3,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _serversCount.SetBounds(352, 0, 320, 30);

        _chips = new FlowLayoutPanel
        {
            BackColor = Color.Transparent,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        _chips.SetBounds(0, 40, 900, 32);

        _rows = new FlowLayoutPanel { BackColor = Bg };
        _rowsHost = new ScrollHost();
        _rowsHost.Host(_rows);
        _rowsHost.Resize += (_, _) => LayoutRows();
        _rowsHost.SetBounds(0, 78, panel.Width, Math.Max(50, panel.Height - 78));

        panel.Controls.Add(_search);
        panel.Controls.Add(_serversCount);
        panel.Controls.Add(_chips);
        panel.Controls.Add(_rowsHost);

        panel.Resize += (_, _) =>
        {
            _chips.Width = Math.Max(100, panel.Width);
            _rowsHost.SetBounds(0, 78, panel.Width, Math.Max(50, panel.Height - 78));
            LayoutRows();
        };

        return panel;
    }

    // ---------- блок «проверки/обновление файлов» ----------

    private Control RenderChecksBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Bg };

        var card = new Panel { BackColor = Card, Padding = new Padding(16) };
        card.SetBounds(0, 0, panel.Width, 118);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _updateCaption = new Label
        {
            AutoSize = false,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            Text = "Сервер не выбран"
        };
        _updateCaption.SetBounds(16, 14, 560, 22);

        _updateHint = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            Font = new Font("Segoe UI", 8.5f),
            Text = "Выберите сервер в разделе «Серверы»."
        };
        _updateHint.SetBounds(16, 38, 640, 20);

        _updateBar = new AccentProgress { Accent = _accent };
        _updateBar.SetBounds(16, 66, 560, 10);

        _updateButton = new FlatButton
        {
            Text = "Проверить файлы",
            ForeColor = Txt,
            BackColor = Card2,
            BorderColor = Line,
            Radius = 8,
            HoverBack = Color.FromArgb(40, 255, 255, 255)
        };
        _updateButton.SetBounds(0, 52, 168, 34);
        _updateButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _updateButton.Click += (_, _) => CheckFiles();

        card.Controls.Add(_updateCaption);
        card.Controls.Add(_updateHint);
        card.Controls.Add(_updateBar);
        card.Controls.Add(_updateButton);

        _fileRows = new FlowLayoutPanel { BackColor = Bg };
        _filesHost = new ScrollHost();
        _filesHost.Host(_fileRows);
        _filesHost.Resize += (_, _) => LayoutFiles();

        panel.Controls.Add(_filesHost);
        panel.Controls.Add(card);

        panel.Resize += (_, _) =>
        {
            card.Width = panel.Width;
            _updateButton.Left = Math.Max(16, panel.Width - 184);
            _filesHost.SetBounds(0, 132, panel.Width, Math.Max(50, panel.Height - 132));
            LayoutFiles();
        };

        return panel;
    }

    // ---------- блок «магазин» ----------

    private Control RenderShopBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Bg };

        _shopRows = new FlowLayoutPanel { BackColor = Bg };
        _shopHost = new ScrollHost();
        _shopHost.Host(_shopRows);
        _shopHost.Resize += (_, _) => LayoutShop();

        panel.Controls.Add(_shopHost);
        panel.Resize += (_, _) =>
        {
            _shopHost.SetBounds(0, 0, panel.Width, Math.Max(50, panel.Height));
            LayoutShop();
        };

        return panel;
    }

    // ---------- блок «настройки» ----------

    private Control RenderSettingsBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Bg, AutoScroll = true };

        var card = new Panel { BackColor = Card, Padding = new Padding(18) };
        card.SetBounds(0, 0, panel.Width, 300);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _playerName = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card2,
            ForeColor = Txt,
            MaxLength = 32
        };
        _playerName.SetBounds(18, 42, 320, 28);
        _playerName.TextChanged += (_, _) =>
        {
            _profileName.Text = _playerName.Text.Length > 0 ? _playerName.Text : "Игрок";
        };

        _accept = new CheckBox
        {
            Text = "Согласен на клиентские проверки (процессы, система)",
            AutoSize = true,
            ForeColor = Txt2,
            BackColor = Color.Transparent
        };
        _accept.SetBounds(18, 82, 460, 24);

        _configUrl = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card2,
            ForeColor = Txt,
            PlaceholderText = "https://ваш-сайт/launcher.json"
        };
        _configUrl.SetBounds(18, 146, 560, 28);

        _loadConfig = new FlatButton
        {
            Text = "Загрузить",
            ForeColor = Txt,
            BackColor = Card2,
            BorderColor = Line,
            Radius = 8,
            HoverBack = Color.FromArgb(40, 255, 255, 255)
        };
        _loadConfig.SetBounds(586, 146, 130, 28);
        _loadConfig.Click += async (_, _) => await LoadConfigAsync();

        _gamePath = new Label
        {
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent
        };
        _gamePath.SetBounds(18, 190, 700, 44);

        card.Controls.Add(FieldLabel("Ник в игре", 18, 18));
        card.Controls.Add(_playerName);
        card.Controls.Add(_accept);
        card.Controls.Add(FieldLabel("Адрес launcher.json (сайт админа или путь к файлу)", 18, 122));
        card.Controls.Add(_configUrl);
        card.Controls.Add(_loadConfig);
        card.Controls.Add(_gamePath);

        panel.Controls.Add(card);
        panel.Resize += (_, _) => card.Width = panel.Width;

        return panel;
    }

    // ---------- блок «поддержка» ----------

    private Control RenderSupportBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Bg };

        var card = new Panel { BackColor = Card, Padding = new Padding(18) };
        card.SetBounds(0, 0, panel.Width, 200);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _supportText = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            Text = "Свяжитесь с администрацией проекта по ссылкам ниже."
        };
        _supportText.SetBounds(18, 16, 660, 120);

        var buttons = new FlowLayoutPanel
        {
            Location = new Point(16, 146),
            Size = new Size(700, 40),
            BackColor = Color.Transparent,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        buttons.Controls.Add(LinkButton("Сообщество", () => OpenUrl(_config?.Support.Discord ?? _config?.Links.Community)));
        buttons.Controls.Add(LinkButton("Сайт", () => OpenUrl(_config?.Support.Website ?? _config?.Links.Website)));
        buttons.Controls.Add(LinkButton("Поддержать", () => OpenUrl(_config?.Support.Donate)));

        card.Controls.Add(_supportText);
        card.Controls.Add(buttons);

        var newsCard = new Panel { BackColor = Card, Padding = new Padding(18) };
        newsCard.SetBounds(0, 214, panel.Width, Math.Max(120, panel.Height - 214));
        newsCard.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

        var newsHead = new Label
        {
            Text = "Новости",
            AutoSize = true,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Location = new Point(18, 14)
        };

        _newsText = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            Padding = new Padding(0, 40, 0, 0)
        };
        _newsText.Dock = DockStyle.Fill;

        newsCard.Controls.Add(_newsText);
        newsCard.Controls.Add(newsHead);

        panel.Controls.Add(newsCard);
        panel.Controls.Add(card);

        panel.Resize += (_, _) =>
        {
            card.Width = panel.Width;
            newsCard.SetBounds(0, 214, panel.Width, Math.Max(120, panel.Height - 214));
        };

        return panel;
    }

    // ---------- блок «новости» ----------

    private Control RenderNewsBlock(BlockInfo block)
    {
        var panel = new Panel { BackColor = Card, Padding = new Padding(16) };

        var head = new Label
        {
            Text = block.Props.GetValueOrDefault("title", "Новости"),
            AutoSize = true,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Location = new Point(16, 12)
        };

        var body = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 38, 0, 0),
            Name = "newsBody"
        };

        panel.Controls.Add(body);
        panel.Controls.Add(head);
        return panel;
    }

    // ---------- простые блоки ----------

    private static Control RenderTextBlock(BlockInfo block)
    {
        var label = new Label
        {
            Text = block.Props.GetValueOrDefault("text", ""),
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", float.TryParse(block.Props.GetValueOrDefault("size", "9.5"), out var s) ? s : 9.5f)
        };

        var panel = new Panel { BackColor = Color.Transparent, Padding = new Padding(4) };
        panel.Controls.Add(label);
        return panel;
    }

    private Control RenderImageBlock(BlockInfo block)
    {
        var picture = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Card,
            Dock = DockStyle.Fill
        };

        var url = block.Props.GetValueOrDefault("url", "");
        if (!string.IsNullOrWhiteSpace(url))
        {
            TryLoadImage(url, "block-" + Math.Abs(url.GetHashCode()) + ".img", image => picture.Image = image);
        }

        var panel = new Panel { BackColor = Color.Transparent };
        panel.Controls.Add(picture);
        return panel;
    }

    private Control RenderButtonBlock(BlockInfo block)
    {
        var button = new FlatButton
        {
            Text = block.Props.GetValueOrDefault("text", "Кнопка"),
            ForeColor = Color.FromArgb(12, 12, 12),
            BackColor = _accent,
            Radius = 8,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            HoverBack = Blend(_accent, Color.White, 0.16f),
            Dock = DockStyle.Fill
        };

        var action = block.Props.GetValueOrDefault("action", "url");
        var value = block.Props.GetValueOrDefault("value", "");

        button.Click += async (_, _) =>
        {
            if (action == "play")
            {
                await PlayAsync();
            }
            else
            {
                OpenUrl(value);
            }
        };

        var panel = new Panel { BackColor = Color.Transparent, Padding = new Padding(2) };
        panel.Controls.Add(button);
        return panel;
    }

    // ================================================================== навигация

    private void ShowView(string view)
    {
        _currentView = view;

        foreach (var (id, panel) in _screenPanels)
        {
            panel.Visible = string.Equals(id, view, StringComparison.OrdinalIgnoreCase);
        }

        if (string.Equals(view, "update", StringComparison.OrdinalIgnoreCase))
        {
            RenderFiles();
        }

        if (string.Equals(view, "shop", StringComparison.OrdinalIgnoreCase))
        {
            LayoutShop();
        }

        foreach (var (button, name) in _nav)
        {
            var active = string.Equals(name, view, StringComparison.OrdinalIgnoreCase);
            button.Selected = active;
            button.ForeColor = active ? Txt : Txt2;
        }
    }

    private void ApplyAccent(Color accent)
    {
        _accent = accent;
        _sidebar.Invalidate(true);
        Invalidate(true);
    }

    // ================================================================== запуск

    private async Task InitializeAsync()
    {
        _settings = ConfigLoader.LoadSettings();

        var nearExe = Path.Combine(AppContext.BaseDirectory, "launcher.json");
        if (string.IsNullOrWhiteSpace(_settings.ConfigSource) && File.Exists(nearExe))
        {
            _settings.ConfigSource = nearExe;
        }

        if (_configUrl is not null)
        {
            _configUrl.Text = _settings.ConfigSource;
        }

        if (_playerName is not null)
        {
            _playerName.Text = _settings.PlayerName;
        }

        if (_accept is not null)
        {
            _accept.Checked = _settings.ChecksAccepted;
        }

        _profileName.Text = _settings.PlayerName.Length > 0 ? _settings.PlayerName : "Игрок";

        var steam = SteamLocator.Locate(_settings.SteamPath);
        if (steam is null || steam.Error is not null)
        {
            _profileSub.Text = "Steam/DayZ не найдены";
            if (_gamePath is not null)
            {
                _gamePath.Text = "⚠ " + (steam?.Error ?? "Steam/DayZ не найдены.");
            }
        }
        else
        {
            _gameExe = SteamLocator.FindGameExe(steam.DayZDirectory) ?? "";
            _workshopRoot = steam.WorkshopDayZ;
            _profileSub.Text = _gameExe.Length > 0 ? "DayZ найден" : "DayZ_x64.exe не найден";
            if (_gamePath is not null)
            {
                _gamePath.Text = _gameExe.Length > 0
                    ? "DayZ: " + steam.DayZDirectory
                    : "⚠ Не найден DayZ_x64.exe в " + steam.DayZDirectory;
            }
        }

        // Вшитый в exe конфиг (пакет панели) — приоритетнее всего.
        var embedded = ConfigLoader.TryReadEmbedded();
        if (embedded is not null)
        {
            _config = embedded;
            ApplyConfig(embedded);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_settings.ConfigSource))
        {
            await LoadConfigAsync();
        }
    }

    private async Task LoadConfigAsync()
    {
        var source = _configUrl?.Text.Trim() ?? _settings.ConfigSource;
        if (source.Length == 0)
        {
            return;
        }

        if (_loadConfig is not null)
        {
            _loadConfig.Enabled = false;
        }

        try
        {
            var (config, _) = await ConfigLoader.LoadAsync(source);
            if (config is null)
            {
                return;
            }

            _config = config;
            _settings.ConfigSource = source;
            ConfigLoader.SaveSettings(_settings);
            ApplyConfig(config);
        }
        finally
        {
            if (_loadConfig is not null)
            {
                _loadConfig.Enabled = true;
            }
        }
    }

    private void ApplyConfig(LauncherConfig config)
    {
        _projectTitle.Text = config.Title;
        _projectSub.Text = string.IsNullOrWhiteSpace(config.Description) ? "ЛАУНЧЕР" : config.Description.ToUpperInvariant();
        ApplyAccent(ParseColor(config.Ui.Accent, _accent));

        if (!string.IsNullOrWhiteSpace(config.Ui.Logo))
        {
            TryLoadImage(config.Ui.Logo, "logo.img", image =>
            {
                _logo.Image = image;
                _logo.Visible = true;
                _projectTitle.Left = 68;
                _projectSub.Left = 68;
                _projectTitle.Width = 156;
                _projectSub.Width = 156;
            });
        }

        if (!string.IsNullOrWhiteSpace(config.Ui.Background))
        {
            TryLoadImage(config.Ui.Background, "bg.img", image => { _background = image; _root.Invalidate(); });
        }

        if (_playerName is not null && _playerName.Text.Length == 0 && config.Ui.DefaultName.Length > 0)
        {
            _playerName.Text = config.Ui.DefaultName;
            _profileName.Text = config.Ui.DefaultName;
        }

        // Раскладка: своя из конфига или встроенная.
        RenderLayout(config.Layout ?? LayoutDefaults.Create());

        UpdateHeaderTexts();

        if (_newsText is not null)
        {
            _newsText.Text = ToPlainText(config.News);
        }

        if (_supportText is not null)
        {
            _supportText.Text = string.IsNullOrWhiteSpace(config.Support.Text)
                ? "Свяжитесь с администрацией проекта по ссылкам ниже."
                : config.Support.Text;
        }

        // Новостной блок (если размещён отдельным блоком).
        foreach (var panel in _screenPanels.Values)
        {
            foreach (var body in panel.Controls.Find("newsBody", true))
            {
                if (body is Label label)
                {
                    label.Text = ToPlainText(config.News);
                }
            }
        }

        BuildChips();
        SelectServer(config.Servers.FirstOrDefault(s => s.Id == _settings.LastServerId) ?? config.Servers.FirstOrDefault());
        RenderShop(config);
    }

    private void UpdateHeaderTexts()
    {
        _statVersion.Text = "версия: " + (typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "—");

        if (_selected is not null)
        {
            _statServer.Text = "сервер: " + _selected.Name;
            _statMap.Text = "карта: " + MapLabel(_selected.Map);
        }
    }

    // ================================================================== серверы

    private void BuildChips()
    {
        if (_chips is null)
        {
            return;
        }

        _chips.Controls.Clear();
        _chip = "";

        void Add(string value, string text)
        {
            var chip = new FlatButton
            {
                Text = text,
                ForeColor = Txt2,
                Font = new Font("Segoe UI", 8.5f),
                Radius = 14,
                AutoSize = false,
                Size = new Size(TextRenderer.MeasureText(text, new Font("Segoe UI", 8.5f)).Width + 28, 28),
                Margin = new Padding(0, 0, 8, 0),
                HoverBack = Color.FromArgb(30, 255, 255, 255),
                SelectedBack = Blend(_accent, Side, 0.6f)
            };

            chip.Click += (_, _) =>
            {
                _chip = value;
                foreach (var c in _chips.Controls.OfType<FlatButton>())
                {
                    c.Selected = ReferenceEquals(c, chip);
                    c.ForeColor = c.Selected ? Txt : Txt2;
                }

                RenderServers();
            };

            _chips.Controls.Add(chip);
        }

        Add("", "Все");
        foreach (var map in (_config?.Servers ?? []).Select(s => s.Map).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct())
        {
            Add(map, MapLabel(map));
        }

        if (_chips.Controls.Count > 0 && _chips.Controls[0] is FlatButton first)
        {
            first.Selected = true;
            first.ForeColor = Txt;
        }
    }

    private void RenderServers()
    {
        if (_rows is null)
        {
            return;
        }

        _rows.Controls.Clear();

        var servers = _config?.Servers ?? [];
        var query = _search?.Text.Trim() ?? "";

        var filtered = servers
            .Where(s => _chip.Length == 0 || string.Equals(s.Map, _chip, StringComparison.OrdinalIgnoreCase))
            .Where(s => query.Length == 0 ||
                        s.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        s.Map.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        s.Connect.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        s.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (_serversCount is not null)
        {
            _serversCount.Text = filtered.Count == servers.Count
                ? $"всего серверов: {servers.Count}"
                : $"показано: {filtered.Count} из {servers.Count}";
        }

        if (filtered.Count == 0)
        {
            _rows.Controls.Add(new Label
            {
                Text = servers.Count == 0 ? "В конфигурации нет серверов." : "Ничего не найдено.",
                ForeColor = Txt3,
                AutoSize = true,
                Margin = new Padding(8, 12, 0, 0)
            });
            LayoutRows();
            return;
        }

        foreach (var server in filtered)
        {
            _rows.Controls.Add(BuildServerRow(server));
        }

        LayoutRows();
    }

    private Control BuildServerRow(ServerEntry server)
    {
        var row = new Panel
        {
            Width = 760,
            Height = 92,
            BackColor = Card,
            Margin = new Padding(0, 0, 0, 10),
            Tag = server
        };

        row.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var selected = ReferenceEquals(server, _selected);
            using (var border = new Pen(selected ? _accent : Line, selected ? 2 : 1))
            {
                using var path = RoundedPath(new Rectangle(0, 0, row.Width - 1, row.Height - 1), 10);
                g.DrawPath(border, path);
            }

            var cover = new Rectangle(12, 12, 128, row.Height - 24);
            using (var path = RoundedPath(cover, 8))
            {
                var color = ParseColor(server.Color, _accent);
                if (server.Cover.Length > 0 && _covers.TryGetValue(server.Id, out var img) && img is not null)
                {
                    var old = g.Clip;
                    g.SetClip(path);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var scale = Math.Max((float)cover.Width / img.Width, (float)cover.Height / img.Height);
                    g.DrawImage(img, new Rectangle(cover.X + (cover.Width - (int)(img.Width * scale)) / 2,
                        cover.Y + (cover.Height - (int)(img.Height * scale)) / 2,
                        (int)(img.Width * scale), (int)(img.Height * scale)));
                    g.Clip = old;
                }
                else
                {
                    using var brush = new LinearGradientBrush(cover, Blend(color, Bg, 0.45f), Blend(color, Bg, 0.85f),
                        LinearGradientMode.ForwardDiagonal);
                    g.FillPath(brush, path);
                }

                using var dot = new SolidBrush(ParseColor(server.Color, _accent));
                g.FillEllipse(dot, 20, 20, 10, 10);
                using var mapFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                TextRenderer.DrawText(g, MapLabel(server.Map).ToUpperInvariant(), mapFont,
                    new Rectangle(cover.X + 4, cover.Bottom - 22, cover.Width - 8, 18),
                    Txt, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            }

            var x = cover.Right + 16;

            using var tf = new Font("Segoe UI", 12f, FontStyle.Bold);
            TextRenderer.DrawText(g, server.Name, tf, new Rectangle(x, 14, row.Width - x - 150, 24),
                Txt, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using var df = new Font("Segoe UI", 8.5f);
            TextRenderer.DrawText(g, server.Description, df, new Rectangle(x, 40, row.Width - x - 150, 20),
                Txt2, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var tags = $"{MapLabel(server.Map)}   ·   {server.Connect}:{server.Port}   ·   модов: {server.Mods.Count}";
            TextRenderer.DrawText(g, tags, df, new Rectangle(x, 62, row.Width - x - 150, 20),
                Txt3, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.RightToLeft);
        };

        row.Click += (_, _) => SelectServer(server);

        var play = new FlatButton
        {
            Text = "ИГРАТЬ",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(12, 12, 12),
            BackColor = _accent,
            Radius = 8,
            HoverBack = Blend(_accent, Color.White, 0.16f),
            DownBack = Blend(_accent, Color.Black, 0.18f)
        };
        play.Click += async (_, _) => { SelectServer(server); await PlayAsync(); };
        row.Controls.Add(play);

        void PlacePlay() => play.SetBounds(row.Width - 116, 28, 104, 36);
        row.Resize += (_, _) => PlacePlay();
        PlacePlay();

        if (!string.IsNullOrWhiteSpace(server.Cover) && !_covers.ContainsKey(server.Id))
        {
            _covers[server.Id] = null!;
            var id = server.Id;
            TryLoadImage(server.Cover, "cover-" + server.Id + ".img", image =>
            {
                _covers[id] = image;
                foreach (Control control in _rows.Controls)
                {
                    if (control.Tag is ServerEntry se && se.Id == id)
                    {
                        control.Invalidate();
                    }
                }
            });
        }

        return row;
    }

    private void LayoutRows()
    {
        if (_rows is null || _rowsHost is null)
        {
            return;
        }

        var width = Math.Max(300, _rowsHost.ClientSize.Width - _rowsHost.Padding.Right);
        var y = 0;

        foreach (Control row in _rows.Controls)
        {
            row.Width = width;
            row.Location = new Point(0, y);
            y += row.Height + row.Margin.Bottom;
        }

        _rows.Height = y + 8;
        _rows.Width = width;
        _rowsHost.Refresh();
    }

    private void SelectServer(ServerEntry? server)
    {
        _selected = server;

        if (server is not null)
        {
            _settings.LastServerId = server.Id;
            ConfigLoader.SaveSettings(_settings);
        }

        UpdateHeaderTexts();
        _rows?.Invalidate(true);
        RenderFiles();
    }

    // ================================================================== обновление

    private void CheckFiles()
    {
        if (_selected is null)
        {
            if (_updateHint is not null)
            {
                _updateHint.Text = "Сначала выберите сервер в разделе «Серверы».";
            }

            return;
        }

        if (_workshopRoot.Length == 0)
        {
            if (_updateHint is not null)
            {
                _updateHint.Text = "Steam не найден — состояние файлов неизвестно.";
            }

            return;
        }

        var states = ModResolver.Resolve(_selected.Mods, _workshopRoot);
        var missing = ModResolver.Missing(states).Count;
        var total = states.Count;
        var percent = total == 0 ? 100 : (int)Math.Round(100.0 * (total - missing) / total);

        if (_updateBar is not null)
        {
            _updateBar.Value = percent;
        }

        if (_updateHint is not null)
        {
            _updateHint.Text = total == 0
                ? "У сервера нет клиентских модов — файлы в порядке."
                : $"Проверено: {total - missing} из {total} · не хватает: {missing}";
        }

        if (_updateButton is not null)
        {
            _updateButton.Text = missing > 0 ? "Подписаться на моды" : "Проверить файлы";
        }

        RenderFiles();
    }

    private void RenderFiles()
    {
        if (_fileRows is null)
        {
            return;
        }

        _fileRows.Controls.Clear();

        if (_selected is null)
        {
            if (_updateCaption is not null)
            {
                _updateCaption.Text = "Сервер не выбран";
            }

            if (_updateHint is not null)
            {
                _updateHint.Text = "Выберите сервер в разделе «Серверы».";
            }

            if (_updateBar is not null)
            {
                _updateBar.Value = 0;
            }

            if (_updateButton is not null)
            {
                _updateButton.Text = "Проверить файлы";
            }

            LayoutFiles();
            return;
        }

        if (_updateCaption is not null)
        {
            _updateCaption.Text = _selected.Name + " — клиентские файлы";
        }

        var states = _workshopRoot.Length > 0
            ? ModResolver.Resolve(_selected.Mods, _workshopRoot)
            : _selected.Mods.Select(m => new ModResolver.ModState(m, false, "")).ToList();

        if (states.Count == 0)
        {
            _fileRows.Controls.Add(new Label
            {
                Text = "У этого сервера нет обязательных клиентских модов.",
                ForeColor = Txt3,
                AutoSize = true,
                Margin = new Padding(4, 8, 0, 0)
            });
            LayoutFiles();
            return;
        }

        foreach (var state in states)
        {
            _fileRows.Controls.Add(BuildFileRow(state));
        }

        LayoutFiles();
    }

    private Control BuildFileRow(ModResolver.ModState state)
    {
        var row = new Panel { Height = 44, BackColor = Card, Margin = new Padding(0, 0, 0, 6) };

        row.Paint += (_, e) =>
        {
            var g = e.Graphics;

            using var nf = new Font("Segoe UI", 9.5f);
            TextRenderer.DrawText(g, state.Mod.Name.Length > 0 ? state.Mod.Name : state.Mod.Id, nf,
                new Rectangle(14, 0, row.Width - 320, row.Height), Txt,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using var idf = new Font("Consolas", 8.5f);
            TextRenderer.DrawText(g, state.Mod.Id, idf, new Rectangle(row.Width - 300, 0, 130, row.Height),
                Txt3, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            var (text, color) = state.Installed
                ? ("✓ установлен", Ok)
                : (state.Mod.Optional ? "необязательный" : "нет — подписаться", Warn);

            TextRenderer.DrawText(g, text, nf, new Rectangle(row.Width - 160, 0, 146, row.Height),
                color, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        };

        if (!state.Installed && !state.Mod.Optional)
        {
            row.Cursor = Cursors.Hand;
            row.Click += (_, _) => ModResolver.OpenInSteam(state.Mod.Id);
        }

        return row;
    }

    private void LayoutFiles()
    {
        if (_fileRows is null || _filesHost is null)
        {
            return;
        }

        var width = Math.Max(320, _filesHost.ClientSize.Width - _filesHost.Padding.Right);
        var y = 0;

        foreach (Control row in _fileRows.Controls)
        {
            row.Width = width;
            row.Location = new Point(0, y);
            y += row.Height + row.Margin.Bottom;
        }

        _fileRows.Height = y + 8;
        _fileRows.Width = width;
        _filesHost.Refresh();
    }

    // ================================================================== магазин

    private void RenderShop(LauncherConfig config)
    {
        if (_shopRows is null)
        {
            return;
        }

        _shopRows.Controls.Clear();

        var items = config.Shop.Items;
        if (items.Count == 0)
        {
            _shopRows.Controls.Add(new Label
            {
                Text = "Товары не настроены. Добавьте их в launcher.json (раздел shop) на панели.",
                ForeColor = Txt3,
                AutoSize = true,
                Margin = new Padding(6, 10, 0, 0)
            });
            LayoutShop();
            return;
        }

        foreach (var item in items)
        {
            _shopRows.Controls.Add(BuildShopCard(item));
        }

        LayoutShop();
    }

    private Control BuildShopCard(ShopItem item)
    {
        var card = new Panel { Width = 300, Height = 190, BackColor = Card, Margin = new Padding(0, 0, 14, 14) };

        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Line))
            {
                using var path = RoundedPath(new Rectangle(0, 0, card.Width - 1, card.Height - 1), 10);
                g.DrawPath(pen, path);
            }

            var imgRect = new Rectangle(12, 12, card.Width - 24, 84);
            using (var path = RoundedPath(imgRect, 8))
            {
                if (item.Image.Length > 0 && _shopImages.TryGetValue(item.Name, out var img) && img is not null)
                {
                    var old = g.Clip;
                    g.SetClip(path);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var scale = Math.Max((float)imgRect.Width / img.Width, (float)imgRect.Height / img.Height);
                    g.DrawImage(img, new Rectangle(imgRect.X + (imgRect.Width - (int)(img.Width * scale)) / 2,
                        imgRect.Y + (imgRect.Height - (int)(img.Height * scale)) / 2,
                        (int)(img.Width * scale), (int)(img.Height * scale)));
                    g.Clip = old;
                }
                else
                {
                    using var brush = new LinearGradientBrush(imgRect, Blend(_accent, Bg, 0.5f), Blend(_accent, Bg, 0.88f),
                        LinearGradientMode.ForwardDiagonal);
                    g.FillPath(brush, path);
                }
            }

            using var nf = new Font("Segoe UI", 10f, FontStyle.Bold);
            TextRenderer.DrawText(g, item.Name, nf, new Rectangle(14, 104, card.Width - 28, 22), Txt,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using var df = new Font("Segoe UI", 8.5f);
            TextRenderer.DrawText(g, item.Description, df, new Rectangle(14, 126, card.Width - 28, 34), Txt2,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (item.Price.Length > 0)
            {
                using var pf = new Font("Segoe UI", 10f, FontStyle.Bold);
                TextRenderer.DrawText(g, item.Price, pf, new Rectangle(14, card.Height - 26, card.Width - 28, 20),
                    _accent, TextFormatFlags.NoPrefix);
            }
        };

        if (item.Url.Length > 0)
        {
            card.Cursor = Cursors.Hand;
            card.Click += (_, _) => OpenUrl(item.Url);
        }

        if (item.Image.Length > 0 && !_shopImages.ContainsKey(item.Name))
        {
            var key = item.Name;
            _shopImages[key] = null!;
            TryLoadImage(item.Image, "shop-" + Math.Abs(key.GetHashCode()) + ".img", image =>
            {
                _shopImages[key] = image;
                _shopRows?.Invalidate(true);
            });
        }

        return card;
    }

    private void LayoutShop()
    {
        if (_shopRows is null || _shopHost is null)
        {
            return;
        }

        const int gap = 14;
        var available = Math.Max(300, _shopHost.ClientSize.Width - _shopHost.Padding.Right);
        var x = 0;
        var y = 0;
        var rowHeight = 0;

        foreach (Control card in _shopRows.Controls)
        {
            if (x > 0 && x + card.Width > available)
            {
                x = 0;
                y += rowHeight + gap;
                rowHeight = 0;
            }

            card.Location = new Point(x, y);
            x += card.Width + gap;
            rowHeight = Math.Max(rowHeight, card.Height);
        }

        _shopRows.Height = y + rowHeight + gap;
        _shopRows.Width = available;
        _shopHost.Refresh();
    }

    // ================================================================== играть

    private async Task PlayAsync()
    {
        if (_config is null || _selected is null)
        {
            return;
        }

        if (_gameExe.Length == 0)
        {
            ShowView("update");
            if (_updateHint is not null)
            {
                _updateHint.Text = "⚠ DayZ не найден. Установите игру через Steam.";
            }

            return;
        }

        if (_config.Check.Enabled && _config.Check.Required && _accept is not null && !_accept.Checked)
        {
            ShowView("settings");
            return;
        }

        var name = _playerName?.Text.Trim() ?? _settings.PlayerName;
        _settings.PlayerName = name;
        _settings.ChecksAccepted = _accept?.Checked ?? _settings.ChecksAccepted;
        ConfigLoader.SaveSettings(_settings);

        var server = _selected;
        var states = _workshopRoot.Length > 0 ? ModResolver.Resolve(server.Mods, _workshopRoot) : [];

        var missing = ModResolver.Missing(states);
        if (missing.Count > 0 && server.ModsRequired)
        {
            ShowView("update");
            if (_updateHint is not null)
            {
                _updateHint.Text = $"⚠ Не хватает модов: {missing.Count}. Подпишитесь на них ниже.";
            }

            return;
        }

        var modArgument = ModResolver.BuildModArgument(states);

        try
        {
            await new TelemetryService().ReportAsync(
                server, _config.Check, "launch",
                [.. states.Where(s => s.Installed).Select(s => s.Mod.Id)], _settings);
        }
        catch
        {
            // Телеметрия не должна мешать запуску.
        }

        var result = GameLauncher.Launch(server, _gameExe, modArgument, name);

        if (!result.Started)
        {
            ShowView("update");
            if (_updateHint is not null)
            {
                _updateHint.Text = "⚠ Не удалось запустить: " + result.Error;
            }
        }
    }

    // ================================================================== ресурсы

    private void TryLoadImage(string urlOrPath, string cacheName, Action<Image> apply)
    {
        try
        {
            if (urlOrPath.StartsWith("file://", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(urlOrPath, UriKind.Absolute, out var uri))
            {
                urlOrPath = uri.LocalPath;
            }

            if (urlOrPath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                var cache = Path.Combine(ConfigLoader.SettingsDir, cacheName);
                if (File.Exists(cache))
                {
                    try { apply(Image.FromFile(cache)); } catch { /* повреждён кеш */ }
                    return;
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        var bytes = await new HttpClient().GetByteArrayAsync(urlOrPath);
                        Directory.CreateDirectory(ConfigLoader.SettingsDir);
                        File.WriteAllBytes(cache, bytes);

                        var image = Image.FromStream(new MemoryStream(bytes));
                        BeginInvoke(() => apply(image));
                    }
                    catch
                    {
                        // не картинка / нет сети — не критично
                    }
                });
            }
            else if (File.Exists(urlOrPath))
            {
                apply(Image.FromFile(urlOrPath));
            }
        }
        catch
        {
            // Картинка не критична.
        }
    }

    // ================================================================== утилиты

    private FlatButton LinkButton(string text, Action onClick)
    {
        var b = new FlatButton
        {
            Text = text,
            ForeColor = Txt,
            BackColor = Card2,
            BorderColor = Line,
            Radius = 8,
            HoverBack = Color.FromArgb(40, 255, 255, 255),
            Size = new Size(150, 34),
            Margin = new Padding(0, 0, 10, 0)
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private FlatButton CreateNavButton(string text, string view)
    {
        var button = new FlatButton
        {
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            TextPadding = 16,
            ForeColor = Txt2,
            Font = new Font("Segoe UI", 10f),
            Radius = 9,
            HoverBack = Color.FromArgb(26, 255, 255, 255),
            SelectedBack = Blend(_accent, Side, 0.74f)
        };

        button.Click += (_, _) => ShowView(view);
        return button;
    }

    private static Label FieldLabel(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Txt3,
        BackColor = Color.Transparent,
        Location = new Point(x, y)
    };

    private static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R * (1 - t) + b.R * t),
        (int)(a.G * (1 - t) + b.G * t),
        (int)(a.B * (1 - t) + b.B * t));

    private static Color ParseColor(string? hex, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && hex.StartsWith('#') && hex.Length == 7)
            {
                return Color.FromArgb(
                    Convert.ToInt32(hex.Substring(1, 2), 16),
                    Convert.ToInt32(hex.Substring(3, 2), 16),
                    Convert.ToInt32(hex.Substring(5, 2), 16));
            }
        }
        catch
        {
            // Запасной цвет.
        }

        return fallback;
    }

    private static GraphicsPath RoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var r = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
        var d = r * 2;
        var b = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        if (d <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(b.X, b.Y, d, d, 180, 90);
        path.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
        path.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static string MapLabel(string? map) => map switch
    {
        "chernarusplus" => "Черноруссия",
        "enoch" => "Ливония",
        "livonia" => "Ливония",
        "sakhal" => "Сахалин",
        "namalsk" => "Намальск",
        "deerisle" => "Дир-Айл",
        _ => string.IsNullOrWhiteSpace(map) ? "" : map
    };

    private static string ToPlainText(string markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return markdown;
        }

        var text = markdown.Replace("\r\n", "\n");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^\s{0,3}#{1,6}\s*", "");
        text = text.Replace("**", "").Replace("__", "").Replace("`", "");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]+)\]\(([^)]+)\)", "$1 ($2)");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^\s*[-*]\s+", "• ");

        return text.Trim();
    }

    private static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Не критично.
        }
    }

    /// <summary>Корневая панель: рисует фото-фон и затемняет его.</summary>
    private sealed class BackdropPanel : Panel
    {
        private readonly Func<Image?> _image;

        public BackdropPanel(Func<Image?> image)
        {
            _image = image;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var rect = ClientRectangle;

            using (var brush = new SolidBrush(Bg))
            {
                e.Graphics.FillRectangle(brush, rect);
            }

            var image = _image();
            if (image is null)
            {
                return;
            }

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

            var scale = Math.Max((float)rect.Width / image.Width, (float)rect.Height / image.Height);
            var w = (int)(image.Width * scale);
            var h = (int)(image.Height * scale);
            e.Graphics.DrawImage(image, new Rectangle(
                rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h));

            using var shade = new LinearGradientBrush(
                rect, Color.FromArgb(172, Bg), Color.FromArgb(242, Bg), LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(shade, rect);
        }
    }

    /// <summary>Тонкая полоса прогресса с акцентным заполнением.</summary>
    private sealed class AccentProgress : Control
    {
        private int _value;

        public AccentProgress()
        {
            DoubleBuffered = true;
            Height = 10;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set
            {
                _value = Math.Clamp(value, 0, 100);
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color Accent { get; set; } = Color.FromArgb(224, 53, 43);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width, Height);
            using (var back = new SolidBrush(Card2))
            using (var path = RoundedPath(rect, Height / 2))
            {
                g.FillPath(back, path);
            }

            var w = (int)(Width * _value / 100.0);
            if (w > 2)
            {
                using var fill = new SolidBrush(Accent);
                using var path = RoundedPath(new Rectangle(0, 0, w, Height), Height / 2);
                g.FillPath(fill, path);
            }
        }
    }
}
