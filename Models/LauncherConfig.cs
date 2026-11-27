namespace DayZPulseLauncher.Models;

/// <summary>
/// Конфиг лаунчера (launcher.json), который панель DayZ Pulse собирает и
/// кладёт рядом с exe (или на сайт админа). Один лаунчер обслуживает
/// несколько серверов — их список показывается слева.
/// </summary>
public sealed class LauncherConfig
{
    public int Version { get; set; } = 2;

    /// <summary>Заголовок окна (обычно проект/сеть серверов).</summary>
    public string Title { get; set; } = "DayZ Pulse";

    public string Description { get; set; } = "";
    public string News { get; set; } = "";

    public List<ServerEntry> Servers { get; set; } = [];

    public LinksInfo Links { get; set; } = new();
    public UiInfo Ui { get; set; } = new();
    public CheckInfo Check { get; set; } = new();
}

/// <summary>Один сервер в списке лаунчера.</summary>
public sealed class ServerEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Map { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>Цвет метки в списке (HEX).</summary>
    public string Color { get; set; } = "#3fb950";

    /// <summary>Обложка карточки: URL или путь к картинке. Пусто — градиент.</summary>
    public string Cover { get; set; } = "";

    public string Connect { get; set; } = "";
    public int Port { get; set; } = 2302;
    public string Password { get; set; } = "";
    public string ExtraArguments { get; set; } = "";

    public List<ModInfo> Mods { get; set; } = [];

    /// <summary>Моды обязательны (без них не пускать).</summary>
    public bool ModsRequired { get; set; }

    /// <summary>Телеметрия конкретного сервера (у каждого свой токен).</summary>
    public TelemetryInfo Telemetry { get; set; } = new();
}

public sealed class ModInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Optional { get; set; }
}

public sealed class LinksInfo
{
    public string Website { get; set; } = "";
    public string Community { get; set; } = "";
}

public sealed class UiInfo
{
    public string Logo { get; set; } = "";
    public string Background { get; set; } = "";
    public string Accent { get; set; } = "#3fb950";
    public string DefaultName { get; set; } = "";
}

public sealed class CheckInfo
{
    public bool Enabled { get; set; }
    public bool Required { get; set; }
    public bool GameFiles { get; set; } = true;
    public bool Processes { get; set; } = true;
    public bool SystemInfo { get; set; } = true;
    public List<string> BlockedProcesses { get; set; } = [];
}

public sealed class TelemetryInfo
{
    public bool Enabled { get; set; } = true;
    public string Url { get; set; } = "";
    public string Token { get; set; } = "";
    public string ServerId { get; set; } = "";
    public bool SendMods { get; set; } = true;
    public bool SendSystemInfo { get; set; } = true;
}

/// <summary>Настройки, которые лаунчер хранит у себя (не из launcher.json).</summary>
public sealed class LocalSettings
{
    public string PlayerName { get; set; } = "";
    public string ConfigSource { get; set; } = "";
    public bool ChecksAccepted { get; set; }
    public bool TelemetryAccepted { get; set; }
    public string SteamPath { get; set; } = "";

    /// <summary>Последний выбранный сервер (id), чтобы открывать его сразу.</summary>
    public string LastServerId { get; set; } = "";
}
