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

    /// <summary>Показывать подзаголовок под названием проекта в верхней полосе.</summary>
    public bool ShowSubtitle { get; set; }

    /// <summary>Новости в формате Markdown (старое поле, для совместимости).</summary>
    public string News { get; set; } = "";

    /// <summary>
    /// Адрес ленты новостей на панели: лаунчер тянет её онлайн, чтобы правки
    /// в панели сразу видели игроки. Пусто — берутся вшитые newsItems.
    /// </summary>
    public string NewsUrl { get; set; } = "";

    /// <summary>
    /// Адрес публичного конфига лаунчера на панели (серверы, новости, магазин,
    /// поддержка). Лаунчер тянет его онлайн. Пусто — только вшитые данные.
    /// </summary>
    public string ConfigUrl { get; set; } = "";

    /// <summary>Адрес приёма обращений в поддержку (тикеты). Пусто — выключено.</summary>
    public string TicketUrl { get; set; } = "";

    /// <summary>Адрес онлайн-статуса серверов. Пусто — точки статуса не опрашиваются.</summary>
    public string StatusUrl { get; set; } = "";

    /// <summary>Список новостей проекта: заголовок, дата, текст, картинка.</summary>
    public List<NewsItem> NewsItems { get; set; } = [];
    public List<ServerEntry> Servers { get; set; } = [];

    public LinksInfo Links { get; set; } = new();
    public UiInfo Ui { get; set; } = new();
    public CheckInfo Check { get; set; } = new();

    /// <summary>Магазин сервера (товары/услуги). Пусто — раздел показывается заглушкой.</summary>
    public ShopInfo Shop { get; set; } = new();

    /// <summary>Контакты поддержки. Пусто — берутся из Links.</summary>
    public SupportInfo Support { get; set; } = new();

    /// <summary>
    /// Раскладка интерфейса (экраны и блоки). Пусто — лаунчер рисует
    /// встроенную раскладку по умолчанию (см. LayoutDefaults).
    /// </summary>
    public LayoutInfo? Layout { get; set; }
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

    /// <summary>Сервер известен панели (есть в реестре). false — статус неизвестен.</summary>
    public bool Known { get; set; }

    /// <summary>Сервер запущен по данным панели (для точки онлайн в списке).</summary>
    public bool Online { get; set; }

    /// <summary>Сколько игроков сейчас на сервере (по данным панели).</summary>
    public int Players { get; set; }

    public List<ModInfo> Mods { get; set; } = [];

    /// <summary>Моды обязательны (без них не пускать).</summary>
    public bool ModsRequired { get; set; }

    /// <summary>Телеметрия конкретного сервера (у каждого свой токен).</summary>
    public TelemetryInfo Telemetry { get; set; } = new();
}

public sealed class NewsItem
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Date { get; set; } = "";
    public string Tag { get; set; } = "";
    public string Image { get; set; } = "";
    public bool Pinned { get; set; }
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

/// <summary>Раздел «Магазин»: набор товаров/услуг проекта.</summary>
public sealed class ShopInfo
{
    public string Title { get; set; } = "Магазин сервера";
    public string Note { get; set; } = "";
    public List<ShopItem> Items { get; set; } = [];
}

public sealed class ShopItem
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Price { get; set; } = "";
    public string Image { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>Контакты поддержки проекта.</summary>
public sealed class SupportInfo
{
    public string Title { get; set; } = "Поддержка";
    public string Text { get; set; } = "";
    public string Discord { get; set; } = "";
    public string Website { get; set; } = "";
    public string Donate { get; set; } = "";
}

public sealed class UiInfo
{
    public string Logo { get; set; } = "";
    public string Background { get; set; } = "";
    public string Accent { get; set; } = "#3fb950";
    public string DefaultName { get; set; } = "";
}

/// <summary>
/// Проверки клиента перед запуском: целостность файлов, процессы и
/// требование связи с панелью.
/// </summary>
public sealed class CheckInfo
{
    public bool Enabled { get; set; }
    public bool Required { get; set; }
    public bool GameFiles { get; set; } = true;
    public bool Processes { get; set; } = true;
    public bool SystemInfo { get; set; } = true;

    /// <summary>
    /// Требовать связь с панелью перед запуском. Нет интернета/панель
    /// недоступна — игрока не пускаем (иначе он зайдёт в обход проверок).
    /// </summary>
    public bool RequireOnline { get; set; }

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
    public bool ChecksAccepted { get; set; }
    public bool TelemetryAccepted { get; set; }
    public string SteamPath { get; set; } = "";

    /// <summary>Последний выбранный сервер (id), чтобы открывать его сразу.</summary>
    public string LastServerId { get; set; } = "";

    /// <summary>Свои аргументы запуска DayZ (добавляются к серверным).</summary>
    public string ExtraArguments { get; set; } = "";

    /// <summary>Свой акцентный цвет поверх настроек панели (пусто — из панели).</summary>
    public string AccentOverride { get; set; } = "";
}
