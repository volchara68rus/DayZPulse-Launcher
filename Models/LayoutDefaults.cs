namespace DayZPulseLauncher.Models;

/// <summary>
/// Встроенная раскладка по умолчанию: повторяет привычный вид лаунчера.
/// Используется, когда владелец ещё не собрал свою раскладку в конструкторе
/// панели (в конфиге нет <see cref="LauncherConfig.Layout"/>).
///
/// Координаты блоков — в рабочей области (справа от меню, под полосой окна).
/// </summary>
public static class LayoutDefaults
{
    /// <summary>Собирает раскладку по умолчанию (экраны и блоки).</summary>
    public static LayoutInfo Create()
    {
        // Координаты — в области контента (окно минус верхняя полоса).
        var layout = new LayoutInfo { Width = 1180, Height = 656 };

        Screen(layout, "servers", "Серверы", "▤",
            Block(BlockTypes.Hero, 30, 24, 1120, 196),
            Block(BlockTypes.ServerList, 30, 240, 1120, 392));

        Screen(layout, "news", "Новости", "📰",
            Block(BlockTypes.News, 30, 24, 1120, 608));

        Screen(layout, "update", "Обновление", "⭳",
            Block(BlockTypes.Checks, 30, 24, 1120, 608));

        Screen(layout, "shop", "Магазин", "🛒",
            Block(BlockTypes.Shop, 30, 24, 1120, 608));

        Screen(layout, "support", "Поддержка", "☎",
            Block(BlockTypes.Support, 30, 24, 1120, 608));

        Screen(layout, "settings", "Настройки", "⚙",
            Block(BlockTypes.Settings, 30, 24, 1120, 740));

        return layout;
    }

    private static void Screen(LayoutInfo layout, string id, string title, string icon, params BlockInfo[] blocks)
    {
        var screen = new ScreenInfo { Id = id, Title = title, Icon = icon };
        screen.Blocks.AddRange(blocks);
        layout.Screens.Add(screen);
    }

    private static BlockInfo Block(string type, int x, int y, int w, int h) => new()
    {
        Type = type,
        X = x,
        Y = y,
        W = w,
        H = h
    };
}
