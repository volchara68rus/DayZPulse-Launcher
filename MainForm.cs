using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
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
    private readonly Button _subscribe = new();

    private readonly Label _infoNews = new();
    private readonly LinkLabel _website = new();
    private readonly LinkLabel _community = new();

    private readonly TextBox _playerName = new();
    private readonly CheckBox _accept = new();
    private readonly TextBox _configUrl = new();
    private readonly Button _loadConfig = new();
    private readonly Label _gamePath = new();

    private readonly Label _status = new();
    private readonly Label _version = new();

    private readonly List<(Button Button, string View)> _nav = [];
    private readonly List<(Button Button, string View)> _tabButtons = [];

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
        Width = 1120;
        Height = 700;
        MinimumSize = new Size(900, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Txt;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;
        KeyPreview = true;

        BuildLayout();
        Shown += async (_, _) => await InitializeAsync();
    }

    /// <summary>Тёмная полоса заголовка окна (как у референса).</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        try
        {
            // 20 — Windows 11/10 1809+, 19 — ранние сборки 10.
            var enabled = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, 19, ref enabled, sizeof(int));
            }
        }
        catch
        {
            // Тёмная полоса не критична: останется системная.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // ================================================================== вёрстка

    private void BuildLayout()
    {
        _root = new BackdropPanel(() => _background) { Dock = DockStyle.Fill };
        Controls.Add(_root);

        BuildSidebar();
        BuildBody();
        BuildStatusBar();

        _root.Controls.Add(_body);
        _root.Controls.Add(_sidebar);
    }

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

        _cards.Dock = DockStyle.Fill;
        _cards.BackColor = Color.Transparent;
        _cards.AutoScroll = true;
        _cards.WrapContents = true;
        _cards.FlowDirection = FlowDirection.LeftToRight;
        _serversView.Controls.Add(_cards);

        _content.Controls.Add(_serversView);
    }

    private void BuildModsView()
    {
        _modsView.Dock = DockStyle.Fill;
        _modsView.BackColor = Color.Transparent;
        _modsView.Padding = new Padding(4, 10, 4, 4);

        _modsHead.Dock = DockStyle.Top;
        _modsHead.Height = 48;
        _modsHead.BackColor = Color.Transparent;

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
        _subscribe.FlatStyle = FlatStyle.Flat;
        _subscribe.FlatAppearance.BorderColor = Line;
        _subscribe.BackColor = Card2;
        _subscribe.ForeColor = Txt;
        _subscribe.Cursor = Cursors.Hand;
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

        _modsView.Controls.Add(_mods);
        _modsView.Controls.Add(_modsHead);

        _modsHead.Resize += (_, _) => _subscribe.SetBounds(_modsHead.ClientSize.Width - 232, 8, 226, 34);

        _content.Controls.Add(_modsView);
    }

    private void BuildInfoView()
    {
        _infoView.Dock = DockStyle.Fill;
        _infoView.BackColor = Color.Transparent;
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
        _settingsView.BackColor = Color.Transparent;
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
        _loadConfig.FlatStyle = FlatStyle.Flat;
        _loadConfig.FlatAppearance.BorderColor = Line;
        _loadConfig.BackColor = Card2;
        _loadConfig.ForeColor = Txt;
        _loadConfig.Cursor = Cursors.Hand;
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
    private Button CreateNavButton(string text, string view)
    {
        var button = new Button
        {
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Txt2,
            Cursor = Cursors.Hand,
            Padding = new Padding(14, 0, 0, 0),
            Font = new Font("Segoe UI", 10f)
        };

        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => ShowView(view);
        return button;
    }

    /// <summary>Вкладка над содержимым.</summary>
    private Button CreateTabButton(string text, string view)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Txt3,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };

        button.FlatAppearance.BorderSize = 0;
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

        foreach (var (button, name) in _nav)
        {
            var active = name == view;
            button.BackColor = active ? Blend(_accent, Bg, 0.78f) : Color.Transparent;
            button.ForeColor = active ? Txt : Txt2;
        }

        foreach (var (button, name) in _tabButtons)
        {
            var active = name == view;
            button.BackColor = active ? Blend(_accent, Bg, 0.7f) : Color.Transparent;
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
        const int cardWidth = 356;
        const int cardHeight = 300;

        var card = new Panel
        {
            Width = cardWidth,
            Height = cardHeight,
            BackColor = Card,
            Margin = new Padding(0, 0, 18, 18),
            Tag = server
        };

        // Обложка: градиент от цвета сервера + название карты.
        var cover = new Panel { BackColor = Card, Cursor = Cursors.Hand };
        cover.SetBounds(0, 0, cardWidth, 150);
        cover.Paint += (_, e) => PaintCover(e.Graphics, cover.ClientRectangle, server);
        cover.Click += (_, _) => SelectServer(server);
        card.Controls.Add(cover);

        var name = new Label
        {
            Text = server.Name,
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = Txt,
            BackColor = Card,
            Font = new Font("Segoe UI", 13f, FontStyle.Bold)
        };
        name.SetBounds(16, 160, cardWidth - 32, 26);
        name.Click += (_, _) => SelectServer(server);
        card.Controls.Add(name);

        var description = new Label
        {
            Text = server.Description,
            AutoSize = false,
            AutoEllipsis = true,
            ForeColor = Txt2,
            BackColor = Card
        };
        description.SetBounds(16, 188, cardWidth - 32, 20);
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
        stats.SetBounds(16, 210, cardWidth - 32, 20);
        card.Controls.Add(stats);

        var play = new Button
        {
            Text = "ИГРАТЬ",
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(12, 12, 12),
            BackColor = _accent,
            Cursor = Cursors.Hand,
            Tag = server
        };
        play.FlatAppearance.BorderSize = 0;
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

    /// <summary>Обложка карточки: градиент от цвета сервера и название карты.</summary>
    private void PaintCover(Graphics graphics, Rectangle rect, ServerEntry server)
    {
        var color = ParseColor(server.Color, _accent);

        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        using (var brush = new LinearGradientBrush(
            rect, Blend(color, Bg, 0.55f), Card, LinearGradientMode.Vertical))
        {
            graphics.FillRectangle(brush, rect);
        }

        // Название карты крупным полупрозрачным текстом.
        var label = MapLabel(server.Map).ToUpperInvariant();
        using (var font = new Font("Segoe UI", 20f, FontStyle.Bold))
        {
            var size = graphics.MeasureString(label, font);
            using var textBrush = new SolidBrush(Color.FromArgb(46, 255, 255, 255));
            graphics.DrawString(label, font, textBrush, rect.Width - size.Width - 14, rect.Height - size.Height - 6);
        }

        // Точка состояния.
        using (var dot = new SolidBrush(color))
        {
            graphics.FillEllipse(dot, 16, 16, 12, 12);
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
            var item = new ListViewItem(state.Mod.Name.Length > 0 ? state.Mod.Name : state.Mod.Id);
            item.SubItems.Add(state.Mod.Id);
            item.SubItems.Add(state.Installed ? "✓ установлен" : "нет — подписаться");
            item.ForeColor = state.Installed ? Color.FromArgb(127, 227, 154) : Color.FromArgb(233, 196, 106);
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

            // Затемнение: фон хорошо виден сверху, ниже — плотнее, чтобы
            // карточки и текст читались поверх картинки.
            using var shade = new LinearGradientBrush(
                rect,
                Color.FromArgb(120, Bg),
                Color.FromArgb(214, Bg),
                LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(shade, rect);
        }
    }
}
