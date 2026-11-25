using System.Text.Json.Serialization;

namespace DayZPulseLauncher.Models;

/// <summary>
/// Конфиг лаунчера (launcher.json), который админ кладёт на свой сайт рядом
/// с самим лаунчером. Панель DayZ Pulse — редактор этого файла.
/// </summary>
public sealed class LauncherConfig
{
    public int Version { get; set; } = 1;
    public string Title { get; set; } = "DayZ Server";
    public string Description { get; set; } = "";
    public string News { get; set; } = "";

    public ServerInfo Server { get; set; } = new();
    public List<ModInfo> Mods { get; set; } = [];

    /// <summary>Моды обязательны (не пускать без полного набора).</summary>
    public bool ModsRequired { get; set; }

    public LinksInfo Links { get; set; } = new();
    public UiInfo Ui { get; set; } = new();
    public CheckInfo Check { get; set; } = new();
    public TelemetryInfo Telemetry { get; set; } = new();
}

public sealed class ServerInfo
{
    public string Connect { get; set; } = "";
    public int Port { get; set; } = 2302;
    public string Password { get; set; } = "";
    public string DefaultName { get; set; } = "";
    public string ExtraArguments { get; set; } = "";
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
    /// <summary>Ник игрока, под которым он заходит.</summary>
    public string PlayerName { get; set; } = "";

    /// <summary>Адрес launcher.json (или локальный путь).</summary>
    public string ConfigSource { get; set; } = "";

    /// <summary>Согласие на клиентские проверки (показываем чекбокс при первом запуске).</summary>
    public bool ChecksAccepted { get; set; }

    /// <summary>Согласие на отправку телеметрии.</summary>
    public bool TelemetryAccepted { get; set; }

    public string SteamPath { get; set; } = "";
}
