namespace DayZPulseLauncher.Models;

/// <summary>
/// Онлайн-конфиг с панели (эндпоинт <c>/launcher/config</c>). Лаунчер тянет его
/// при запуске, чтобы список серверов, новости, магазин, поддержка и оформление
/// совпадали с панелью без пересборки exe. Токены и служебные поля сюда не
/// приходят — только публичный контент.
/// </summary>
public sealed class LiveConfig
{
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool ShowSubtitle { get; set; }
    public string Accent { get; set; } = "";
    public string Background { get; set; } = "";
    public string Logo { get; set; } = "";
    public string DefaultName { get; set; } = "";

    public LiveLinks Links { get; set; } = new();
    public List<NewsItem> News { get; set; } = [];
    public LiveShop Shop { get; set; } = new();
    public LiveSupport Support { get; set; } = new();
    public List<ServerEntry> Servers { get; set; } = [];
}

/// <summary>Статус сервера с панели (<c>/launcher/status</c>).</summary>
public sealed class ServerStatus
{
    public string Id { get; set; } = "";
    public bool Online { get; set; }
    public int Players { get; set; }
}

/// <summary>Ответ эндпоинта статуса: набор серверов.</summary>
public sealed class ServerStatusResponse
{
    public List<ServerStatus> Servers { get; set; } = [];
}

public sealed class LiveLinks
{
    public string Website { get; set; } = "";
    public string Community { get; set; } = "";
}

public sealed class LiveShop
{
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";
    public List<ShopItem> Items { get; set; } = [];
}

public sealed class LiveSupport
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Discord { get; set; } = "";
    public string Website { get; set; } = "";
    public string Donate { get; set; } = "";
}
