using System.Diagnostics;
using DayZPulseLauncher.Models;
using DayZPulseLauncher.Services;

namespace DayZPulseLauncher;

/// <summary>
/// Главное окно лаунчера: конфиг сервера, список модов, кнопка «Играть».
/// Панель DayZ Pulse — редактор launcher.json, который это окно читает.
/// </summary>
public sealed class MainForm : Form
{
    private readonly TextBox _configUrl = new();
    private readonly Button _loadButton = new();
    private readonly TextBox _playerName = new();
    private readonly Label _title = new();
    private readonly Label _description = new();
    private readonly Label _status = new();
    private readonly ListView _mods = new();
    private readonly Button _playButton = new();
    private readonly Button _missingButton = new();
    private readonly LinkLabel _website = new();
    private readonly LinkLabel _community = new();
    private readonly CheckBox _acceptChecks = new();

    private LauncherConfig? _config;
    private LocalSettings _settings = new();
    private string _workshopRoot = "";
    private string _gameExe = "";

    public MainForm()
    {
        Text = "DayZ Pulse Launcher";
        Width = 720;
        Height = 560;
        MinimumSize = new Size(620, 480);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(16, 22, 29);
        ForeColor = Color.FromArgb(230, 237, 243);
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();
        Shown += async (_, _) => await InitializeAsync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 7
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // конфиг
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // заголовок
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // ник
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // моды
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // согласия
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // кнопки
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // статус/ссылки

        // Адрес конфига.
        var configRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        configRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        configRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _configUrl.Dock = DockStyle.Fill;
        _configUrl.PlaceholderText = "https://ваш-сайт/launcher.json";
        _loadButton.Text = "Загрузить";
        _loadButton.AutoSize = true;
        _loadButton.Click += async (_, _) => await LoadConfigAsync();
        configRow.Controls.Add(_configUrl, 0, 0);
        configRow.Controls.Add(_loadButton, 1, 0);
        root.Controls.Add(configRow, 0, 0);

        // Заголовок/описание.
        var head = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        _title.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
        _title.AutoSize = true;
        _description.ForeColor = Color.FromArgb(147, 161, 177);
        _description.AutoSize = true;
        head.Controls.Add(_title);
        head.Controls.Add(_description);
        root.Controls.Add(head, 0, 1);

        // Ник.
        var nameRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nameRow.Controls.Add(new Label { Text = "Ник в игре:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _playerName.Dock = DockStyle.Fill;
        _playerName.MaxLength = 32;
        nameRow.Controls.Add(_playerName, 1, 0);
        root.Controls.Add(nameRow, 0, 2);

        // Моды.
        _mods.Dock = DockStyle.Fill;
        _mods.View = View.Details;
        _mods.FullRowSelect = true;
        _mods.Columns.Add("Мод", 320);
        _mods.Columns.Add("ID", 120);
        _mods.Columns.Add("Состояние", 140);
        _mods.BackColor = Color.FromArgb(12, 18, 24);
        _mods.ForeColor = Color.FromArgb(230, 237, 243);
        _mods.Visible = true;
        root.Controls.Add(_mods, 0, 3);

        // Согласие на проверки.
        _acceptChecks.Text = "Согласен на клиентские проверки (процессы, система)";
        _acceptChecks.AutoSize = true;
        _acceptChecks.ForeColor = Color.FromArgb(147, 161, 177);
        root.Controls.Add(_acceptChecks, 0, 4);

        // Кнопки.
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        _playButton.Text = "Играть";
        _playButton.AutoSize = true;
        _playButton.Padding = new Padding(18, 8, 18, 8);
        _playButton.BackColor = Color.FromArgb(63, 185, 80);
        _playButton.ForeColor = Color.Black;
        _playButton.FlatStyle = FlatStyle.Flat;
        _playButton.Click += async (_, _) => await PlayAsync();

        _missingButton.Text = "Подписаться на недостающие моды в Steam";
        _missingButton.AutoSize = true;
        _missingButton.Click += (_, _) => OpenMissingInSteam();

        buttons.Controls.Add(_playButton);
        buttons.Controls.Add(_missingButton);
        root.Controls.Add(buttons, 0, 5);

        // Статус и ссылки.
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _status.Dock = DockStyle.Fill;
        _status.ForeColor = Color.FromArgb(147, 161, 177);
        _status.AutoSize = true;

        var links = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        _website.Text = "Сайт";
        _website.LinkColor = Color.FromArgb(121, 184, 255);
        _website.AutoSize = true;
        _website.LinkClicked += (_, _) => OpenUrl(_config?.Links.Website);
        _community.Text = "Сообщество";
        _community.LinkColor = Color.FromArgb(121, 184, 255);
        _community.AutoSize = true;
        _community.LinkClicked += (_, _) => OpenUrl(_config?.Links.Community);
        links.Controls.Add(_website);
        links.Controls.Add(new Label { Text = "·", AutoSize = true });
        links.Controls.Add(_community);

        footer.Controls.Add(_status, 0, 0);
        footer.Controls.Add(links, 1, 0);
        root.Controls.Add(footer, 0, 6);

        Controls.Add(root);
    }

    private async Task InitializeAsync()
    {
        _settings = ConfigLoader.LoadSettings();
        _configUrl.Text = _settings.ConfigSource;
        _playerName.Text = _settings.PlayerName;
        _acceptChecks.Checked = _settings.ChecksAccepted;

        var steam = SteamLocator.Locate(_settings.SteamPath);

        if (steam is null || steam.Error is not null)
        {
            SetStatus("⚠ " + (steam?.Error ?? "Steam/DayZ не найдены. Укажите путь в настройках."));
        }
        else
        {
            _gameExe = SteamLocator.FindGameExe(steam.DayZDirectory) ?? "";
            _workshopRoot = steam.WorkshopDayZ;

            if (_gameExe.Length == 0)
            {
                SetStatus("⚠ Не найден DayZ_x64.exe в " + steam.DayZDirectory);
            }
        }

        // Если есть сохранённый конфиг — читаем сразу.
        if (!string.IsNullOrWhiteSpace(_settings.ConfigSource))
        {
            await LoadConfigAsync();
        }
        else
        {
            SetStatus("Укажите адрес launcher.json — его выдаёт админ сервера.");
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
        _loadButton.Enabled = false;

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

            SetStatus(error ?? $"Конфиг загружен: {config.Title}");
        }
        finally
        {
            _loadButton.Enabled = true;
        }
    }

    private void ApplyConfig(LauncherConfig config)
    {
        _title.Text = config.Title;
        _description.Text = config.Description;

        if (_playerName.Text.Length == 0)
        {
            _playerName.Text = config.Server.DefaultName;
        }

        // Моды.
        _mods.Items.Clear();

        if (config.Mods.Count > 0 && _workshopRoot.Length > 0)
        {
            var states = ModResolver.Resolve(config.Mods, _workshopRoot);

            foreach (var state in states)
            {
                var item = new ListViewItem(state.Mod.Name.Length > 0 ? state.Mod.Name : state.Mod.Id);
                item.SubItems.Add(state.Mod.Id);
                item.SubItems.Add(state.Installed ? "установлен" : "нет (подписаться)");
                item.ForeColor = state.Installed
                    ? Color.FromArgb(127, 227, 154)
                    : Color.FromArgb(233, 196, 106);
                _mods.Items.Add(item);
            }

            var missing = ModResolver.Missing(states).Count;
            _missingButton.Enabled = missing > 0;
        }
        else
        {
            _missingButton.Enabled = false;
            var item = new ListViewItem("(моды не заданы)");
            _mods.Items.Add(item);
        }

        // Согласие: если проверки обязательны — требуем галочку.
        _acceptChecks.Enabled = config.Check.Enabled;
        _acceptChecks.Checked = _settings.ChecksAccepted || !config.Check.Required;
    }

    private async Task PlayAsync()
    {
        if (_config is null)
        {
            SetStatus("Сначала загрузите конфиг.");
            return;
        }

        if (_gameExe.Length == 0)
        {
            SetStatus("⚠ DayZ не найден. Установите игру через Steam.");
            return;
        }

        // Согласие на проверки.
        if (_config.Check.Enabled && _config.Check.Required && !_acceptChecks.Checked)
        {
            SetStatus("⚠ Нужно согласие на проверки, чтобы играть.");
            return;
        }

        var name = _playerName.Text.Trim();
        _settings.PlayerName = name;
        _settings.ChecksAccepted = _acceptChecks.Checked;
        _settings.SteamPath = "";
        ConfigLoader.SaveSettings(_settings);

        // Моды.
        var states = _workshopRoot.Length > 0
            ? ModResolver.Resolve(_config.Mods, _workshopRoot)
            : [];

        var missing = ModResolver.Missing(states);

        if (missing.Count > 0 && _config.ModsRequired)
        {
            SetStatus($"⚠ Не хватает модов: {missing.Count}. Нажмите «Подписаться…».");
            return;
        }

        var modArgument = ModResolver.BuildModArgument(states);

        _playButton.Enabled = false;
        SetStatus("Проверки и отправка телеметрии…");

        try
        {
            await new TelemetryService().ReportAsync(_config, "launch", [.. states.Where(s => s.Installed).Select(s => s.Mod.Id)], _settings);
        }
        catch
        {
            // Телеметрия не должна мешать запуску.
        }

        SetStatus("Запуск DayZ…");
        var result = GameLauncher.Launch(_config, _gameExe, modArgument, name);

        if (result.Started)
        {
            SetStatus($"Игра запущена (PID {result.ProcessId}). Хорошей игры!");
        }
        else
        {
            SetStatus("⚠ Не удалось запустить: " + result.Error);
        }

        _playButton.Enabled = true;
    }

    private void OpenMissingInSteam()
    {
        if (_config is null || _workshopRoot.Length == 0)
        {
            return;
        }

        foreach (var state in ModResolver.Missing(ModResolver.Resolve(_config.Mods, _workshopRoot)))
        {
            ModResolver.OpenInSteam(state.Mod.Id);
        }

        SetStatus("Открыты страницы модов в Steam — подпишитесь и нажмите «Играть» снова.");
    }

    private void SetStatus(string text) => _status.Text = text;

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
}
