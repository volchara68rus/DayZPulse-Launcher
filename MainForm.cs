using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using DayZPulseLauncher.Controls;
using DayZPulseLauncher.Models;
using DayZPulseLauncher.Services;

namespace DayZPulseLauncher;

/// <summary>
/// Главное окно лаунчера: атмосферный фон, боковое меню, вкладки и крупные
/// карточки серверов с кнопкой «Играть». Панель DayZ Pulse — редактор
/// launcher.json, который это окно читает (в том числе вшитый в exe).
/// </summary>
public sealed class MainForm : Form
{
    // -------------------------------------------------------------- палитра

    private static readonly Color Bg = Color.FromArgb(8, 10, 13);
    private static readonly Color Card = Color.FromArgb(15, 18, 23);
    private static readonly Color Card2 = Color.FromArgb(21, 25, 31);
    private static readonly Color Line = Color.FromArgb(38, 44, 53);
    private static readonly Color Txt = Color.FromArgb(233, 238, 244);
    private static readonly Color Txt2 = Color.FromArgb(150, 162, 176);
    private static readonly Color Txt3 = Color.FromArgb(104, 116, 132);

    private Color _accent = Color.FromArgb(224, 53, 43);

    // -------------------------------------------------------------- элементы

    private BackdropPanel _root = null!;
    private readonly Panel _sidebar = new();
    private readonly Panel _body = new();
    private readonly Panel _tabs = new();
    private readonly Panel _content = new();
    private readonly Panel _serversView = new();
    private readonly Panel _modsView = new();
    private readonly Panel _infoView = new();
    private readonly Panel _settingsView = new();
    private readonly FlowLayoutPanel _cards = new();

    private readonly PictureBox _logo = new();
    private readonly Label _projectTitle = new();
    private readonly Label _projectSub = new();

    private readonly Panel _modsHead = new();
    private readonly ListView _mods = new();
    private readonly FlatButton _subscribe = new();

    private readonly Label _infoNews = new();
    private readonly LinkLabel _website = new();
    private readonly LinkLabel _community = new();

    private readonly TextBox _playerName = new();
    private readonly CheckBox _accept = new();
    private readonly TextBox _configUrl = new();
    private readonly FlatButton _loadConfig = new();
    private readonly Label _gamePath = new();

    private readonly Label _status = new();
    private readonly Label _version = new();

    private readonly List<(FlatButton Button, string View)> _nav = [];
    private readonly List<(FlatButton Button, string View)> _tabButtons = [];
    private ScrollHost _cardsHost = null!;

    // -------------------------------------------------------------- состояние

    private LauncherConfig? _config;
    private ServerEntry? _selected;
    private LocalSettings _settings = new();
    private string _workshopRoot = "";
    private string _gameExe = "";
    private Image? _background;
    private string _currentView = "servers";

    public MainForm()
    {
        Text = "DayZ Pulse Launcher";

        // Своя рамка: системный заголовок убираем полностью — он и выдаёт
        // «обычный WinForms». Кнопки, перетаскивание и изменение размера
        // делаем сами (см. BuildTitleBar/WndProc).
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(1);

        Width = 1120;
        Height = 700;
        MinimumSize = new Size(920, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Txt;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;
        KeyPreview = true;

        BuildLayout();
        Shown += async (_, _) => await InitializeAsync();
    }

    /// <summary>
    /// Тёмная полоса заголовка, тень окна и скруглённые углы. Для безрамочного
    /// окна задаём класс с тенью и просим DWM скруглить углы.
    /// </summary>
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

            // DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2 (Windows 11).
            var round = 2;
            DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        }
        catch
        {
            // Оформление не критично: останется прямоугольное окно с тенью.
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

    /// <summary>Изменение размера безрамочного окна за края и углы.</summary>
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

    /// <summary>Тянет окно: вызывается по нажатию на свою полосу заголовка.</summary>
    private void DragWindow()
    {
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
    }

    // ================================================================== вёрстка

    private void BuildLayout()
    {
        _root = new BackdropPanel(() => _background) { Dock = DockStyle.Fill };
        Controls.Add(_root);

        // Тело списка серверов прокручивается своим тонким скроллбаром —
        // системный светлый не вписывается в тёмное оформление.
        _cardsHost = new ScrollHost();

        // Порядок добавления задаёт докинг (последний добавляется первым):
        // сначала содержимое (Fill), затем меню (Left), затем нижняя и верхняя
        // полосы — иначе меню и тело займут место под шапкой.
        BuildSidebar();
        BuildBody();
        _root.Controls.Add(_body);
        _root.Controls.Add(_sidebar);
        BuildStatusBar();
        BuildTitleBar();
    }

    /// <summary>
    /// Своя полоса заголовка: название, перетаскивание окна и кнопки
    /// свернуть/закрыть. Заменяет системный заголовок Windows.
    /// </summary>
    private void BuildTitleBar()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Color.Transparent };

        // Всё, кроме кнопок, тянет окно.
        bar.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        var title = new Label
        {
            Text = "DayZ Pulse Launcher",
            AutoSize = true,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9f)
        };
        title.Location = new Point(14, 12);
        title.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };
        bar.Controls.Add(title);

        var close = WindowButton("✕");
        close.Click += (_, _) => Close();

        var min = WindowButton("—");
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;

        close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        min.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        close.SetBounds(ClientSize.Width - 46, 0, 46, 40);
        min.SetBounds(ClientSize.Width - 92, 0, 46, 40);

        bar.Controls.Add(close);
        bar.Controls.Add(min);

        bar.Resize += (_, _) =>
        {
            close.SetBounds(bar.ClientSize.Width - 46, 0, 46, 40);
            min.SetBounds(bar.ClientSize.Width - 92, 0, 46, 40);
        };

        // Полосу держим поверх остальных (докится первой).
        _root.Controls.Add(bar);
    }

    /// <summary>Кнопка окна (свернуть/закрыть) — плоская, с подсветкой.</summary>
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
        _sidebar.BackColor = Color.Transparent;
        _sidebar.Padding = new Padding(0, 0, 0, 0);

        // Шапка: логотип и название проекта.
        var head = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Color.Transparent };

        _logo.SizeMode = PictureBoxSizeMode.Zoom;
        _logo.BackColor = Color.Transparent;
        _logo.SetBounds(20, 24, 46, 46);
        _logo.Visible = false;

        _projectTitle.AutoSize = false;
        _projectTitle.ForeColor = Txt;
        _projectTitle.BackColor = Color.Transparent;
        _projectTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        _projectTitle.SetBounds(20, 28, 200, 24);

        _projectSub.AutoSize = false;
        _projectSub.ForeColor = Txt3;
        _projectSub.BackColor = Color.Transparent;
        _projectSub.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
        _projectSub.SetBounds(20, 52, 200, 18);

        head.Controls.Add(_logo);
        head.Controls.Add(_projectTitle);
        head.Controls.Add(_projectSub);

        // Пункты меню — заполняют остаток под шапкой.
        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(14, 18, 14, 0)
        };

        var items = new (string View, string Text, string Icon)[]
        {
            ("servers", "Серверы", "▤"),
            ("mods", "Моды", "⧉"),
            ("info", "Инфо", "☰"),
            ("settings", "Настройки", "⚙")
        };

        foreach (var (view, text, icon) in items)
        {
            var item = CreateNavButton($"{icon}   {text}", view);
            item.Size = new Size(204, 42);
            item.Margin = new Padding(0, 0, 0, 6);
            nav.Controls.Add(item);
            _nav.Add((item, view));
        }

        // Сначала Fill, затем Top: так шапка занимает полосу сверху,
        // а меню — остаток, и они не перекрываются.
        _sidebar.Controls.Add(nav);
        _sidebar.Controls.Add(head);
    }

    private void BuildBody()
    {
        _body.Dock = DockStyle.Fill;
        _body.BackColor = Color.Transparent;
        _body.Padding = new Padding(8, 16, 22, 8);

        // Вкладки сверху (как в референсе).
        _tabs.Dock = DockStyle.Top;
        _tabs.Height = 46;
        _tabs.BackColor = Color.Transparent;

        var tabs = new (string View, string Text)[]
        {
            ("servers", "СЕРВЕРА"),
            ("mods", "МОДЫ"),
            ("info", "ИНФО"),
            ("settings", "НАСТРОЙКИ")
        };

        var x = 4;
        foreach (var (view, text) in tabs)
        {
            var tab = CreateTabButton(text, view);
            var width = TextRenderer.MeasureText(text, tab.Font).Width + 34;
            tab.SetBounds(x, 8, width, 32);
            _tabs.Controls.Add(tab);
            _tabButtons.Add((tab, view));
            x += width + 6;
        }

        _body.Controls.Add(_tabs);

        _content.Dock = DockStyle.Fill;
        _content.BackColor = Color.Transparent;
        _body.Controls.Add(_content);
        _content.BringToFront();

        BuildServersView();
        BuildModsView();
        BuildInfoView();
        BuildSettingsView();

        ShowView("servers");
    }

    private void BuildServersView()
    {
        _serversView.Dock = DockStyle.Fill;
        _serversView.BackColor = Color.Transparent;
        _serversView.Padding = new Padding(0, 8, 0, 0);

        // Список серверов расставляется вручную (см. LayoutCards): FlowLayoutPanel
        // с переносом внутри контейнера прокрутки считает высоту ненадёжно.
        _cards.BackColor = Color.Transparent;

        _cardsHost.Dock = DockStyle.Fill;
        _cardsHost.Host(_cards);
        _cardsHost.Resize += (_, _) => LayoutCards();
        _serversView.Controls.Add(_cardsHost);

        _content.Controls.Add(_serversView);
    }

    /// <summary>
    /// Раскладка карточек серверов сеткой с переносом по ширине. Высота панели
    /// подгоняется под содержимое — по ней работает прокрутка.
    /// </summary>
    private void LayoutCards()
    {
        const int gap = 18;
        var available = Math.Max(200, _cardsHost.ClientSize.Width - _cardsHost.Padding.Right);

        var x = 0;
        var y = 0;
        var rowHeight = 0;

        foreach (Control card in _cards.Controls)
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

        _cards.Height = y + rowHeight + gap;
        _cards.Width = available;
        _cardsHost.Refresh();
    }

    private void BuildModsView()
    {
        _modsView.Dock = DockStyle.Fill;

        // Плотный тёмный фон: иначе сквозь список просвечивает картинка фона
        // и появляются светлые полосы между строками.
        _modsView.BackColor = Card;
        _modsView.Padding = new Padding(4, 10, 4, 10);

        _modsHead.Dock = DockStyle.Top;
        _modsHead.Height = 48;
        _modsHead.BackColor = Card;

        var caption = new Label
        {
            Text = "Клиентские моды",
            AutoSize = true,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Location = new Point(6, 6)
        };
        _modsHead.Controls.Add(caption);

        _subscribe.Text = "Подписаться на отсутствующие";
        _subscribe.BackColor = Card2;
        _subscribe.ForeColor = Txt;
        _subscribe.BorderColor = Line;
        _subscribe.Radius = 8;
        _subscribe.HoverBack = Color.FromArgb(30, 255, 255, 255);
        _subscribe.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _subscribe.Click += (_, _) => OpenMissingInSteam();

        _mods.View = View.Details;
        _mods.FullRowSelect = true;
        _mods.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        _mods.BorderStyle = BorderStyle.None;
        _mods.Columns.Add("Мод", 360);
        _mods.Columns.Add("ID", 130);
        _mods.Columns.Add("Состояние", 170);
        _mods.BackColor = Card;
        _mods.ForeColor = Txt;
        _mods.Font = new Font("Segoe UI", 9.5f);
        _mods.Dock = DockStyle.Fill;

        // Рисуем список сами: системная отрисовка ListView светлая и выдаёт
        // «родной» WinForms даже в тёмной теме.
        _mods.OwnerDraw = true;
        _mods.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(Card2);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var line = new Pen(Line);
            e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(line, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
            TextRenderer.DrawText(e.Graphics, e.Header!.Text, _mods.Font, e.Bounds,
                Txt3, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        };

        _mods.DrawItem += (_, e) =>
        {
            // Полная отрисовка строки: колонку рисуем все в DrawSubItem.
            e.DrawDefault = false;
        };

        _mods.DrawSubItem += (_, e) =>
        {
            // Фон строки всегда тёмный: список информационный, выделение не
            // используем (иначе ListView сам добавляет светлую подсветку).
            using (var bg = new SolidBrush(Card))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            var color = e.SubItem!.ForeColor == Color.Empty ? Txt : e.SubItem.ForeColor;
            var mono = e.ColumnIndex == 1;
            var font = mono ? new Font("Consolas", 9.5f) : _mods.Font;

            TextRenderer.DrawText(e.Graphics, e.SubItem!.Text, font, e.Bounds,
                color, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);

            if (mono)
            {
                font.Dispose();
            }
        };

        _modsView.Controls.Add(_mods);
        _modsView.Controls.Add(_modsHead);

        _modsHead.Resize += (_, _) => _subscribe.SetBounds(_modsHead.ClientSize.Width - 232, 8, 226, 34);
        _modsHead.Controls.Add(_subscribe);

        _content.Controls.Add(_modsView);
    }

    private void BuildInfoView()
    {
        _infoView.Dock = DockStyle.Fill;
        _infoView.BackColor = Card;
        _infoView.Padding = new Padding(4, 10, 4, 10);

        var caption = new Label
        {
            Text = "Новости",
            Dock = DockStyle.Top,
            Height = 34,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Padding = new Padding(6, 0, 0, 0)
        };

        // Ссылки — отдельной строкой под заголовком: так они всегда видны.
        var links = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = Color.Transparent,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(6, 4, 0, 0)
        };

        _website.Text = "Сайт";
        _website.LinkColor = Color.FromArgb(140, 190, 255);
        _website.ActiveLinkColor = _accent;
        _website.AutoSize = true;
        _website.LinkClicked += (_, _) => OpenUrl(_config?.Links.Website);

        _community.Text = "Сообщество";
        _community.LinkColor = Color.FromArgb(140, 190, 255);
        _community.ActiveLinkColor = _accent;
        _community.AutoSize = true;
        _community.Margin = new Padding(24, 0, 0, 0);
        _community.LinkClicked += (_, _) => OpenUrl(_config?.Links.Community);

        links.Controls.Add(_website);
        links.Controls.Add(_community);

        _infoNews.AutoSize = false;
        _infoNews.Dock = DockStyle.Fill;
        _infoNews.ForeColor = Txt2;
        _infoNews.BackColor = Color.Transparent;
        _infoNews.Padding = new Padding(6, 6, 0, 0);

        _infoView.Controls.Add(_infoNews);
        _infoView.Controls.Add(links);
        _infoView.Controls.Add(caption);

        _content.Controls.Add(_infoView);
    }

    private void BuildSettingsView()
    {
        _settingsView.Dock = DockStyle.Fill;
        _settingsView.BackColor = Card;
        _settingsView.Padding = new Padding(4, 10, 4, 4);
        _settingsView.AutoScroll = true;

        var caption = new Label
        {
            Text = "Настройки",
            AutoSize = true,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Location = new Point(6, 6)
        };
        _settingsView.Controls.Add(caption);

        var nameLabel = FieldLabel("Ник в игре", 6, 50);
        _playerName.BorderStyle = BorderStyle.FixedSingle;
        _playerName.BackColor = Card;
        _playerName.ForeColor = Txt;
        _playerName.MaxLength = 32;
        _playerName.SetBounds(6, 74, 300, 28);

        _accept.Text = "Согласен на клиентские проверки (процессы, система)";
        _accept.AutoSize = true;
        _accept.ForeColor = Txt2;
        _accept.BackColor = Color.Transparent;
        _accept.SetBounds(6, 112, 460, 24);

        var urlLabel = FieldLabel("Адрес launcher.json (сайт админа или путь к файлу)", 6, 158);
        _configUrl.BorderStyle = BorderStyle.FixedSingle;
        _configUrl.BackColor = Card;
        _configUrl.ForeColor = Txt;
        _configUrl.PlaceholderText = "https://ваш-сайт/launcher.json";
        _configUrl.SetBounds(6, 182, 520, 28);

        _loadConfig.Text = "Загрузить";
        _loadConfig.ForeColor = Txt;
        _loadConfig.BackColor = Card2;
        _loadConfig.BorderColor = Line;
        _loadConfig.Radius = 8;
        _loadConfig.HoverBack = Card2;
        _loadConfig.SetBounds(534, 182, 120, 28);
        _loadConfig.Click += async (_, _) => await LoadConfigAsync();

        _gamePath.AutoSize = false;
        _gamePath.ForeColor = Txt3;
        _gamePath.BackColor = Color.Transparent;
        _gamePath.SetBounds(6, 226, 660, 44);

        _settingsView.Controls.Add(nameLabel);
        _settingsView.Controls.Add(_playerName);
        _settingsView.Controls.Add(_accept);
        _settingsView.Controls.Add(urlLabel);
        _settingsView.Controls.Add(_configUrl);
        _settingsView.Controls.Add(_loadConfig);
        _settingsView.Controls.Add(_gamePath);

        _content.Controls.Add(_settingsView);
    }

    private void BuildStatusBar()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Color.Transparent };
        bar.Padding = new Padding(232, 6, 22, 6);

        _status.AutoSize = false;
        _status.ForeColor = Txt2;
        _status.BackColor = Color.Transparent;
        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.MiddleLeft;

        _version.AutoSize = false;
        _version.ForeColor = Txt3;
        _version.BackColor = Color.Transparent;
        _version.TextAlign = ContentAlignment.MiddleRight;
        _version.Text = "DayZ Pulse Launcher";
        _version.Dock = DockStyle.Right;
        _version.Width = 220;

        bar.Controls.Add(_status);
        bar.Controls.Add(_version);

        _root.Controls.Add(bar);
    }

    /// <summary>Подпись поля в настройках.</summary>
    private static Label FieldLabel(string text, int x, int y) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Txt3,
        BackColor = Color.Transparent,
        Location = new Point(x, y)
    };

    /// <summary>Пункт бокового меню.</summary>
    private FlatButton CreateNavButton(string text, string view)
    {
        var button = new FlatButton
        {
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            TextPadding = 16,
            ForeColor = Txt2,
            Font = new Font("Segoe UI", 10f),
            Radius = 8,
            HoverBack = Color.FromArgb(26, 255, 255, 255),
            SelectedBack = Blend(_accent, Bg, 0.78f)
        };

        button.Click += (_, _) => ShowView(view);
        return button;
    }

    /// <summary>Вкладка над содержимым.</summary>
    private FlatButton CreateTabButton(string text, string view)
    {
        var button = new FlatButton
        {
            Text = text,
            ForeColor = Txt3,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Radius = 6,
            HoverBack = Color.FromArgb(24, 255, 255, 255),
            SelectedBack = Blend(_accent, Bg, 0.7f)
        };

        button.Click += (_, _) => ShowView(view);
        return button;
    }

    // ================================================================== навигация

    private void ShowView(string view)
    {
        _currentView = view;

        _serversView.Visible = view == "servers";
        _modsView.Visible = view == "mods";
        _infoView.Visible = view == "info";
        _settingsView.Visible = view == "settings";

        // Панель карточек могла измениться по ширине, пока была скрыта.
        if (view == "servers")
        {
            LayoutCards();
        }

        foreach (var (button, name) in _nav)
        {
            var active = name == view;
            button.Selected = active;
            button.ForeColor = active ? Txt : Txt2;
        }

        foreach (var (button, name) in _tabButtons)
        {
            var active = name == view;
            button.Selected = active;
            button.ForeColor = active ? Txt : Txt3;
        }
    }

    private void ApplyAccent(Color accent)
    {
        _accent = accent;

        // Перерисовываем карточки и панели, где акцент используется.
        _cards.Invalidate(true);
        _tabs.Invalidate(true);
        _sidebar.Invalidate(true);
        ShowView(_currentView);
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

        _configUrl.Text = _settings.ConfigSource;
        _playerName.Text = _settings.PlayerName;
        _accept.Checked = _settings.ChecksAccepted;

        var steam = SteamLocator.Locate(_settings.SteamPath);
        if (steam is null || steam.Error is not null)
        {
            SetStatus("⚠ " + (steam?.Error ?? "Steam/DayZ не найдены. Укажите путь в настройках."));
        }
        else
        {
            _gameExe = SteamLocator.FindGameExe(steam.DayZDirectory) ?? "";
            _workshopRoot = steam.WorkshopDayZ;
            _gamePath.Text = _gameExe.Length > 0
                ? "DayZ: " + steam.DayZDirectory
                : "⚠ Не найден DayZ_x64.exe в " + steam.DayZDirectory;
        }

        // Вшитый в exe конфиг (пакет панели) — приоритетнее всего.
        var embedded = ConfigLoader.TryReadEmbedded();
        if (embedded is not null)
        {
            _config = embedded;
            ApplyConfig(embedded);
            SetStatus("Готово. Выберите сервер и нажмите «Играть».");
            return;
        }

        if (!string.IsNullOrWhiteSpace(_settings.ConfigSource))
        {
            await LoadConfigAsync();
        }
        else
        {
            SetStatus("Откройте «Настройки» и укажите адрес launcher.json.");
            ShowView("settings");
        }
    }

    private async Task LoadConfigAsync()
    {
        var source = _configUrl.Text.Trim();
        if (source.Length == 0)
        {
            SetStatus("Укажите адрес launcher.json.");
            return;
        }

        SetStatus("Загрузка конфига…");
        _loadConfig.Enabled = false;

        try
        {
            var (config, error) = await ConfigLoader.LoadAsync(source);

            if (config is null)
            {
                SetStatus("⚠ " + error);
                return;
            }

            _config = config;
            _settings.ConfigSource = source;
            ConfigLoader.SaveSettings(_settings);

            ApplyConfig(config);
            SetStatus(error ?? "Готово. Выберите сервер и нажмите «Играть».");
        }
        finally
        {
            _loadConfig.Enabled = true;
        }
    }

    private void ApplyConfig(LauncherConfig config)
    {
        _projectTitle.Text = config.Title;
        _projectSub.Text = string.IsNullOrWhiteSpace(config.Description) ? "ЛАУНЧЕР" : config.Description.ToUpperInvariant();
        ApplyAccent(ParseColor(config.Ui.Accent, _accent));

        if (!string.IsNullOrWhiteSpace(config.Ui.Logo))
        {
            TryLoadImage(config.Ui.Logo, "logo.img", image => { _logo.Image = image; _logo.Visible = true; _projectTitle.Left = 76; _projectSub.Left = 76; });
        }

        if (!string.IsNullOrWhiteSpace(config.Ui.Background))
        {
            TryLoadImage(config.Ui.Background, "bg.img", image =>
            {
                _background = image;
                _root.Invalidate();
            });
        }

        if (_playerName.Text.Length == 0)
        {
            _playerName.Text = config.Ui.DefaultName;
        }

        _infoNews.Text = ToPlainText(config.News);
        _website.Visible = !string.IsNullOrWhiteSpace(config.Links.Website);
        _community.Visible = !string.IsNullOrWhiteSpace(config.Links.Community);

        // Карточки серверов.
        _cards.Controls.Clear();
        _selected = null;

        foreach (var server in config.Servers)
        {
            _cards.Controls.Add(BuildServerCard(server));
        }

        LayoutCards();

        if (config.Servers.Count == 0)
        {
            var empty = new Label
            {
                Text = "В конфиге нет серверов.",
                ForeColor = Txt3,
                AutoSize = true,
                Margin = new Padding(8, 12, 0, 0)
            };
            _cards.Controls.Add(empty);
            ShowMods(null);
            return;
        }

        var pick = config.Servers.FirstOrDefault(s => s.Id == _settings.LastServerId) ?? config.Servers[0];
        SelectServer(pick);
    }

    private Control BuildServerCard(ServerEntry server)
    {
        const int cardWidth = 372;
        const int cardHeight = 330;
        const int coverHeight = 232;

        var card = new Panel
        {
            Width = cardWidth,
            Height = cardHeight,
            BackColor = Card,
            Margin = new Padding(0, 0, 18, 18),
            Tag = server
        };

        // Обложка: фото сервера (если задано) или градиент от цвета. Название
        // сервера рисуется прямо поверх неё — как на карточках Steam.
        var cover = new Panel { BackColor = Card, Cursor = Cursors.Hand };
        cover.SetBounds(0, 0, cardWidth, coverHeight);
        cover.Click += (_, _) => SelectServer(server);

        // Картинка обложки подгружается асинхронно; когда готова — перерисовываем.
        if (!string.IsNullOrWhiteSpace(server.Cover))
        {
            var cache = "cover-" + server.Id + ".img";
            TryLoadImage(server.Cover, cache, image =>
            {
                cover.Tag = image;
                cover.Invalidate();
            });
        }

        cover.Paint += (_, e) => PaintCover(e.Graphics, cover.ClientRectangle, server, cover.Tag as Image);
        card.Controls.Add(cover);

        var description = new Label
        {
            Text = server.Description,
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = Txt2,
            BackColor = Card
        };
        description.SetBounds(16, coverHeight + 12, cardWidth - 32, 20);
        card.Controls.Add(description);

        var stats = new Label
        {
            Text = $"{MapLabel(server.Map)}   ·   {server.Connect}:{server.Port}   ·   модов: {server.Mods.Count}",
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = Txt3,
            BackColor = Card,
            Font = new Font("Segoe UI", 8.5f)
        };
        stats.SetBounds(16, coverHeight + 34, cardWidth - 32, 20);
        card.Controls.Add(stats);

        var play = new FlatButton
        {
            Text = "ИГРАТЬ",
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(12, 12, 12),
            BackColor = _accent,
            Radius = 8,
            HoverBack = Blend(_accent, Color.White, 0.16f),
            DownBack = Blend(_accent, Color.Black, 0.18f),
            Tag = server
        };
        play.SetBounds(16, cardHeight - 56, cardWidth - 32, 42);
        play.Click += async (_, _) =>
        {
            SelectServer(server);
            await PlayAsync();
        };
        card.Controls.Add(play);

        card.Paint += (_, e) =>
        {
            var selected = ReferenceEquals(card.Tag, _selected);
            using var pen = new Pen(selected ? _accent : Line, selected ? 2 : 1);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        Round(card, 10);
        return card;
    }

    /// <summary>
    /// Оформление обложки карточки: фото (если есть) «в обрез», затемняющий
    /// градиент, название сервера и метка карты. Без фото — градиент от цвета.
    /// </summary>
    private void PaintCover(Graphics graphics, Rectangle rect, ServerEntry server, Image? image)
    {
        var color = ParseColor(server.Color, _accent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        if (image is not null)
        {
            // Фото «в обрез»: заполняем всю обложку без искажений.
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var scale = Math.Max((float)rect.Width / image.Width, (float)rect.Height / image.Height);
            var w = (int)(image.Width * scale);
            var h = (int)(image.Height * scale);
            graphics.DrawImage(image, new Rectangle(
                rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h));
        }
        else
        {
            using var brush = new LinearGradientBrush(
                rect, Blend(color, Bg, 0.5f), Blend(color, Bg, 0.85f), LinearGradientMode.ForwardDiagonal);
            graphics.FillRectangle(brush, rect);
        }

        // Нижняя тёмная полоса: название поверх картинки читается.
        using (var shade = new LinearGradientBrush(
            new Rectangle(0, rect.Height - 96, rect.Width, 96),
            Color.FromArgb(0, Bg), Color.FromArgb(236, Bg), LinearGradientMode.Vertical))
        {
            graphics.FillRectangle(shade, 0, rect.Height - 96, rect.Width, 96);
        }

        // Верхняя лёгкая тень на случай светлой обложки.
        using (var top = new LinearGradientBrush(
            new Rectangle(0, 0, rect.Width, 56),
            Color.FromArgb(140, Bg), Color.FromArgb(0, Bg), LinearGradientMode.Vertical))
        {
            graphics.FillRectangle(top, 0, 0, rect.Width, 56);
        }

        // Название сервера поверх обложки.
        using (var font = new Font("Segoe UI", 15f, FontStyle.Bold))
        using (var textBrush = new SolidBrush(Txt))
        {
            graphics.DrawString(server.Name, font, textBrush,
                new RectangleF(16, rect.Height - 46, rect.Width - 32, 36));
        }

        // Метка состояния слева сверху.
        using (var dot = new SolidBrush(color))
        {
            graphics.FillEllipse(dot, 16, 16, 12, 12);
        }

        // Название карты — плашкой справа сверху.
        if (!string.IsNullOrWhiteSpace(server.Map))
        {
            using var mapFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            var label = MapLabel(server.Map).ToUpperInvariant();
            var size = graphics.MeasureString(label, mapFont);
            var chipRect = new RectangleF(rect.Width - size.Width - 22, 14, size.Width + 12, size.Height + 4);
            using (var chip = new SolidBrush(Color.FromArgb(160, Bg)))
            {
                graphics.FillRectangle(chip, chipRect);
            }
            using var mapBrush = new SolidBrush(Txt2);
            graphics.DrawString(label, mapFont, mapBrush, chipRect.X + 6, chipRect.Y + 2);
        }
    }

    private void SelectServer(ServerEntry server)
    {
        _selected = server;
        _settings.LastServerId = server.Id;
        ConfigLoader.SaveSettings(_settings);

        _cards.Invalidate(true);
        ShowMods(server);
    }

    /// <summary>Наполняет список модов для выбранного сервера.</summary>
    private void ShowMods(ServerEntry? server)
    {
        _mods.Items.Clear();

        if (server is null)
        {
            _subscribe.Enabled = false;
            var item = new ListViewItem("Сервер не выбран");
            item.ForeColor = Txt3;
            _mods.Items.Add(item);
            return;
        }

        if (server.Mods.Count == 0)
        {
            _subscribe.Enabled = false;
            var item = new ListViewItem("У сервера нет клиентских модов");
            item.ForeColor = Txt3;
            _mods.Items.Add(item);
            return;
        }

        if (_workshopRoot.Length == 0)
        {
            _subscribe.Enabled = false;
            var item = new ListViewItem("Steam не найден — состояние модов неизвестно");
            item.ForeColor = Txt3;
            _mods.Items.Add(item);
            return;
        }

        var states = ModResolver.Resolve(server.Mods, _workshopRoot);

        foreach (var state in states)
        {
            var item = new ListViewItem(state.Mod.Name.Length > 0 ? state.Mod.Name : state.Mod.Id)
            {
                ForeColor = Txt,
                UseItemStyleForSubItems = false
            };

            item.SubItems.Add(new ListViewItem.ListViewSubItem(item, state.Mod.Id) { ForeColor = Txt2 });
            item.SubItems.Add(new ListViewItem.ListViewSubItem(item,
                state.Installed ? "✓ установлен" : "нет — подписаться")
            {
                ForeColor = state.Installed ? Color.FromArgb(127, 227, 154) : Color.FromArgb(233, 196, 106)
            });

            _mods.Items.Add(item);
        }

        _subscribe.Enabled = ModResolver.Missing(states).Count > 0;
    }

    // ================================================================== играть

    private async Task PlayAsync()
    {
        if (_config is null || _selected is null)
        {
            SetStatus("Сначала загрузите конфиг и выберите сервер.");
            ShowView("settings");
            return;
        }

        if (_gameExe.Length == 0)
        {
            SetStatus("⚠ DayZ не найден. Установите игру через Steam.");
            return;
        }

        if (_config.Check.Enabled && _config.Check.Required && !_accept.Checked)
        {
            SetStatus("⚠ Нужно согласие на проверки, чтобы играть.");
            ShowView("settings");
            return;
        }

        var name = _playerName.Text.Trim();
        _settings.PlayerName = name;
        _settings.ChecksAccepted = _accept.Checked;
        ConfigLoader.SaveSettings(_settings);

        var server = _selected;
        var states = _workshopRoot.Length > 0
            ? ModResolver.Resolve(server.Mods, _workshopRoot)
            : [];

        var missing = ModResolver.Missing(states);
        if (missing.Count > 0 && server.ModsRequired)
        {
            SetStatus($"⚠ Не хватает модов: {missing.Count}. Откройте «Моды» и подпишитесь.");
            ShowView("mods");
            return;
        }

        var modArgument = ModResolver.BuildModArgument(states);

        SetStatus($"Подключение к «{server.Name}»: проверки и телеметрия…");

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

        SetStatus("Запуск DayZ…");
        var result = GameLauncher.Launch(server, _gameExe, modArgument, name);

        SetStatus(result.Started
            ? $"Игра запущена (PID {result.ProcessId}). Хорошей игры на «{server.Name}»!"
            : "⚠ Не удалось запустить: " + result.Error);
    }

    private void OpenMissingInSteam()
    {
        if (_selected is null || _workshopRoot.Length == 0)
        {
            return;
        }

        foreach (var state in ModResolver.Missing(ModResolver.Resolve(_selected.Mods, _workshopRoot)))
        {
            ModResolver.OpenInSteam(state.Mod.Id);
        }

        SetStatus("Открыты страницы модов в Steam — подпишитесь и нажмите «Играть» снова.");
    }

    private void SetStatus(string text) => _status.Text = text;

    // ================================================================== ресурсы

    /// <summary>
    /// Загружает картинку (лого или фон) из URL или файла и отдаёт её в
    /// <paramref name="apply"/>. Для URL используется кеш в папке настроек.
    /// </summary>
    private void TryLoadImage(string urlOrPath, string cacheName, Action<Image> apply)
    {
        try
        {
            // file:///C:/... → локальный путь.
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
                    catch { /* не картинка / нет сети — не критично */ }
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

    private static void Round(Control control, int radius)
    {
        using var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(control.Width - d, 0, d, d, 270, 90);
        path.AddArc(control.Width - d, control.Height - d, d, d, 0, 90);
        path.AddArc(0, control.Height - d, d, d, 90, 90);
        path.CloseFigure();
        control.Region = new Region(path);
    }

    /// <summary>Понятное название карты из идентификатора (как в панели).</summary>
    private static string MapLabel(string? map) => map switch
    {
        "chernarusplus" => "Черноруссия",
        "enoch" => "Ливония",
        "livonia" => "Ливония",
        "sakhal" => "Сахалин",
        "namalsk" => "Намальск",
        "deerisle" => "Дир-Айл",
        _ => map ?? ""
    };

    /// <summary>
    /// Markdown-разметка новостей → читаемый текст. TextBox не умеет
    /// форматирование, поэтому убираем только служебные символы.
    /// </summary>
    private static string ToPlainText(string markdown)
    {
        if (markdown.Length == 0)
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

    /// <summary>
    /// Корневая панель: рисует фото-фон «в обрез» и затемняет его, чтобы
    /// текст читался. Дочерние элементы с прозрачным фоном показывают её.
    /// </summary>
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

            // Кадрируем «в обрез»: заполняем всю область без искажений.
            var scale = Math.Max((float)rect.Width / image.Width, (float)rect.Height / image.Height);
            var w = (int)(image.Width * scale);
            var h = (int)(image.Height * scale);
            e.Graphics.DrawImage(image, new Rectangle(
                rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h));

            // Затемнение: фон виден, но не отвлекает от карточек и текста.
            using var shade = new LinearGradientBrush(
                rect,
                Color.FromArgb(158, Bg),
                Color.FromArgb(238, Bg),
                LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(shade, rect);
        }
    }
}
