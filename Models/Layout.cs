namespace DayZPulseLauncher.Models;

/// <summary>
/// Раскладка интерфейса лаунчера: экраны и блоки на них. Лаунчер рисуется по
/// этому описанию, а панель — графический конструктор, который его пишет.
///
/// Блоки обладают «зашитым» поведением (список серверов, магазин и т.д.),
/// владелец лишь расставляет их и настраивает свойства — программировать не
/// нужно. Координаты абсолютные, в пикселях рабочей области (см. Width/Height).
/// </summary>
public sealed class LayoutInfo
{
    /// <summary>Рабочая ширина холста (окно лаунчера).</summary>
    public int Width { get; set; } = 1180;

    /// <summary>Рабочая высота холста.</summary>
    public int Height { get; set; } = 720;

    public List<ScreenInfo> Screens { get; set; } = [];
}

/// <summary>Экран (пункт меню слева) и его блоки.</summary>
public sealed class ScreenInfo
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Icon { get; set; } = "";
    public List<BlockInfo> Blocks { get; set; } = [];
}

/// <summary>Один блок на экране. Тип задаёт «зашитое» поведение.</summary>
public sealed class BlockInfo
{
    public string Id { get; set; } = System.Guid.NewGuid().ToString("n");

    /// <summary>
    /// header | serverList | news | shop | support | checks | settings |
    /// serverPanel | text | image | button | spacer
    /// </summary>
    public string Type { get; set; } = "";

    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; } = 300;
    public int H { get; set; } = 120;

    /// <summary>Свойства блока (заголовок, вид, ссылка и т.п.).</summary>
    public Dictionary<string, string> Props { get; set; } = [];
}

/// <summary>Известные типы блоков и их подписи/поведение — для конструктора.</summary>
public static class BlockTypes
{
    public const string Header = "header";
    public const string Hero = "hero";
    public const string ServerList = "serverList";
    public const string News = "news";
    public const string Shop = "shop";
    public const string Support = "support";
    public const string Checks = "checks";
    public const string Settings = "settings";
    public const string ServerPanel = "serverPanel";
    public const string Text = "text";
    public const string Image = "image";
    public const string Button = "button";
    public const string Spacer = "spacer";
}
