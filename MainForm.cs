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

    private AuroraBackdrop _root = null!;
    private BackdropSurface _topbar = null!;
    private BackdropSurface _content = null!;
    private readonly Label _logoText = new();
    private readonly Label _projectTitle = new();
    private readonly Label _projectSub = new();
    private StatusBadge _statusBadge = null!;
    private readonly PictureBox _logo = new();
    private readonly FlowLayoutPanel _tabs = new();
    private readonly Dictionary<string, Panel> _screenPanels = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(FlatButton Button, string View)> _nav = [];

    // Блок «шапка» на экране.
    private readonly Label _statVersion = new();
    private readonly Label _statServer = new();
    private readonly Label _statMap = new();
    private Label _headerTitle = null!;
    private Label _headerSub = null!;

    // Блок «список серверов».
    private FlowLayoutPanel _rows = null!;
    private ScrollHost _rowsHost = null!;
    private Label _serversCount = null!;

    // Блок «hero» (главная карточка выбранного сервера).
    private Control? _heroCard;
    private GlowButton _heroPlay = null!;
    private Label _heroTitle = null!;
    private Label _heroSub = null!;
    private Label _heroKicker = null!;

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

    // Блок «новости»: лента карточек.
    private SurfaceFlow? _newsRows;
    private ScrollHost? _newsHost;
    private readonly List<(Label Label, NewsItem Item)> _newsMetaLabels = [];

    // -------------------------------------------------------------- состояние

    private LauncherConfig? _config;
    private LayoutInfo _layout = LayoutDefaults.Create();
    private ServerEntry? _selected;
    private LocalSettings _settings = new();
    private string _settingsPlayerName = "Игрок";
    private string _workshopRoot = "";
    private string _gameExe = "";
    private Image? _background;
    private string _currentView = "";

    private readonly Dictionary<string, Image> _covers = new();
    private readonly Dictionary<string, Image> _shopImages = new();

    public MainForm()
    {
        Text = "DayZ Pulse Launcher";

        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(1);

        // Размер — от рабочего стола (с учётом DPI): окно занимает удобную
        // часть экрана, но не больше, и всегда целиком помещается.
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        var width = Math.Min(1180, (int)(work.Width * 0.86));
        var height = Math.Min(720, (int)(work.Height * 0.88));

        Width = Math.Max(900, width);
        Height = Math.Max(560, height);
        MinimumSize = new Size(900, 560);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(
            work.Left + (work.Width - Width) / 2,
            work.Top + (work.Height - Height) / 2);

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
        _root = new AuroraBackdrop(() => _background) { Dock = DockStyle.Fill, Padding = new Padding(1) };
        Controls.Add(_root);

        _content = new BackdropSurface(_root) { Dock = DockStyle.Fill };

        BuildTopbar();

        _root.Controls.Add(_content);
        _root.Controls.Add(_topbar);

        RenderLayout(_layout);
    }

    /// <summary>
    /// Верхняя полоса: логотип проекта, вкладки экранов, кнопки окна. Заменяет
    /// и системный заголовок, и боковое меню прошлой версии.
    /// </summary>
    private void BuildTopbar()
    {
        _topbar = new BackdropSurface(_root) { Dock = DockStyle.Top, Height = 64 };
        _topbar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };
        _topbar.Paint += (_, e) =>
        {
            using var pen = new Pen(Ui.Alpha(Line, 150));
            e.Graphics.DrawLine(pen, 0, _topbar.Height - 1, _topbar.Width, _topbar.Height - 1);
        };

        // Логотип-монограмма и название проекта.
        _logoText.AutoSize = false;
        _logoText.TextAlign = ContentAlignment.MiddleCenter;
        _logoText.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
        _logoText.ForeColor = Color.FromArgb(10, 12, 16);
        _logoText.SetBounds(24, 15, 34, 34);        _logoText.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, _logoText.Width - 1, _logoText.Height - 1);
            using var glow = new SolidBrush(Ui.Alpha(_accent, 90));
            using var path = Ui.Round(new Rectangle(-3, -3, rect.Width + 6, rect.Height + 6), 14);
            g.FillPath(glow, path);
            using var brush = new SolidBrush(_accent);
            using var body = Ui.Round(rect, 10);
            g.FillPath(brush, body);
        };

        _logo.SizeMode = PictureBoxSizeMode.Zoom;
        _logo.BackColor = Color.Transparent;
        _logo.SetBounds(24, 15, 34, 34);
        _logo.Visible = false;

        _projectTitle.AutoSize = false;
        _projectTitle.ForeColor = Txt;
        _projectTitle.BackColor = Color.Transparent;
        _projectTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        _projectTitle.SetBounds(68, 14, 170, 22);
        _projectTitle.Text = "DayZ Pulse";
        _projectTitle.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        _projectSub.AutoSize = false;
        _projectSub.ForeColor = Txt3;
        _projectSub.BackColor = Color.Transparent;
        _projectSub.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        _projectSub.SetBounds(69, 36, 260, 15);
        _projectSub.Text = "ЛАУНЧЕР";
        _projectSub.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        _logoText.Text = "DZ";
        _tabs.FlowDirection = FlowDirection.LeftToRight;
        _tabs.WrapContents = false;
        _tabs.AutoSize = false;
        _tabs.SetBounds(250, 12, 520, 40);
        _tabs.BackColor = Side;

        // Бейдж состояния (DayZ найден / версия).
        _statusBadge = new StatusBadge(_root);
        _statusBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _statusBadge.SetBounds(_topbar.Width - 300, 16, 168, 32);

        // Кнопки окна.
        var close = WindowButton("✕");
        close.Click += (_, _) => Close();
        var min = WindowButton("—");
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;
        close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        min.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        void Place() => PlaceTopbar();

        _topbar.Resize += (_, _) => Place();

        _topbar.Controls.Add(_logoText);
        _topbar.Controls.Add(_logo);
        _topbar.Controls.Add(_projectTitle);
        _topbar.Controls.Add(_projectSub);
        _topbar.Controls.Add(_tabs);
        _topbar.Controls.Add(_statusBadge);
        _topbar.Controls.Add(close);
        _topbar.Controls.Add(min);
        Place();
    }

    private static FlatButton WindowButton(string glyph) => new()
    {
        Text = glyph,
        ForeColor = Txt2,
        Font = new Font("Segoe UI", 10f),
        Radius = 0,
        HoverBack = Color.FromArgb(70, 255, 255, 255),
        DownBack = Color.FromArgb(120, 255, 255, 255),
        TabStop = false
    };

    private FlowLayoutPanel NavPanel => _tabs;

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
        _content.Controls.Clear();

        var nav = NavPanel;
        nav.Controls.Clear();
        _nav.Clear();

        foreach (var screen in layout.Screens)
        {
            var panel = new BackdropSurface(_root) { Dock = DockStyle.Fill, Visible = false };
            var placed = new List<(Control Control, BlockInfo Block)>();

            foreach (var block in screen.Blocks)
            {
                // Шапка вынесена в верхнюю полосу окна — блок «header» не рисуем.
                if (block.Type == BlockTypes.Header)
                {
                    continue;
                }

                var control = RenderBlock(block);
                if (control is not null)
                {
                    panel.Controls.Add(control);
                    placed.Add((control, block));
                }
            }

            // Раскладка задана в номинальном размере холста. Блок, прижатый к
            // правому или нижнему краю (там мало отступа), растягивается в ту
            // сторону; позиция слева/сверху сохраняется — блоки не наезжают.
            void Relayout()
            {
                var dw = panel.ClientSize.Width - layout.Width;
                var dh = panel.ClientSize.Height - layout.Height;

                foreach (var (control, block) in placed)
                {
                    var rightGap = layout.Width - (block.X + block.W);
                    var bottomGap = layout.Height - (block.Y + block.H);

                    var w = Math.Max(20, block.W + (rightGap <= 60 ? dw : 0));
                    var h = Math.Max(20, block.H + (bottomGap <= 60 ? dh : 0));

                    control.SetBounds(block.X, block.Y, w, h);
                }
            }

            panel.Resize += (_, _) => Relayout();
            panel.HandleCreated += (_, _) => Relayout();

            _content.Controls.Add(panel);
            _screenPanels[screen.Id] = panel;

            var item = CreateNavButton(screen.Title, screen.Id);
            item.Size = new Size(TextRenderer.MeasureText(screen.Title,
                new Font("Segoe UI", 9f, FontStyle.Bold)).Width + 24, 40);
            item.Margin = new Padding(0, 0, 3, 0);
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
        BlockTypes.Hero => RenderHeroBlock(block),
        BlockTypes.ServerList => RenderServerListBlock(block),
        BlockTypes.Checks => RenderChecksBlock(block),
        BlockTypes.Shop => RenderShopBlock(block),
        BlockTypes.Settings => RenderSettingsBlock(block),
        BlockTypes.Support => RenderSupportBlock(block),
        BlockTypes.News => RenderNewsBlock(block),
        BlockTypes.Text => RenderTextBlock(block),
        BlockTypes.Image => RenderImageBlock(block),
        BlockTypes.Button => RenderButtonBlock(block),
        BlockTypes.Spacer => new BackdropSurface(_root),
        _ => null
    };

    // ---------- блок «шапка» ----------

    private Control RenderHeaderBlock(BlockInfo block)
    {
        var panel = new BackdropSurface(_root) { Name = "headerBlock" };
        panel.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Ui.Alpha(Line, 120));
            e.Graphics.DrawLine(pen, 0, panel.Height - 1, panel.Width, panel.Height - 1);
        };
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
        _headerTitle = title;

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
        _headerSub = subtitle;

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
            var tile = new Rectangle(bx, 12, w - 8, size.Height - 24);

            using (var path = Ui.Round(tile, 10))
            using (var card = new SolidBrush(Color.FromArgb(150, Card)))
            {
                g.FillPath(card, path);
            }

            using (var path = Ui.Round(tile, 10))
            using (var pen = new Pen(Ui.Alpha(Line, 160)))
            {
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, parts[i], f, tile, Txt2,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            x -= w;
        }
    }

    // ---------- блок «список серверов» ----------

    private Control RenderServerListBlock(BlockInfo block)
    {
        var panel = new BackdropSurface(_root);

        _serversCount = new Label
        {
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _serversCount.SetBounds(0, 0, 400, 20);
        _serversCount.Text = "СЕРВЕРЫ ПРОЕКТА";

        _rows = new SurfaceFlow(_root);
        _rowsHost = new ScrollHost { Backdrop = _root };
        _rowsHost.Host(_rows);
        _rowsHost.Resize += (_, _) => LayoutRows();
        _rowsHost.SetBounds(0, 30, panel.Width, Math.Max(50, panel.Height - 30));

        panel.Controls.Add(_serversCount);
        panel.Controls.Add(_rowsHost);

        panel.Resize += (_, _) =>
        {
            _rowsHost.SetBounds(0, 30, panel.Width, Math.Max(50, panel.Height - 30));
            LayoutRows();
        };

        return panel;
    }

    // ---------- блок «проверки/обновление файлов» ----------

    private Control RenderChecksBlock(BlockInfo block)
    {
        var panel = new BackdropSurface(_root);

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

        _fileRows = new SurfaceFlow(_root);
        _filesHost = new ScrollHost { Backdrop = _root };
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
        var panel = new BackdropSurface(_root);

        _shopRows = new SurfaceFlow(_root);
        _shopHost = new ScrollHost { Backdrop = _root };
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
        var panel = new BackdropSurface(_root) { AutoScroll = true };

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
        var panel = new BackdropSurface(_root);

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
        var panel = new BackdropSurface(_root);

        var head = new Label
        {
            Text = block.Props.GetValueOrDefault("title", "НОВОСТИ ПРОЕКТА"),
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        head.SetBounds(0, 0, 400, 20);

        var rows = new SurfaceFlow(_root)
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = false
        };

        var host = new ScrollHost { Backdrop = _root };
        host.Host(rows);
        host.Resize += (_, _) => LayoutNews(rows, host);
        host.SetBounds(0, 30, panel.Width, Math.Max(60, panel.Height - 30));

        panel.Controls.Add(head);
        panel.Controls.Add(host);

        panel.Resize += (_, _) =>
        {
            host.SetBounds(0, 30, panel.Width, Math.Max(60, panel.Height - 30));
            LayoutNews(rows, host);
        };

        _newsRows = rows;
        _newsHost = host;
        RenderNews();
        return panel;
    }

    /// <summary>Пересобирает ленту новостей из конфига.</summary>
    private void RenderNews()
    {
        if (_newsRows is null)
        {
            return;
        }

        _newsRows.Controls.Clear();

        var items = _config?.NewsItems ?? [];
        if (items.Count == 0)
        {
            // Совместимость: старое текстовое поле новостей.
            var legacy = ToPlainText(_config?.News ?? "");
            _newsRows.Controls.Add(new Label
            {
                Text = string.IsNullOrWhiteSpace(legacy)
                    ? "Новостей пока нет."
                    : legacy,
                ForeColor = Txt2,
                BackColor = Color.Transparent,
                AutoSize = false,
                Width = 800,
                Height = 200,
                Font = new Font("Segoe UI", 10f),
                Margin = new Padding(0, 0, 0, 12)
            });
            LayoutNews(_newsRows, _newsHost);
            return;
        }

        foreach (var item in items)
        {
            _newsRows.Controls.Add(BuildNewsCard(item));
        }

        LayoutNews(_newsRows, _newsHost);
    }

    private Control BuildNewsCard(NewsItem item)
    {
        var card = new GlassPanel(_root)
        {
            Radius = 14,
            Fill = Color.FromArgb(190, 16, 20, 27),
            Border = Ui.Alpha(Line, 200),
            Height = 132,
            Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(20)
        };

        var title = new Label
        {
            AutoSize = false,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            Text = item.Title
        };
        title.SetBounds(20, 18, card.Width - 40, 26);

        var meta = new Label
        {
            AutoSize = false,
            ForeColor = _accent,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Text = string.Join("   ·   ", new[] { item.Tag, item.Date }
                .Where(s => !string.IsNullOrWhiteSpace(s)))
        };
        meta.SetBounds(20, 45, card.Width - 40, 16);
        _newsMetaLabels.Add((meta, item));

        var body = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5f),
            Text = ToPlainText(item.Text)
        };
        body.SetBounds(20, 66, card.Width - 40, 50);

        card.Controls.Add(title);
        card.Controls.Add(meta);
        card.Controls.Add(body);

        void Place()
        {
            title.Width = card.Width - 40;
            meta.Width = card.Width - 40;
            body.Width = card.Width - 40;
        }

        card.Resize += (_, _) => Place();

        // Закреплённую новость отмечаем акцентной рамкой.
        if (item.Pinned)
        {
            card.Border = Ui.Alpha(_accent, 120);
            card.GlowStrength = 30;
            card.GlowColor = _accent;
        }

        return card;
    }

    private void LayoutNews(SurfaceFlow? rows, ScrollHost? host)
    {
        if (rows is null || host is null)
        {
            return;
        }

        var width = Math.Max(320, host.ClientSize.Width - host.Padding.Right);
        var y = 0;

        foreach (Control card in rows.Controls)
        {
            card.Width = width;
            card.Location = new Point(0, y);
            y += card.Height + card.Margin.Bottom;
        }

        rows.Height = y + 8;
        rows.Width = width;
        host.Refresh();
    }

    // ---------- блок «hero»: главная карточка выбранного сервера ----------

    private Control RenderHeroBlock(BlockInfo block)
    {
        var card = new GlassPanel(_root)
        {
            Radius = 18,
            Fill = Color.FromArgb(220, 14, 18, 24),
            Border = Ui.Alpha(_accent, 90),
            GlowStrength = 40,
            GlowColor = _accent,
            Padding = new Padding(28)
        };

        // Водяной знак карты и метрики — прямо на карточке, без дочерних
        // контролов: прозрачные дети на кастомной панели дают чёрные плашки.
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;

            if (_selected is not null)
            {
                using var font = new Font("Segoe UI", 92f, FontStyle.Bold);
                var text = MapLabel(_selected.Map).ToUpperInvariant();
                using var brush = new SolidBrush(Color.FromArgb(13, Txt));
                var size = g.MeasureString(text, font);
                g.DrawString(text, font, brush, card.Width - size.Width - 12, card.Height - size.Height + 22);
            }

            PaintHeroMetrics(g);
        };

        _heroKicker = new Label
        {
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Text = "●  ВЫБРАННЫЙ СЕРВЕР",
            Name = "heroKicker"
        };
        _heroKicker.SetBounds(28, 22, 400, 18);

        _heroTitle = new Label
        {
            AutoSize = false,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 30f, FontStyle.Bold),
            Text = "Выберите сервер",
            Name = "heroTitle"
        };
        _heroTitle.SetBounds(26, 42, 560, 48);

        _heroSub = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 10f),
            Text = "Список серверов — ниже.",
            Name = "heroSub"
        };
        _heroSub.SetBounds(28, 92, 620, 20);

        // Метрики рисуются прямо на карточке (см. PaintHeroMetrics).

        _heroPlay = new GlowButton
        {
            Text = "▶   ИГРАТЬ",
            Font = new Font("Segoe UI", 14f, FontStyle.Bold),
            Radius = 16,
            GlowStrength = 65,
            Pad = 18,
            Name = "heroPlay"
        };
        _heroPlay.Accent = _accent;
        _heroPlay.Click += async (_, _) => await PlayAsync();
        _heroPlay.SetAnimated(true);

        card.Controls.Add(_heroKicker);
        card.Controls.Add(_heroTitle);
        card.Controls.Add(_heroSub);
        card.Controls.Add(_heroPlay);

        void Place()
        {
            _heroPlay.SetBounds(card.Width - 254, 48, 224, 100);
            _heroTitle.Width = Math.Max(200, card.Width - 300);
            _heroSub.Width = Math.Max(200, card.Width - 300);
        }

        card.Resize += (_, _) => Place();
        card.HandleCreated += (_, _) => Place();

        _heroCard = card;
        UpdateHero();
        return card;
    }

    private void PaintHeroMetrics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var server = _selected;
        var entries = new (string Label, string Value)[]
        {
            ("КАРТА", server is null ? "—" : MapLabel(server.Map)),
            ("МОДЫ", server is null ? "—" : server.Mods.Count.ToString()),
            ("АДРЕС", server is null ? "—" : $"{server.Connect}"),
            ("ПОРТ", server is null ? "—" : server.Port.ToString())
        };

        using var labelFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        using var valueFont = new Font("Segoe UI", 13f, FontStyle.Bold);
        var x = 28;
        const int y = 122;

        foreach (var (label, value) in entries)
        {
            TextRenderer.DrawText(g, label, labelFont, new Rectangle(x, y, 180, 14), Txt3,
                TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x, y + 16, 220, 24), Txt,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            x += 150;
        }
    }

    /// <summary>Обновляет hero-карточку по выбранному серверу.</summary>
    private void UpdateHero()
    {
        if (_heroCard is null || _heroTitle is null || _heroSub is null)
        {
            return;
        }

        var server = _selected;
        if (server is null)
        {
            _heroTitle.Text = "Выберите сервер";
            _heroSub.Text = "Список серверов — ниже.";
            _heroPlay.Enabled = false;
            _heroCard?.Invalidate();
            return;
        }

        _heroTitle.Text = server.Name;
        _heroSub.Text = string.IsNullOrWhiteSpace(server.Description)
            ? $"{MapLabel(server.Map)} · {server.Connect}:{server.Port} · модов: {server.Mods.Count}"
            : server.Description;
        _heroPlay.Enabled = true;
        _heroCard?.Invalidate();

        if (_heroKicker is not null)
        {
            _heroKicker.ForeColor = ParseColor(server.Color, _accent);
        }

        if (_heroCard is GlassPanel glass)
        {
            glass.Border = Ui.Alpha(ParseColor(server.Color, _accent), 110);
            glass.GlowColor = ParseColor(server.Color, _accent);
            glass.Invalidate();
        }

        _heroPlay.Accent = ParseColor(server.Color, _accent);
    }

    // ---------- простые блоки ----------
    private Control RenderTextBlock(BlockInfo block)
    {
        var label = new Label
        {
            Text = block.Props.GetValueOrDefault("text", ""),
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", float.TryParse(block.Props.GetValueOrDefault("size", "9.5"), out var s) ? s : 9.5f)
        };

        var panel = new BackdropSurface(_root) { Padding = new Padding(4) };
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

        var panel = new BackdropSurface(_root);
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

        var panel = new BackdropSurface(_root) { Padding = new Padding(2) };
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
            button.ForeColor = active ? _accent : Txt2;
            button.BorderColor = active ? Ui.Alpha(_accent, 150) : Color.Transparent;
            button.Invalidate();
        }
    }

    private bool _statusOk = true;

    /// <summary>Обновляет бейдж состояния в верхней полосе.</summary>
    private void SetStatus(string text, bool ok)
    {
        if (_statusBadge is null)
        {
            return;
        }

        _statusOk = ok;
        _statusBadge.Text = text;
        _statusBadge.Ok = ok;
        _statusBadge.Invalidate();

        // Пересчитываем ширину бейджа под новый текст и сдвигаем вкладки.
        _topbar?.PerformLayout();
        PlaceTopbar();
    }

    /// <summary>Раскладывает элементы верхней полосы (вызывается при ресайзе и смене текста).</summary>
    private void PlaceTopbar()
    {
        if (_topbar is null || _tabs is null)
        {
            return;
        }

        var close = _topbar.Controls.OfType<FlatButton>().FirstOrDefault(b => b.Text == "✕");
        var min = _topbar.Controls.OfType<FlatButton>().FirstOrDefault(b => b.Text == "—");

        close?.SetBounds(_topbar.ClientSize.Width - 46, 0, 46, 64);
        min?.SetBounds(_topbar.ClientSize.Width - 92, 0, 46, 64);

        var badgeText = _statusBadge.Text ?? "";
        var badgeWidth = TextRenderer.MeasureText(badgeText, _statusBadge.Font).Width + 44;
        badgeWidth = Math.Max(140, Math.Min(320, badgeWidth));
        _statusBadge.SetBounds(_topbar.ClientSize.Width - 108 - badgeWidth, 16, badgeWidth, 32);

        var tabsLeft = 250;
        var tabsRight = _topbar.ClientSize.Width - 108 - badgeWidth - 12;
        var tabsWidth = Math.Max(120, tabsRight - tabsLeft);
        _tabs.SetBounds(tabsLeft, 12, tabsWidth, 40);

        // Если вкладки не влезают, слегка ужимаем их: уменьшаем внутренние
        // отступы и шрифт, чтобы все пункты меню остались видимыми.
        var total = _nav.Sum(nav => nav.Button.Width + nav.Button.Margin.Horizontal);
        if (total > tabsWidth)
        {
            foreach (var (button, _) in _nav)
            {
                button.TextPadding = 4;
                button.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                button.Width = Math.Max(56, TextRenderer.MeasureText(button.Text,
                    button.Font).Width + 16);
            }
        }
    }

    private void ApplyAccent(Color accent)
    {
        _accent = accent;
        _root.Accent = accent;
        _projectSub.ForeColor = accent;
        _logoText.Invalidate();
        _statusBadge.Invalidate();
        _root.InvalidateBackdrop();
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

        _settingsPlayerName = _settings.PlayerName.Length > 0 ? _settings.PlayerName : "Игрок";
        var steam = SteamLocator.Locate(_settings.SteamPath);        if (steam is null || steam.Error is not null)
        {
            SetStatus("Steam/DayZ не найдены", false);
            if (_gamePath is not null)
            {
                _gamePath.Text = "⚠ " + (steam?.Error ?? "Steam/DayZ не найдены.");
            }
        }
        else
        {
            _gameExe = SteamLocator.FindGameExe(steam.DayZDirectory) ?? "";
            _workshopRoot = steam.WorkshopDayZ;
            SetStatus(_gameExe.Length > 0
                ? $"DayZ найден · v{typeof(MainForm).Assembly.GetName().Version?.ToString(3)}"
                : "DayZ_x64.exe не найден", _gameExe.Length > 0);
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
            await RefreshLiveNewsAsync();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_settings.ConfigSource))
        {
            await LoadConfigAsync();
        }

        await RefreshLiveNewsAsync();
    }

    /// <summary>
    /// Подтягивает новости и оформление с панели онлайн и обновляет интерфейс.
    /// Правки в панели видны игрокам без пересборки exe.
    /// </summary>
    private async Task RefreshLiveNewsAsync()
    {
        var url = _config?.NewsUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (!await ConfigLoader.RefreshLiveAsync(url))
        {
            return;
        }

        // Применяем оформление, если оно пришло с панели.
        if (!string.IsNullOrWhiteSpace(ConfigLoader.LiveAccent))
        {
            ApplyAccent(ParseColor(ConfigLoader.LiveAccent, _accent));
        }

        if (ConfigLoader.LiveShowSubtitle is not null || !string.IsNullOrWhiteSpace(ConfigLoader.LiveTitle))
        {
            _projectTitle.Text = string.IsNullOrWhiteSpace(ConfigLoader.LiveTitle)
                ? _projectTitle.Text
                : ConfigLoader.LiveTitle!;

            _projectSub.Text = ConfigLoader.LiveDescription ?? _projectSub.Text;
            _projectSub.Visible = ConfigLoader.LiveShowSubtitle == true &&
                                  !string.IsNullOrWhiteSpace(_projectSub.Text);
            UpdateHeaderTexts();
        }

        if (!string.IsNullOrWhiteSpace(ConfigLoader.LiveBackground))
        {
            TryLoadImage(ConfigLoader.LiveBackground!, "bg-live.img",
                image => { _background = image; _root.InvalidateBackdrop(); });
        }

        if (_config is not null && ConfigLoader.LiveNews is not null)
        {
            _config.NewsItems = [.. ConfigLoader.LiveNews];
            RenderNews();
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
        _projectSub.Text = config.Description;
        _projectSub.Visible = config.ShowSubtitle && !string.IsNullOrWhiteSpace(config.Description);
        ApplyAccent(ParseColor(config.Ui.Accent, _accent));

        if (!string.IsNullOrWhiteSpace(config.Ui.Logo))
        {
            TryLoadImage(config.Ui.Logo, "logo.img", image =>
            {
                _logo.Image = image;
                _logo.Visible = true;
                _logoText.Visible = false;
            });
        }

        if (!string.IsNullOrWhiteSpace(config.Ui.Background))
        {
            TryLoadImage(config.Ui.Background, "bg.img", image => { _background = image; _root.InvalidateBackdrop(); });
        }

        if (_playerName is not null && _playerName.Text.Length == 0 && config.Ui.DefaultName.Length > 0)
        {
            _playerName.Text = config.Ui.DefaultName;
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

        // Лента новостей (если на экране есть блок «Новости»).
        RenderNews();

        RenderServers();
        SelectServer(config.Servers.FirstOrDefault(s => s.Id == _settings.LastServerId) ?? config.Servers.FirstOrDefault());
        RenderShop(config);
    }

    private void UpdateHeaderTexts()
    {
        _statVersion.Text = "версия: " + (typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "—");

        var title = _config is null || string.IsNullOrWhiteSpace(_config.Title) ? "DayZ Pulse" : _config.Title;
        var sub = _config is null || string.IsNullOrWhiteSpace(_config.Description)
            ? "лаунчер сообщества"
            : _config.Description;

        // Блок «шапка» встречается на каждом экране — обновляем все.
        foreach (var panel in _screenPanels.Values)
        {
            foreach (var control in panel.Controls.Find("headerTitle", true))
            {
                if (control is Label label)
                {
                    label.Text = title;
                }
            }

            foreach (var control in panel.Controls.Find("headerSub", true))
            {
                if (control is Label label)
                {
                    label.Text = sub;
                }
            }
        }

        if (_selected is not null)
        {
            _statServer.Text = "сервер: " + _selected.Name;
            _statMap.Text = "карта: " + MapLabel(_selected.Map);
        }
    }

    // ================================================================== серверы

    private void RenderServers()
    {
        if (_rows is null)
        {
            return;
        }

        _rows.Controls.Clear();

        var servers = _config?.Servers ?? [];
        var filtered = servers.ToList();

        if (_serversCount is not null)
        {
            _serversCount.Text = "СЕРВЕРЫ ПРОЕКТА";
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
        var card = new Panel
        {
            Width = 340,
            Height = 172,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 16, 16),
            Tag = server,
            Cursor = Cursors.Hand
        };

        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var selected = ReferenceEquals(server, _selected);
            var color = ParseColor(server.Color, _accent);
            var rect = new Rectangle(0, 0, card.Width - 1, card.Height - 1);

            // Стеклянный фон с лёгким градиентом от цвета сервера.
            using (var path = RoundedPath(rect, 16))
            using (var brush = new LinearGradientBrush(rect,
                Ui.Alpha(color, selected ? 58 : 34), Color.FromArgb(20, Color.White),
                LinearGradientMode.Vertical))
            {
                g.FillPath(brush, path);
            }

            using (var path = RoundedPath(rect, 16))
            using (var pen = new Pen(selected ? Ui.Alpha(color, 220) : Ui.Alpha(Line, 220), selected ? 1.6f : 1f))
            {
                g.DrawPath(pen, path);
            }

            // Точка-статус в правом верхнем углу.
            using (var dot = new SolidBrush(color))
            {
                g.FillEllipse(dot, card.Width - 30, 20, 10, 10);
            }

            using (var glow = new SolidBrush(Ui.Alpha(color, 70)))
            {
                g.FillEllipse(glow, card.Width - 34, 16, 18, 18);
            }

            // Название и карта.
            using (var nameFont = new Font("Segoe UI", 15f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, server.Name, nameFont, new Rectangle(22, 22, card.Width - 60, 26), Txt,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            using (var mapFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, MapLabel(server.Map).ToUpperInvariant(), mapFont,
                    new Rectangle(22, 50, card.Width - 44, 16), Txt3, TextFormatFlags.NoPrefix);
            }

            // Низ: крупная «цифра» (моды) слева, адрес справа.
            using (var bigFont = new Font("Segoe UI", 22f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, server.Mods.Count.ToString(), bigFont,
                    new Rectangle(22, card.Height - 62, 80, 34), Txt, TextFormatFlags.NoPrefix);
            }

            using (var smallFont = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, server.Mods.Count == 1 ? "МОД" : "МОДОВ", smallFont,
                    new Rectangle(22, card.Height - 28, 120, 14), Txt3, TextFormatFlags.NoPrefix);
            }

            using (var addrFont = new Font("Segoe UI", 8.5f))
            {
                var addr = $"{server.Connect}:{server.Port}";
                TextRenderer.DrawText(g, addr, addrFont, new Rectangle(120, card.Height - 40, card.Width - 140, 20),
                    Txt2, TextFormatFlags.Right | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        };

        card.Click += (_, _) => SelectServer(server);

        return card;
    }

    private void LayoutRows()
    {
        if (_rows is null || _rowsHost is null)
        {
            return;
        }

        var available = Math.Max(300, _rowsHost.ClientSize.Width - _rowsHost.Padding.Right);
        var cards = _rows.Controls.OfType<Control>().ToList();

        if (cards.Count == 0)
        {
            return;
        }

        // Сетка: сколько карточек фиксированной ширины влезает в ряд.
        const int cardW = 340;
        const int gap = 16;
        var columns = Math.Max(1, (available + gap) / (cardW + gap));
        var x = 0;
        var y = 0;
        var rowHeight = 0;

        foreach (var card in cards)
        {
            card.Width = cardW;
            if (x > 0 && x + cardW > available)
            {
                x = 0;
                y += rowHeight + gap;
                rowHeight = 0;
            }

            card.Location = new Point(x, y);
            x += cardW + gap;
            rowHeight = Math.Max(rowHeight, card.Height);
        }

        _rows.Height = y + rowHeight + 8;
        _rows.Width = available;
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
        UpdateHero();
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
            TextAlign = ContentAlignment.MiddleCenter,
            TextPadding = 6,
            ForeColor = Txt2,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Radius = 10,
            HoverBack = Color.FromArgb(26, 255, 255, 255),
            SelectedBack = Ui.Alpha(_accent, 34),
            BorderColor = Color.Transparent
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

    /// <summary>
    /// Бейдж состояния в верхней полосе: точка + текст на стеклянной пилюле.
    /// Отдельный класс, потому что у <see cref="Label"/> текст рисуется поверх
    /// нашей отрисовки и двоится.
    /// </summary>
    private sealed class StatusBadge : Control
    {
        public StatusBadge(AuroraBackdrop? backdrop)
        {
            Backdrop = backdrop;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);

            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            backdrop?.RegisterSurface(this);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public AuroraBackdrop? Backdrop { get; set; }

        /// <summary>Успешное состояние (зелёная точка) или предупреждение.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Ok { get; set; } = true;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);

            using (var path = Ui.Round(rect, Height / 2))
            using (var brush = new SolidBrush(Color.FromArgb(120, Card)))
            {
                g.FillPath(brush, path);
            }

            using (var path = Ui.Round(rect, Height / 2))
            using (var pen = new Pen(Ui.Alpha(Line, 200)))
            {
                g.DrawPath(pen, path);
            }

            using var dot = new SolidBrush(Ok ? Color.FromArgb(127, 227, 154) : Color.FromArgb(233, 196, 106));
            g.FillEllipse(dot, 14, Height / 2 - 3, 7, 7);
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(28, 0, Width - 36, Height), Txt2,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}
