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
    private SurfaceFlow _tabs = null!;
    private readonly Dictionary<string, Panel> _screenPanels = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(FlatButton Button, string View)> _nav = [];

    // Модалка первого запуска: ввод ника.
    private Panel? _firstRunOverlay;
    private TextBox? _firstNameBox;

    // Оверлей «игра запущена»: гасит меню и кнопки, пока идёт игра.
    private PlayLockOverlay _playLock = null!;
    private System.Windows.Forms.Timer? _statusTimer;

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
    private Label _updateCaption = null!;    private Label _updateHint = null!;
    private AccentProgress _updateBar = null!;
    private FlatButton _updateButton = null!;
    private FlowLayoutPanel _fileRows = null!;
    private ScrollHost _filesHost = null!;

    // Блок «магазин».
    private FlowLayoutPanel _shopRows = null!;
    private ScrollHost _shopHost = null!;

    // Блок «настройки».
    private TextBox _playerName = null!;
    private Label _gamePath = null!;
    private TextBox _steamPath = null!;
    private TextBox _extraArgs = null!;
    private TextBox _accentBox = null!;
    private FlatButton? _accentSwatch;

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
    private string _steamExe = "";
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

            // WS_EX_COMPOSITED: Windows рисует всё поддерево окна без мерцания
            // (двойная буферизация на уровне окна). Без него перерисовка
            // вложенных «прозрачных» панелей мерцает при любом Invalidate.
            cp.ExStyle |= 0x02000000;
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
        BuildFirstRunOverlay();

        // Оверлей блокировки запуска: поверх всего окна, пока игра запущена.
        // Кладём на форму (не на _root), чтобы он закрывал и верхнюю полосу.
        _playLock = new PlayLockOverlay(this) { Dock = DockStyle.Fill, Visible = false };
        Controls.Add(_playLock);
    }

    /// <summary>
    /// Оверлей первого запуска: ник и согласие на проверки. Показывается,
    /// только если игрок ещё не вводил ник. Отказ закрывает лаунчер.
    /// </summary>
    private void BuildFirstRunOverlay()
    {
        var overlay = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(200, 6, 8, 12), Visible = false };
        overlay.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(Color.FromArgb(200, 6, 8, 12));
            e.Graphics.FillRectangle(brush, overlay.ClientRectangle);
        };

        var card = new GlassPanel(_root)
        {
            Radius = 18,
            Fill = Color.FromArgb(240, 16, 20, 27),
            Border = Ui.Alpha(_accent, 120),
            GlowStrength = 50,
            GlowColor = _accent,
            Size = new Size(480, 330)
        };

        var title = new Label
        {
            Text = "Добро пожаловать",
            AutoSize = false,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 19f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };
        title.SetBounds(24, 26, card.Width - 48, 36);

        var hint = new Label
        {
            Text = "Введите игровое имя — его увидит сервер.",
            AutoSize = false,
            ForeColor = Txt2,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        hint.SetBounds(24, 64, card.Width - 48, 20);

        var nameBox = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card2,
            ForeColor = Txt,
            MaxLength = 32,
            Font = new Font("Segoe UI", 11f),
            TextAlign = HorizontalAlignment.Center
        };
        nameBox.SetBounds(48, 94, card.Width - 96, 34);
        _firstNameBox = nameBox;

        // Согласие на клиентские проверки (переехало сюда из настроек).
        var consent = new CheckBox
        {
            Text = "Согласен на клиентские проверки (процессы, система)",
            AutoSize = false,
            ForeColor = Txt2,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9f),
            TextAlign = ContentAlignment.MiddleLeft
        };
        consent.SetBounds(48, 138, card.Width - 96, 24);

        var consentHint = new Label
        {
            Text = "Перед запуском игры проверяются процессы и сведения о системе.",
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f),
            TextAlign = ContentAlignment.MiddleLeft
        };
        consentHint.SetBounds(48, 162, card.Width - 96, 18);

        var error = new Label
        {
            AutoSize = false,
            ForeColor = Color.FromArgb(233, 120, 120),
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f),
            TextAlign = ContentAlignment.MiddleCenter,
            Visible = false
        };
        error.SetBounds(24, 186, card.Width - 48, 18);

        var button = new GlowButton
        {
            Text = "ПРОДОЛЖИТЬ",
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            Radius = 12,
            GlowStrength = 55,
            Pad = 12
        };
        button.Accent = _accent;
        button.SetBounds(48, 214, card.Width - 96, 54);

        var decline = new FlatButton
        {
            Text = "Отказаться и выйти",
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        decline.SetBounds(48, 274, card.Width - 96, 28);
        decline.Click += (_, _) => Close();

        void Submit()
        {
            var name = nameBox.Text.Trim();
            if (name.Length < 2)
            {
                error.Text = "Имя: минимум 2 символа.";
                error.Visible = true;
                nameBox.Focus();
                return;
            }

            if (!consent.Checked)
            {
                error.Text = "Нужно согласие на клиентские проверки.";
                error.Visible = true;
                return;
            }

            _settings.PlayerName = name;
            _settings.ChecksAccepted = true;
            ConfigLoader.SaveSettings(_settings);
            _settingsPlayerName = name;
            if (_playerName is not null)
            {
                _playerName.Text = name;
            }

            overlay.Visible = false;
        }

        button.Click += (_, _) => Submit();
        nameBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Submit();
            }
        };

        card.Controls.Add(title);
        card.Controls.Add(hint);
        card.Controls.Add(nameBox);
        card.Controls.Add(consent);
        card.Controls.Add(consentHint);
        card.Controls.Add(error);
        card.Controls.Add(button);
        card.Controls.Add(decline);

        void Place()
        {
            card.Left = Math.Max(0, (overlay.Width - card.Width) / 2);
            card.Top = Math.Max(0, (overlay.Height - card.Height) / 2);
        }

        overlay.Resize += (_, _) => Place();
        overlay.Controls.Add(card);
        _root.Controls.Add(overlay);
        overlay.BringToFront();

        _firstRunOverlay = overlay;
    }

    /// <summary>Показывает окно ввода ника, если игрок ещё не вводил его.</summary>
    private void ShowFirstRunIfNeeded()
    {
        if (_firstRunOverlay is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.PlayerName))
        {
            _firstRunOverlay.Visible = true;
            _firstRunOverlay.BringToFront();
            _firstNameBox?.Focus();
        }
        else
        {
            _firstRunOverlay.Visible = false;
        }
    }

    /// <summary>
    /// Просит согласие на обязательные проверки, если его ещё нет. Даётся один
    /// раз; отказ закрывает лаунчер.
    /// </summary>
    private void ShowConsentDialog()
    {
        // Простой диалог средствами MessageBox-подобного окна панели.
        var form = new Form
        {
            Text = "Клиентские проверки",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Bg,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(430, 180)
        };

        var label = new Label
        {
            Text = "Для входа на сервер нужно согласие на клиентские проверки "
                 + "(процессы и сведения о системе). Продолжить?",
            AutoSize = false,
            ForeColor = Txt2,
            Location = new Point(20, 20),
            Size = new Size(390, 90)
        };

        var yes = new GlowButton
        {
            Text = "СОГЛАСЕН",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Radius = 10,
            GlowStrength = 45,
            Pad = 10
        };
        yes.Accent = _accent;
        yes.SetBounds(20, 120, 190, 44);
        yes.Click += (_, _) =>
        {
            _settings.ChecksAccepted = true;
            ConfigLoader.SaveSettings(_settings);
            form.DialogResult = DialogResult.OK;
            form.Close();
        };

        var no = new FlatButton
        {
            Text = "Отказаться",
            ForeColor = Txt2,
            BackColor = Card2,
            BorderColor = Line,
            Radius = 10
        };
        no.SetBounds(220, 120, 190, 44);
        no.Click += (_, _) =>
        {
            form.DialogResult = DialogResult.Cancel;
            form.Close();
        };

        form.Controls.Add(label);
        form.Controls.Add(yes);
        form.Controls.Add(no);

        var result = form.ShowDialog(this);
        if (result != DialogResult.OK)
        {
            Close();
        }
    }

    /// <summary>
    /// Сообщает, что игра не найдена, и предлагает указать папку Steam. Открывает
    /// экран настроек, где лежат поле пути и кнопки «Обзор…»/«Найти».
    /// </summary>
    private void ShowGameNotFound()
    {
        var form = new Form
        {
            Text = "DayZ не найден",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            BackColor = Bg,
            ForeColor = Txt,
            Font = new Font("Segoe UI", 9.5f),
            ClientSize = new Size(470, 200)
        };

        var label = new Label
        {
            Text = "Лаунчер не нашёл установленную игру DayZ. Укажите папку Steam "
                 + "(в ней лежат папки steamapps и DayZ) — после этого запуск заработает.",
            AutoSize = false,
            ForeColor = Txt2,
            Location = new Point(20, 20),
            Size = new Size(430, 90)
        };

        var browse = new GlowButton
        {
            Text = "УКАЗАТЬ STEAM",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Radius = 10,
            GlowStrength = 45,
            Pad = 10
        };
        browse.Accent = _accent;
        browse.SetBounds(20, 130, 210, 48);
        browse.Click += (_, _) =>
        {
            form.DialogResult = DialogResult.OK;
            form.Close();
        };

        var retry = new FlatButton
        {
            Text = "Найти автоматически",
            ForeColor = Txt2,
            BackColor = Card2,
            BorderColor = Line,
            Radius = 10
        };
        retry.SetBounds(240, 130, 210, 48);
        retry.Click += (_, _) =>
        {
            _settings.SteamPath = "";
            ConfigLoader.SaveSettings(_settings);
            DetectGame();
            form.DialogResult = DialogResult.Retry;
            form.Close();
        };

        form.Controls.Add(label);
        form.Controls.Add(browse);
        form.Controls.Add(retry);

        var result = form.ShowDialog(this);

        // «Указать Steam» — открываем системный обзор папки сразу.
        if (result == DialogResult.OK)
        {
            using var dialog = new FolderBrowserDialog { Description = "Папка Steam (где steamapps и DayZ)" };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _settings.SteamPath = dialog.SelectedPath;
                ConfigLoader.SaveSettings(_settings);
                if (_steamPath is not null)
                {
                    _steamPath.Text = _settings.SteamPath;
                }

                DetectGame();
            }
        }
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
        _projectSub.SetBounds(69, 36, 170, 15);
        _projectSub.Text = "ЛАУНЧЕР";
        _projectSub.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) DragWindow(); };

        _logoText.Text = "DZ";
        _tabs = new SurfaceFlow(_root)
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = false
        };
        _tabs.SetBounds(250, 12, 520, 40);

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

        // В WinForms контрол, добавленный раньше, рисуется ПОВЕРХ поздних.
        // Поднимаем вкладки наверх, чтобы подзаголовок не перекрывал их.
        _tabs.BringToFront();
        _statusBadge.BringToFront();
        close.BringToFront();
        min.BringToFront();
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

    /// <summary>
    /// Экран настроек лаунчера в две колонки с карточками: меньше пустого
    /// места и не нужно прокручивать длинную простыню.
    /// </summary>
    private Control RenderSettingsBlock(BlockInfo block)
    {
        var panel = new BackdropSurface(_root) { AutoScroll = true };

        var grid = new Panel { BackColor = Color.Transparent };
        grid.SetBounds(0, 0, panel.Width, 620);
        grid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        const int gap = 16;
        var colWidth = Math.Max(360, (grid.Width - gap) / 2);

        // Текущая колонка и позиция в ней — заполняем слева, затем справа.
        Panel? column = null;
        var colY = 0;
        var colIndex = 0;

        Panel Column()
        {
            var x = colIndex == 0 ? 0 : colWidth + gap;
            var col = new Panel { BackColor = Color.Transparent, Left = x, Top = 0, Width = colWidth };
            grid.Controls.Add(col);
            colIndex++;
            column = col;
            colY = 0; // новая колонка — начинаем сверху
            return col;
        }

        // Карточка с заголовком. Внутренний контейнер — для полей.
        (Panel Card, Panel Body) MakeCard(string title, string? hint = null)
        {
            var current = column ?? Column();

            var card = new GlassPanel(_root)
            {
                Radius = 14,
                Fill = Color.FromArgb(190, 16, 20, 27),
                Border = Ui.Alpha(Line, 200),
                Left = 0,
                Top = colY,
                Width = current.Width,
                Padding = new Padding(18)
            };

            var head = new Label
            {
                Text = title.ToUpperInvariant(),
                AutoSize = true,
                ForeColor = _accent,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(18, 16)
            };
            card.Controls.Add(head);

            var top = 42;
            if (!string.IsNullOrWhiteSpace(hint))
            {
                var h = new Label
                {
                    Text = hint,
                    AutoSize = false,
                    ForeColor = Txt3,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI", 8.5f),
                    Location = new Point(18, top),
                    Size = new Size(card.Width - 36, 30)
                };
                card.Controls.Add(h);
                top += 34;
            }

            var body = new Panel { BackColor = Color.Transparent, Left = 18, Top = top, Width = card.Width - 36 };
            card.Controls.Add(body);

            current.Controls.Add(card);
            card.Tag = body;

            return (card, body);
        }

        // Финальный размер карточки — по её содержимому.
        void FinishCard(Panel card, Panel body, Panel col)
        {
            card.Height = body.Top + body.Height + 18;
            body.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            colY += card.Height + gap;
            col.Height = colY;
        }

        Label Lbl(Panel body, string text, int y)
        {
            var label = new Label
            {
                Text = text,
                AutoSize = false,
                ForeColor = Txt3,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(0, y),
                Size = new Size(body.Width, 18)
            };
            body.Controls.Add(label);
            return label;
        }

        TextBox Input(Panel body, int y, string placeholder = "", string text = "")
        {
            var box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Card2,
                ForeColor = Txt,
                PlaceholderText = placeholder,
                Font = new Font("Segoe UI", 9.5f),
                Location = new Point(0, y),
                Width = body.Width,
                Text = text
            };
            body.Controls.Add(box);
            return box;
        }

        // ===== Колонка 1 =====
        Column();

        // --- Игрок ---
        {
            var (card, body) = MakeCard("Игрок");
            Lbl(body, "Ник в игре", 0);
            _playerName = Input(body, 20, "Ваш ник");
            _playerName.MaxLength = 32;
            _playerName.TextChanged += (_, _) => SaveLocalSettings();
            body.Height = 52;
            FinishCard(card, body, column!);
        }

        // --- Запуск ---
        {
            var (card, body) = MakeCard("Запуск");
            Lbl(body, "Свои аргументы запуска DayZ", 0);
            _extraArgs = Input(body, 20, "-noSplash -noPause");
            _extraArgs.TextChanged += (_, _) => SaveLocalSettings();
            body.Height = 52;
            FinishCard(card, body, column!);
        }

        // ===== Колонка 2 =====
        Column();

        // --- Игра и Steam ---
        {
            var (card, body) = MakeCard("Игра и Steam", "Пусто — панель найдёт Steam автоматически.");

            Lbl(body, "Папка Steam", 0);
            _steamPath = Input(body, 20);
            _steamPath.Width = body.Width - 210;

            var browse = new FlatButton
            {
                Text = "Обзор…",
                ForeColor = Txt,
                BackColor = Card2,
                BorderColor = Line,
                Radius = 8,
                HoverBack = Color.FromArgb(40, 255, 255, 255)
            };
            browse.SetBounds(body.Width - 200, 18, 100, 30);
            browse.Click += (_, _) =>
            {
                using var dialog = new FolderBrowserDialog { Description = "Папка Steam (где steamapps и DayZ)" };
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    _steamPath.Text = dialog.SelectedPath;
                    SaveLocalSettings();
                    RelocateSteam();
                }
            };
            body.Controls.Add(browse);

            var detect = new FlatButton
            {
                Text = "Найти",
                ForeColor = Txt,
                BackColor = Card2,
                BorderColor = Line,
                Radius = 8,
                HoverBack = Color.FromArgb(40, 255, 255, 255)
            };
            detect.SetBounds(body.Width - 92, 18, 92, 30);
            detect.Click += (_, _) =>
            {
                _settings.SteamPath = "";
                SaveLocalSettings();
                RelocateSteam();
            };
            body.Controls.Add(detect);

            _gamePath = new Label
            {
                AutoSize = false,
                ForeColor = Txt3,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(0, 54),
                Size = new Size(body.Width, 34)
            };
            body.Controls.Add(_gamePath);
            body.Height = 90;
            FinishCard(card, body, column!);
        }

        // --- Оформление ---
        {
            var (card, body) = MakeCard("Оформление", "Свой цвет поверх настроек панели.");

            Lbl(body, "Акцентный цвет", 0);

            // Визуальный выбор цвета: поле HEX + кнопка с образцом.
            _accentBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Card2,
                ForeColor = Txt,
                PlaceholderText = "#3fb950",
                MaxLength = 7,
                Font = new Font("Segoe UI", 9.5f),
                Location = new Point(0, 20),
                Width = body.Width - 56
            };
            _accentBox.TextChanged += (_, _) =>
            {
                SaveLocalSettings();
                ApplyAccent(ParseColor(_accentBox.Text.Trim(), _config is null ? _accent : _accent));
                _accentSwatch?.Invalidate();
            };
            body.Controls.Add(_accentBox);

            var swatch = new FlatButton
            {
                Text = "",
                Radius = 8,
                BorderColor = Line,
                HoverBack = Color.FromArgb(50, 255, 255, 255)
            };
            swatch.SetBounds(body.Width - 44, 16, 44, 30);
            swatch.Paint += (_, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(4, 4, swatch.Width - 9, swatch.Height - 9);
                using var brush = new SolidBrush(ParseColor(_accentBox.Text.Trim(), _accent));
                using var path = Ui.Round(rect, 7);
                g.FillPath(brush, path);
            };
            swatch.Click += (_, _) => PickAccentColor();
            body.Controls.Add(swatch);
            _accentSwatch = swatch;

            body.Height = 56;
            FinishCard(card, body, column!);
        }

        // --- Сброс ---
        {
            var (card, body) = MakeCard("Сброс");
            var reset = new FlatButton
            {
                Text = "↺ Сбросить мои настройки",
                ForeColor = Txt2,
                BackColor = Card2,
                BorderColor = Line,
                Radius = 8,
                HoverBack = Color.FromArgb(40, 255, 255, 255)
            };
            reset.SetBounds(0, 0, Math.Min(body.Width, 240), 34);
            reset.Click += (_, _) =>
            {
                _settings.AccentOverride = "";
                _settings.ExtraArguments = "";
                ConfigLoader.SaveSettings(_settings);

                if (_accentBox is not null) _accentBox.Text = "";
                if (_extraArgs is not null) _extraArgs.Text = "";
                if (_config is not null) ApplyAccent(ParseColor(_config.Ui.Accent, _accent));
                _accentSwatch?.Invalidate();
            };
            body.Controls.Add(reset);
            body.Height = 40;
            FinishCard(card, body, column!);
        }

        // Высота сетки — по самой высокой колонке.
        var maxCol = grid.Controls.OfType<Panel>().Select(c => c.Height).DefaultIfEmpty(0).Max();
        grid.Height = maxCol + 8;

        panel.Controls.Add(grid);
        panel.Resize += (_, _) =>
        {
            grid.Width = panel.Width;
            var w = Math.Max(360, (grid.Width - gap) / 2);
            foreach (var col in grid.Controls.OfType<Panel>())
            {
                var idx = grid.Controls.IndexOf(col);
                col.Left = idx == 0 ? 0 : w + gap;
                col.Width = w;
                foreach (Control card in col.Controls)
                {
                    card.Width = w;
                }
            }
        };

        return panel;
    }

    /// <summary>Открывает системный диалог выбора цвета для акцента лаунчера.</summary>
    private void PickAccentColor()
    {
        using var dialog = new ColorDialog
        {
            FullOpen = true,
            Color = ParseColor(_accentBox?.Text.Trim(), _accent)
        };

        if (dialog.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        var hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        if (_accentBox is not null)
        {
            _accentBox.Text = hex;
        }

        SaveLocalSettings();
        ApplyAccent(dialog.Color);
        _accentSwatch?.Invalidate();
    }

    /// <summary>Сохраняет локальные настройки лаунчера.</summary>
    private void SaveLocalSettings()
    {
        if (_playerName is not null)
        {
            _settings.PlayerName = _playerName.Text.Trim();
        }

        if (_steamPath is not null)
        {
            _settings.SteamPath = _steamPath.Text.Trim();
        }

        if (_extraArgs is not null)
        {
            _settings.ExtraArguments = _extraArgs.Text.Trim();
        }

        if (_accentBox is not null)
        {
            _settings.AccentOverride = _accentBox.Text.Trim();
        }

        ConfigLoader.SaveSettings(_settings);
    }

    /// <summary>Пересчитывает пути Steam/DayZ после смены папки.</summary>
    private void RelocateSteam()
    {
        DetectGame();

        if (_steamPath is not null)
        {
            _steamPath.Text = _settings.SteamPath;
        }
    }

    // ---------- блок «поддержка» ----------

    private TextBox? _supportSubject;
    private TextBox? _supportMessage;
    private FlatButton? _supportSend;
    private Label? _supportStatus;

    private Control RenderSupportBlock(BlockInfo block)
    {
        var panel = new BackdropSurface(_root) { AutoScroll = true };

        var card = new Panel { BackColor = Card, Padding = new Padding(18) };
        card.SetBounds(0, 0, panel.Width, 150);
        card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        _supportText = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            Text = "Свяжитесь с администрацией проекта по ссылкам ниже."
        };
        _supportText.SetBounds(18, 16, 660, 40);

        var buttons = new FlowLayoutPanel
        {
            Location = new Point(16, 62),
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

        // --- Обращение в поддержку: тикет уходит на панель ---

        var ticketCard = new Panel { BackColor = Card, Padding = new Padding(18) };
        ticketCard.SetBounds(0, 164, panel.Width, 320);
        ticketCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var ticketHead = new Label
        {
            Text = "Написать в поддержку",
            AutoSize = true,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            Location = new Point(18, 14)
        };

        var ticketHint = new Label
        {
            Text = "Опишите проблему — обращение увидят администраторы в панели.",
            AutoSize = true,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f),
            Location = new Point(20, 40)
        };

        _supportSubject = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card2,
            ForeColor = Txt,
            MaxLength = 120,
            PlaceholderText = "Тема (кратко)",
            Font = new Font("Segoe UI", 9.5f)
        };
        _supportSubject.SetBounds(20, 66, 520, 28);

        _supportMessage = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Card2,
            ForeColor = Txt,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            MaxLength = 4000,
            PlaceholderText = "Сообщение…",
            Font = new Font("Segoe UI", 9.5f)
        };
        _supportMessage.SetBounds(20, 100, 520, 150);

        _supportSend = new FlatButton
        {
            Text = "Отправить обращение",
            ForeColor = Color.FromArgb(12, 12, 12),
            BackColor = _accent,
            Radius = 8,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            HoverBack = Blend(_accent, Color.White, 0.16f)
        };
        _supportSend.SetBounds(20, 258, 220, 38);
        _supportSend.Click += async (_, _) => await SendTicketAsync();

        _supportStatus = new Label
        {
            AutoSize = false,
            ForeColor = Txt3,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f)
        };
        _supportStatus.SetBounds(252, 258, 400, 38);

        void TicketPlace()
        {
            var w = Math.Max(240, ticketCard.Width - 40);
            _supportSubject!.Width = w;
            _supportMessage!.Width = w;
        }

        ticketCard.Resize += (_, _) => TicketPlace();
        ticketCard.Controls.Add(ticketHead);
        ticketCard.Controls.Add(ticketHint);
        ticketCard.Controls.Add(_supportSubject);
        ticketCard.Controls.Add(_supportMessage);
        ticketCard.Controls.Add(_supportSend);
        ticketCard.Controls.Add(_supportStatus);

        var newsCard = new Panel { BackColor = Card, Padding = new Padding(18) };
        newsCard.SetBounds(0, 498, panel.Width, Math.Max(120, panel.Height - 498));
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
        panel.Controls.Add(ticketCard);
        panel.Controls.Add(card);

        panel.Resize += (_, _) =>
        {
            card.Width = panel.Width;
            ticketCard.Width = panel.Width;
            newsCard.SetBounds(0, 498, panel.Width, Math.Max(120, panel.Height - 498));
        };

        return panel;
    }

    /// <summary>Отправляет обращение в поддержку на панель.</summary>
    private async Task SendTicketAsync()
    {
        if (_supportSubject is null || _supportMessage is null || _supportStatus is null)
        {
            return;
        }

        var subject = _supportSubject.Text.Trim();
        var message = _supportMessage.Text.Trim();

        if (message.Length < 4)
        {
            _supportStatus.ForeColor = Warn;
            _supportStatus.Text = "Опишите проблему подробнее (минимум 4 символа).";
            return;
        }

        var url = _config?.TicketUrl ?? "";
        if (string.IsNullOrWhiteSpace(url))
        {
            _supportStatus.ForeColor = Warn;
            _supportStatus.Text = "Отправка недоступна: не указан адрес панели. Напишите администрации напрямую.";
            return;
        }

        if (_supportSend is not null)
        {
            _supportSend.Enabled = false;
        }

        _supportStatus.ForeColor = Txt3;
        _supportStatus.Text = "Отправляем…";

        var error = await SupportService.SubmitAsync(url, subject, message, _settingsPlayerName,
            _selected, typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "");

        if (_supportSend is not null)
        {
            _supportSend.Enabled = true;
        }

        if (error is null)
        {
            _supportStatus.ForeColor = Ok;
            _supportStatus.Text = "Обращение отправлено. Администрация ответит в панели.";
            _supportSubject.Text = "";
            _supportMessage.Text = "";
        }
        else
        {
            _supportStatus.ForeColor = Warn;
            _supportStatus.Text = error;
        }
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
        var hasImage = !string.IsNullOrWhiteSpace(item.Image);
        var card = new GlassPanel(_root)
        {
            Radius = 14,
            Fill = Color.FromArgb(190, 16, 20, 27),
            Border = Ui.Alpha(Line, 200),
            Height = hasImage ? 196 : 132,
            Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(20)
        };

        var textLeft = 20;
        var textWidth = card.Width - 40;

        // Картинка новости слева, если задана: круглый превью-блок.
        if (hasImage)
        {
            const int size = 132;
            var picture = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Card2,
                Location = new Point(20, 20),
                Size = new Size(size, size)
            };

            TryLoadImage(item.Image, "news-" + Math.Abs(item.Title.GetHashCode()) + ".img",
                image => picture.Image = image);

            card.Controls.Add(picture);
            textLeft = 20 + size + 18;
            textWidth = Math.Max(120, card.Width - textLeft - 20);
        }

        var title = new Label
        {
            AutoSize = false,
            ForeColor = Txt,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            Text = item.Title
        };
        title.SetBounds(textLeft, 18, textWidth, 26);

        var meta = new Label
        {
            AutoSize = false,
            ForeColor = _accent,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Text = string.Join("   ·   ", new[] { item.Tag, item.Date }
                .Where(s => !string.IsNullOrWhiteSpace(s)))
        };
        meta.SetBounds(textLeft, 45, textWidth, 16);
        _newsMetaLabels.Add((meta, item));

        var body = new Label
        {
            AutoSize = false,
            ForeColor = Txt2,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5f),
            Text = ToPlainText(item.Text)
        };
        body.SetBounds(textLeft, 66, textWidth, hasImage ? 116 : 50);
        body.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        card.Controls.Add(title);
        card.Controls.Add(meta);
        card.Controls.Add(body);

        void Place()
        {
            title.Width = card.Width - textLeft - 20;
            meta.Width = card.Width - textLeft - 20;
            body.Width = card.Width - textLeft - 20;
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
            PaintHeroCover(g, card, e.ClipRectangle);
            PaintHeroMetrics(g);
            PaintHeroWatermark(g, card);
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

        // Подпись под заголовком: статус + карта/адрес/моды.
        var statusText = server.Known
            ? server.Online
                ? (server.Players > 0 ? $"● ОНЛАЙН · игроков: {server.Players}" : "● ОНЛАЙН")
                : "● ОФЛАЙН"
            : "● СТАТУС НЕИЗВЕСТЕН";

        _heroSub.Text = string.IsNullOrWhiteSpace(server.Description)
            ? $"{statusText}   ·   {MapLabel(server.Map)} · {server.Connect}:{server.Port} · модов: {server.Mods.Count}"
            : $"{statusText}   ·   {server.Description}";

        _heroSub.ForeColor = server.Known && !server.Online ? Txt3 : Txt2;

        // Кнопку «Играть» гасим, пока игра уже запущена (блокировка повтора).
        _heroPlay.Enabled = !_playing;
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

        // Обложка выбранного сервера поверх подложки hero-карточки.
        EnsureCover(server);
        _heroCard?.Invalidate();
    }

    /// <summary>
    /// Рисует обложку выбранного сервера как подложку hero-карточки: картинка
    /// с градиентным затемнением, чтобы текст и метрики читались поверх.
    /// </summary>
    private void PaintHeroCover(Graphics g, Control card, Rectangle clip)
    {
        if (_selected is null || !_covers.TryGetValue(_selected.Id, out var cover) || cover is null)
        {
            return;
        }

        var rect = new Rectangle(0, 0, card.Width, card.Height);
        var state = g.Save();
        using (var path = RoundedPath(rect, 18))
        {
            g.SetClip(path, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var scale = Math.Max((float)rect.Width / cover.Width, (float)rect.Height / cover.Height);
            var w = (int)(cover.Width * scale);
            var h = (int)(cover.Height * scale);
            g.DrawImage(cover, rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
        }
        g.Restore(state);

        using var shade = new LinearGradientBrush(rect,
            Ui.Alpha(Color.FromArgb(8, 10, 14), 150), Ui.Alpha(Color.FromArgb(8, 10, 14), 238),
            LinearGradientMode.Vertical);
        g.FillRectangle(shade, clip);
    }

    /// <summary>Крупная полупрозрачная надпись карты под метриками hero-карточки.</summary>
    private void PaintHeroWatermark(Graphics g, Control card)
    {
        if (_selected is null)
        {
            return;
        }

        using var font = new Font("Segoe UI", 92f, FontStyle.Bold);
        var text = MapLabel(_selected.Map).ToUpperInvariant();
        using var brush = new SolidBrush(Color.FromArgb(13, Txt));
        var size = g.MeasureString(text, font);
        g.DrawString(text, font, brush, card.Width - size.Width - 12, card.Height - size.Height + 22);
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

        // Если вкладки не влезают, слегка ужимаем их: уменьшаем внутренние
        // отступы и шрифт, чтобы все пункты меню остались видимыми.
        var tabsRight = _topbar.ClientSize.Width - 108 - badgeWidth - 12;
        var available = Math.Max(120, tabsRight - tabsLeft);

        var total = _nav.Sum(nav => nav.Button.Width + nav.Button.Margin.Horizontal);
        if (total > available)
        {
            foreach (var (button, _) in _nav)
            {
                button.TextPadding = 4;
                button.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                button.Width = Math.Max(56, TextRenderer.MeasureText(button.Text,
                    button.Font).Width + 16);
            }

            total = _nav.Sum(nav => nav.Button.Width + nav.Button.Margin.Horizontal);
        }

        // Панель вкладок — ровно по кнопкам: иначе справа остаётся широкая
        // тёмная полоса фона (выглядит как «чёрная полоса» под меню).
        _tabs.SetBounds(tabsLeft, 12, Math.Min(total + 4, available), 40);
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

    /// <summary>
    /// Совмещает онлайн-список серверов с вшитым: берём актуальные данные с
    /// панели (адрес, моды, описание, обложка), но сохраняем телеметрию
    /// (URL и токен) из вшитого конфига — публичный эндпоинт токены не отдаёт.
    /// </summary>
    private static List<ServerEntry> MergeServers(List<ServerEntry> embedded, List<ServerEntry> live)
    {
        var byId = embedded.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
        var merged = new List<ServerEntry>();

        foreach (var entry in live)
        {
            if (byId.TryGetValue(entry.Id, out var old))
            {
                // Публичные поля — свежие; служебные (телеметрия) — из вшитого.
                entry.Telemetry = old.Telemetry;
            }

            merged.Add(entry);
        }

        return merged;
    }

    private async Task InitializeAsync()
    {
        _settings = ConfigLoader.LoadSettings();
        _settingsPlayerName = _settings.PlayerName.Length > 0 ? _settings.PlayerName : "Игрок";

        // Важен порядок: сначала строим раскладку и контролы по вшитому конфигу,
        // и только потом заполняем их значениями. Иначе ApplyConfig/RenderLayout
        // пересоздаёт панель настроек и уже записанные данные (путь к игре, ник,
        // аргументы) теряются — контролы остаются пустыми.
        var embedded = ConfigLoader.TryReadEmbedded();
        if (embedded is not null)
        {
            _config = embedded;
            ApplyConfig(embedded);
        }

        // Онлайн-конфиг с панели: список серверов, новости, магазин, поддержка.
        // Дополняет вшитый — правки в панели видны игрокам без пересборки exe.
        await RefreshLiveConfigAsync();

        // Контролы уже существуют — заполняем локальные настройки игрока.
        ApplyLocalSettings();

        // Определяем Steam/DayZ и пишем путь в актуальный контрол настроек.
        DetectGame();

        ShowFirstRunIfNeeded();
    }

    /// <summary>Переносит локальные настройки игрока в поля на экране настроек.</summary>
    private void ApplyLocalSettings()
    {
        if (_playerName is not null)
        {
            _playerName.Text = _settings.PlayerName;
        }

        if (_steamPath is not null)
        {
            _steamPath.Text = _settings.SteamPath;
        }

        if (_extraArgs is not null)
        {
            _extraArgs.Text = _settings.ExtraArguments;
        }

        if (_accentBox is not null)
        {
            _accentBox.Text = _settings.AccentOverride;
            _accentSwatch?.Invalidate();
        }
    }

    /// <summary>
    /// Ищет установленный DayZ/Steam, обновляет бейдж и подпись пути в настройках.
    /// Путь пишется в актуальный (после RenderLayout) контрол.
    /// </summary>
    private void DetectGame()
    {
        var steam = SteamLocator.Locate(_settings.SteamPath);
        if (steam is null || steam.Error is not null)
        {
            SetStatus("Steam/DayZ не найдены", false);
            if (_gamePath is not null)
            {
                _gamePath.Text = "⚠ " + (steam?.Error ?? "Steam/DayZ не найдены.")
                    + "\nУкажите папку Steam кнопкой «Обзор…».";
            }

            return;
        }

        _gameExe = SteamLocator.FindGameExe(steam.DayZDirectory) ?? "";
        _steamExe = SteamLocator.FindSteamExe(steam.SteamRoot) ?? "";
        _workshopRoot = steam.WorkshopDayZ;
        SetStatus(_gameExe.Length > 0
            ? $"DayZ найден · v{typeof(MainForm).Assembly.GetName().Version?.ToString(3)}"
            : "DayZ_x64.exe не найден", _gameExe.Length > 0);

        if (_gamePath is not null)
        {
            _gamePath.Text = _gameExe.Length > 0
                ? "DayZ: " + steam.DayZDirectory
                : "⚠ Папка DayZ найдена, но в ней нет DayZ_x64.exe:\n" + steam.DayZDirectory;
        }
    }

    /// <summary>
    /// Подтягивает онлайн-конфиг с панели и обновляет интерфейс: список серверов,
    /// новости, магазин, поддержку и оформление. Правки в панели видны игрокам
    /// без пересборки exe. Если онлайн недоступен — остаётся вшитый конфиг.
    /// </summary>
    private async Task RefreshLiveConfigAsync()
    {
        var url = _config?.ConfigUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            // Совместимость: в старой сборке есть только адрес новостей.
            await RefreshLegacyNewsAsync();
            return;
        }

        if (!await ConfigLoader.RefreshConfigAsync(url))
        {
            return;
        }

        var live = ConfigLoader.Live;
        if (live is null)
        {
            return;
        }

        ApplyLiveConfig(live);

        // Обновляем список серверов и перерисовываем связанные блоки.
        if (_config is not null && live.Servers.Count > 0)
        {
            _config.Servers = MergeServers(_config.Servers, live.Servers);
            RenderServers();
            SelectServer(_config.Servers.FirstOrDefault(s => s.Id == _settings.LastServerId)
                ?? _config.Servers.FirstOrDefault());
        }

        RenderNews();
        if (_config is not null)
        {
            RenderShop(_config);
        }

        if (_supportText is not null)
        {
            _supportText.Text = string.IsNullOrWhiteSpace(live.Support.Text)
                ? "Свяжитесь с администрацией проекта по ссылкам ниже."
                : live.Support.Text;
        }

        // Статусы серверов опрашиваем периодически, пока лаунчер открыт.
        StartStatusPolling();
    }

    /// <summary>Запускает периодический опрос онлайн-статуса серверов.</summary>
    private void StartStatusPolling()
    {
        if (string.IsNullOrWhiteSpace(_config?.StatusUrl))
        {
            return;
        }

        _statusTimer ??= new System.Windows.Forms.Timer { Interval = 15000 };
        _statusTimer.Tick -= StatusTimerTick;
        _statusTimer.Tick += StatusTimerTick;
        _statusTimer.Start();

        // Первый опрос сразу, не ждём тика.
        _ = PollStatusAsync();
    }

    private void StatusTimerTick(object? sender, EventArgs e)
    {
        // Пока игра запущена, лаунчер обычно свёрнут — опрос не нужен.
        if (_playing)
        {
            return;
        }

        _ = PollStatusAsync();
    }

    /// <summary>Тянет статус с панели и обновляет точки онлайн в списке.</summary>
    private async Task PollStatusAsync()
    {
        var servers = _config?.Servers;
        var url = _config?.StatusUrl;
        if (servers is null || string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        // Запоминаем состояние до опроса, чтобы перерисовать только изменившиеся
        // карточки: иначе каждые 15 секунд всё мерцает на ровном месте.
        var before = servers.ToDictionary(
            s => s.Id,
            s => (s.Known, s.Online, s.Players),
            StringComparer.OrdinalIgnoreCase);

        if (!await ConfigLoader.RefreshStatusAsync(url, servers))
        {
            return;
        }

        if (_rows is not null)
        {
            foreach (Control card in _rows.Controls)
            {
                if (card.Tag is not ServerEntry entry)
                {
                    continue;
                }

                if (before.TryGetValue(entry.Id, out var old) &&
                    (old.Known, old.Online, old.Players) != (entry.Known, entry.Online, entry.Players))
                {
                    card.Invalidate();
                }
            }
        }

        // Hero-карточку обновляем, только если изменился выбранный сервер.
        if (_selected is not null && before.TryGetValue(_selected.Id, out var selOld) &&
            (selOld.Known, selOld.Online, selOld.Players) != (_selected.Known, _selected.Online, _selected.Players))
        {
            UpdateHero();
        }
    }

    /// <summary>Применяет оформление (цвет, фон, лого, заголовок) из онлайн-конфига.</summary>
    private void ApplyLiveConfig(LiveConfig live)
    {
        if (!string.IsNullOrWhiteSpace(live.Accent) && string.IsNullOrWhiteSpace(_settings.AccentOverride))
        {
            ApplyAccent(ParseColor(live.Accent, _accent));
        }

        if (!string.IsNullOrWhiteSpace(live.Title))
        {
            _projectTitle.Text = live.Title;
            UpdateHeaderTexts();
        }

        _projectSub.Text = string.IsNullOrWhiteSpace(live.Description) ? _projectSub.Text : live.Description;
        _projectSub.Visible = live.ShowSubtitle && !string.IsNullOrWhiteSpace(_projectSub.Text);

        if (!string.IsNullOrWhiteSpace(live.Background))
        {
            TryLoadImage(live.Background, "bg-live.img",
                image => { _background = image; _root.InvalidateBackdrop(); });
        }

        if (!string.IsNullOrWhiteSpace(live.Logo))
        {
            TryLoadImage(live.Logo, "logo-live.img", image =>
            {
                _logo.Image = image;
                _logo.Visible = true;
                _logoText.Visible = false;
            });
        }

        if (_config is not null)
        {
            _config.Support = new SupportInfo
            {
                Title = string.IsNullOrWhiteSpace(live.Support.Title) ? "Поддержка" : live.Support.Title,
                Text = live.Support.Text,
                Discord = live.Support.Discord,
                Website = live.Support.Website,
                Donate = live.Support.Donate
            };

            _config.Links = new LinksInfo
            {
                Website = live.Links.Website,
                Community = live.Links.Community
            };
        }
    }

    /// <summary>Старый путь: только лента новостей и оформление (без серверов).</summary>
    private async Task RefreshLegacyNewsAsync()
    {
        var url = _config?.NewsUrl;
        if (string.IsNullOrWhiteSpace(url) || !await ConfigLoader.RefreshLiveAsync(url))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(ConfigLoader.LiveAccent))
        {
            ApplyAccent(ParseColor(ConfigLoader.LiveAccent, _accent));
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

    private void ApplyConfig(LauncherConfig config)
    {
        _projectTitle.Text = config.Title;
        _projectSub.Text = config.Description;
        _projectSub.Visible = config.ShowSubtitle && !string.IsNullOrWhiteSpace(config.Description);

        // Свой акцент из локальных настроек имеет приоритет над акцентом панели.
        ApplyAccent(string.IsNullOrWhiteSpace(_settings.AccentOverride)
            ? ParseColor(config.Ui.Accent, _accent)
            : ParseColor(_settings.AccentOverride, _accent));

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

        // Ник не подставляем автоматически: на первом запуске игрок вводит
        // его сам (см. ShowFirstRunIfNeeded). DefaultName — только подсказка
        // в поле, а не значение по умолчанию.
        if (_playerName is not null && _playerName.Text.Length == 0 &&
            string.IsNullOrWhiteSpace(_settings.PlayerName) &&
            config.Ui.DefaultName.Length > 0)
        {
            _playerName.PlaceholderText = config.Ui.DefaultName;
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
            EnsureCover(server);
        }

        LayoutRows();
    }

    /// <summary>Подгружает обложку сервера (URL или путь) и перерисовывает список.</summary>
    private void EnsureCover(ServerEntry server)
    {
        if (server.Cover.Length == 0 || _covers.ContainsKey(server.Id))
        {
            return;
        }

        _covers[server.Id] = null!;
        var id = server.Id;
        TryLoadImage(server.Cover, "cover-" + Math.Abs(id.GetHashCode()) + ".img", image =>
        {
            _covers[id] = image;
            _rows?.Invalidate(true);

            // Если это обложка выбранного сервера — обновляем и hero-карточку.
            if (_selected is not null && _selected.Id == id)
            {
                _heroCard?.Invalidate();
            }
        });
    }

    private Control BuildServerRow(ServerEntry server)
    {
        var card = new BufferedPanel
        {
            Width = 340,
            Height = 172,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 16, 16),
            Tag = server,
            Cursor = _playing ? Cursors.Default : Cursors.Hand,
            Enabled = !_playing
        };

        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var selected = ReferenceEquals(server, _selected);
            var color = ParseColor(server.Color, _accent);
            var rect = new Rectangle(0, 0, card.Width - 1, card.Height - 1);

            // Обложка карточки (если задана): картинка с затемнением, чтобы
            // поверх читался текст. Без обложки — градиент от цвета сервера.
            _covers.TryGetValue(server.Id, out var cover);
            if (cover is not null)
            {
                var state = g.Save();
                using (var path = RoundedPath(rect, 16))
                {
                    g.SetClip(path);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var scale = Math.Max((float)rect.Width / cover.Width, (float)rect.Height / cover.Height);
                    var w = (int)(cover.Width * scale);
                    var h = (int)(cover.Height * scale);
                    g.DrawImage(cover,
                        rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
                }
                g.Restore(state);

                using (var path = RoundedPath(rect, 16))
                using (var shade = new LinearGradientBrush(rect,
                    Ui.Alpha(Color.FromArgb(8, 10, 14), 90), Ui.Alpha(Color.FromArgb(8, 10, 14), 210),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(shade, path);
                }
            }
            else
            {
                // Стеклянный фон с лёгким градиентом от цвета сервера.
                using (var path = RoundedPath(rect, 16))
                using (var brush = new LinearGradientBrush(rect,
                    Ui.Alpha(color, selected ? 58 : 34), Color.FromArgb(20, Color.White),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(brush, path);
                }
            }

            using (var path = RoundedPath(rect, 16))
            using (var pen = new Pen(selected ? Ui.Alpha(color, 220) : Ui.Alpha(Line, 220), selected ? 1.6f : 1f))
            {
                g.DrawPath(pen, path);
            }

            // Точка-статус в правом верхнем углу: зелёная — сервер онлайн,
            // серая — офлайн, приглушённая — статус пока неизвестен.
            var (statusColor, statusText) = server.Known
                ? server.Online
                    ? (Color.FromArgb(127, 227, 154), server.Players > 0 ? $"ОНЛАЙН · {server.Players}" : "ОНЛАЙН")
                    : (Color.FromArgb(120, 130, 142), "ОФЛАЙН")
                : (Ui.Alpha(Txt3, 160), "СТАТУС…");

            using (var glow = new SolidBrush(Ui.Alpha(statusColor, 70)))
            {
                g.FillEllipse(glow, card.Width - 34, 16, 18, 18);
            }

            using (var dot = new SolidBrush(statusColor))
            {
                g.FillEllipse(dot, card.Width - 30, 20, 10, 10);
            }

            // Подпись статуса под точкой.
            using (var statusFont = new Font("Segoe UI", 7f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, statusText, statusFont,
                    new Rectangle(card.Width - 128, 34, 112, 14), statusColor,
                    TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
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
                Text = "Товары не настроены. Добавьте их в разделе «Лаунчер → Магазин» панели.",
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

        // Защита от повторного запуска: пока игра идёт, кнопки и карточки
        // заблокированы, но подстрахуемся и здесь (горячие клавиши, раскладка).
        if (_playing)
        {
            WindowState = FormWindowState.Normal;
            Activate();
            return;
        }

        // Если игра не найдена — пробуем определить заново (мог помочь обзор
        // папки Steam или установка после запуска лаунчера).
        if (_gameExe.Length == 0)
        {
            DetectGame();
        }

        if (_gameExe.Length == 0)
        {
            ShowView("settings");
            if (_gamePath is not null)
            {
                _gamePath.Text = "⚠ DayZ не найден. Укажите папку Steam кнопкой «Обзор…» " +
                                 "или нажмите «Найти», чтобы поискать автоматически.";
            }

            ShowGameNotFound();
            return;
        }

        // Согласие на проверки даётся один раз при первом запуске (окно ника):
        // если проверки обязательны, а согласия нет — просим подтвердить.
        if (_config.Check.Enabled && _config.Check.Required && !_settings.ChecksAccepted)
        {
            ShowConsentDialog();
            return;
        }

        // Требование связи с панелью: нет интернета/панель недоступна — не пускаем.
        if (_config.Check.RequireOnline)
        {
            if (_updateHint is not null)
            {
                _updateHint.Text = "Проверяем связь с панелью…";
            }

            var online = await Connectivity.IsReachableAsync(_config.ConfigUrl.Length > 0
                ? _config.ConfigUrl
                : _config.NewsUrl);
            if (!online)
            {
                ShowView("update");
                if (_updateHint is not null)
                {
                    _updateHint.Text = "⚠ Нет связи с панелью. Проверьте интернет и попробуйте снова.";
                }

                return;
            }
        }

        var name = _playerName?.Text.Trim() ?? _settings.PlayerName;
        _settings.PlayerName = name;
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

        var result = GameLauncher.Launch(server, _gameExe, _steamExe, modArgument, name, _settings.ExtraArguments);

        if (!result.Started)
        {
            ShowView("update");
            if (_updateHint is not null)
            {
                _updateHint.Text = "⚠ Не удалось запустить: " + result.Error;
            }

            return;
        }

        // Игра запущена: блокируем повторный запуск, пока лаунчер свёрнут.
        // Список серверов и кнопка «Играть» гаснут, чтобы игрок не нажал
        // их второй раз (и не запустил игру/второй процесс случайно).
        SetPlaying(true);

        // Сворачиваем лаунчер (не закрываем): он следит за игрой и закроет её,
        // если игрок выйдет из лаунчера.
        _gameLaunchAt = DateTime.UtcNow;
        _gameSawProcess = false;
        StartWatchingGame(result.ProcessId, result.Indirect);
        WindowState = FormWindowState.Minimized;
    }

    // ============================================================ блокировка запуска

    /// <summary>Игра запущена лаунчером — серверы и «Играть» недоступны.</summary>
    private bool _playing;

    /// <summary>
    /// Включает/выключает режим «игра запущена»: пока активен, список серверов
    /// и кнопка «Играть» недоступны (повторный запуск невозможен). Оверлей
    /// подсказывает свернуть/развернуть лаунчер.
    /// </summary>
    private void SetPlaying(bool playing)
    {
        _playing = playing;

        if (_rows is not null)
        {
            _rows.Enabled = !playing;

            foreach (Control card in _rows.Controls)
            {
                card.Enabled = !playing;
                card.Cursor = playing ? Cursors.Default : Cursors.Hand;
                card.Invalidate();
            }
        }

        if (_heroPlay is not null)
        {
            _heroPlay.Enabled = !playing;
            _heroPlay.Text = playing ? "▶   ИГРА ЗАПУЩЕНА" : "▶   ИГРАТЬ";
        }

        if (_heroSub is not null && playing)
        {
            _heroSub.Text = "Игра запущена. Закройте игру, чтобы вернуться к запуску.";
        }

        _playLock.Visible = playing;
        _playLock.BringToFront();
        _playLock.Invalidate();
    }

    // ============================================================ слежение за игрой

    private System.Windows.Forms.Timer? _gameWatch;
    private int _gameProcessId;

    /// <summary>Игра запущена через Steam — следим по имени процесса, а не по PID.</summary>
    private bool _watchByName;

    /// <summary>
    /// Начинает следить за игрой. При запуске через Steam возвращённый процесс —
    /// это сам Steam, а не DayZ, поэтому следим по имени процесса игры; после
    /// прямого запуска хватает конкретного PID.
    /// </summary>
    private void StartWatchingGame(int processId, bool viaSteam)
    {
        _gameProcessId = processId;
        _watchByName = viaSteam;
        _gameWatch ??= new System.Windows.Forms.Timer { Interval = 3000 };
        _gameWatch.Tick -= WatchGameTick;
        _gameWatch.Tick += WatchGameTick;
        _gameWatch.Start();
    }

    private void WatchGameTick(object? sender, EventArgs e)
    {
        if (_watchByName)
        {
            WatchByName();
            return;
        }

        if (_gameProcessId <= 0)
        {
            _gameWatch?.Stop();
            return;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(_gameProcessId);
            if (process.HasExited)
            {
                _gameWatch?.Stop();
                _gameProcessId = 0;
                OnGameExited();
            }
        }
        catch
        {
            // Процесс уже завершился.
            _gameWatch?.Stop();
            _gameProcessId = 0;
            OnGameExited();
        }
    }

    /// <summary>
    /// Слежение при запуске через Steam: игра появляется не сразу (Steam её
    /// поднимает), поэтому ждём старта с небольшим «льготным» окном, затем
    /// считаем выходом исчезновение процесса DayZ.
    /// </summary>
    private void WatchByName()
    {
        var game = GameLauncher.FindGameProcess();

        if (game is not null)
        {
            _gameProcessId = game.Id;
            _gameSawProcess = true;
            game.Dispose();
            return;
        }

        // Процесс ещё не появился (Steam только запускает игру) — ждём.
        if (!_gameSawProcess && DateTime.UtcNow - _gameLaunchAt < TimeSpan.FromMinutes(3))
        {
            return;
        }

        // Процесс был и исчез (или так и не появился) — игра закрыта/не стартовала.
        _gameWatch?.Stop();
        _gameProcessId = 0;
        _gameSawProcess = false;
        OnGameExited();
    }

    /// <summary>Момент запуска игры — для льготного окна при старте через Steam.</summary>
    private DateTime _gameLaunchAt;

    /// <summary>Видели ли процесс игры хотя бы раз за сессию слежения.</summary>
    private bool _gameSawProcess;

    /// <summary>Игра закрылась — снимаем блокировку, игрок снова может запускать.</summary>
    private void OnGameExited()
    {
        SetPlaying(false);
        UpdateHero();
    }

    /// <summary>
    /// При закрытии лаунчера предупреждаем и закрываем игру: пока игра
    /// запущена, лаунчер следит за ней, и выход из него завершает сессию.
    /// </summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // При запуске через Steam _gameProcessId — это сама игра (нашли по
        // имени), Steam закрывать нельзя. При прямом запуске PID тоже игры.
        var running = false;
        if (_watchByName)
        {
            using var game = GameLauncher.FindGameProcess();
            running = game is not null;
        }
        else if (_gameProcessId > 0)
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(_gameProcessId);
                running = !process.HasExited;
            }
            catch
            {
                running = false;
            }
        }

        if (running)
        {
            var answer = MessageBox.Show(this,
                "Игра сейчас запущена. Если закрыть лаунчер, игра тоже закроется.\n\nПродолжить?",
                "Закрытие лаунчера",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.Yes)
            {
                e.Cancel = true;
                base.OnFormClosing(e);
                return;
            }

            KillGame();
        }

        _gameProcessId = 0;
        base.OnFormClosing(e);
    }

    /// <summary>Закрывает процесс игры (по имени при запуске через Steam).</summary>
    private void KillGame()
    {
        if (_watchByName)
        {
            using var game = GameLauncher.FindGameProcess();
            try
            {
                game?.Kill();
            }
            catch
            {
                // Уже закрыта.
            }

            return;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(_gameProcessId);
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch
        {
            // Игра уже закрыта.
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

    private static string MapLabel(string? map)
    {
        var value = (map ?? "").Trim();

        // Миссия вида «dayzOffline.chernarusplus»: отбрасываем префикс.
        const string prefix = "dayzoffline.";
        if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = value[prefix.Length..];
        }

        return value.ToLowerInvariant() switch
        {
            "chernarusplus" or "chernarus" => "Черноруссия",
            "enoch" or "livonia" => "Ливония",
            "sakhal" or "sakhalexp" => "Сахалин",
            "namalsk" or "namalskplus" => "Намальск",
            "deerisle" or "deerisleexp" => "Дир-Айл",
            "takistan" or "takistanplus" => "Такистан",
            "nasdara" => "Насдара",
            "banov" => "Банов",
            "esseker" => "Эссекер",
            "chiemsee" => "Химзе",
            "valning" => "Вальнинг",
            "rostow" => "Ростов",
            "pripyat" or "nhchernobyl" => "Припять",
            "new_world" or "empty" or "test" or "" => "Черноруссия",
            _ => char.ToUpperInvariant(value[0]) + value[1..]
        };
    }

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

    /// <summary>
    /// Панель с двойной буферизацией. Нужна карточкам серверов: при
    /// периодическом опросе статуса они перерисовываются, и без буферизации
    /// заметно мерцание (сначала пустой фон, потом картинка и текст).
    /// </summary>
    private sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            UpdateStyles();
        }
    }

    /// <summary>
    /// Полупрозрачный оверлей «игра запущена»: затемняет содержимое и показывает
    /// подсказку. Пока игра идёт, список серверов и кнопки недоступны, поэтому
    /// повторно запустить игру нельзя. Клик по оверлею разворачивает лаунчер.
    /// </summary>
    private sealed class PlayLockOverlay : Control
    {
        private readonly MainForm _owner;

        public PlayLockOverlay(MainForm owner)
        {
            _owner = owner;
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            BackColor = Color.FromArgb(8, 10, 14);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(232, 8, 10, 14));

            var cx = Width / 2;
            var cy = Height / 2;

            // Крупный значок «▶» в акцентном круге.
            var r = 46;
            using (var glow = new SolidBrush(Ui.Alpha(_owner._accent, 60)))
            {
                g.FillEllipse(glow, cx - r - 14, cy - r - 60, (r + 14) * 2, (r + 14) * 2);
            }

            using (var circle = new SolidBrush(_owner._accent))
            {
                g.FillEllipse(circle, cx - r, cy - r - 46, r * 2, r * 2);
            }

            using (var play = new Font("Segoe UI", 26f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "▶", play, new Rectangle(cx - r, cy - r - 46, r * 2, r * 2),
                    Color.FromArgb(12, 12, 14),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            using (var title = new Font("Segoe UI", 18f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "Игра запущена", title,
                    new Rectangle(0, cy + 30, Width, 30), Txt,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            }

            using (var hint = new Font("Segoe UI", 10f))
            {
                TextRenderer.DrawText(g,
                    "Лаунчер свёрнут. Закройте игру — после этого снова сможете запустить её и выбрать другой сервер.\n"
                    + "Нажмите здесь, чтобы развернуть лаунчер.",
                    hint, new Rectangle(0, cy + 66, Width, 50), Txt2,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            // Разворачиваем окно, но блокировку не снимаем — игра ещё идёт.
            _owner.WindowState = FormWindowState.Normal;
            _owner.Activate();
            base.OnMouseClick(e);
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
