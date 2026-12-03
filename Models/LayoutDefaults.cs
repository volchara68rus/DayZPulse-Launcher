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
        var layout = new LayoutInfo { Width = 980, Height = 664 };

        Screen(layout, "servers", "Серверы", "🖧",
            Block(BlockTypes.Header, 0, 0, 980, 56),
            Block(BlockTypes.ServerList, 20, 72, 940, 572));

        Screen(layout, "update", "Обновление", "⭳",
            Block(BlockTypes.Header, 0, 0, 980, 56),
            Block(BlockTypes.Checks, 20, 72, 940, 572));

        Screen(layout, "shop", "Магазин", "🛒",
            Block(BlockTypes.Header, 0, 0, 980, 56),
            Block(BlockTypes.Shop, 20, 72, 940, 572));

        Screen(layout, "settings", "Настройки", "⚙",
            Block(BlockTypes.Header, 0, 0, 980, 56),
            Block(BlockTypes.Settings, 20, 72, 940, 572));

        Screen(layout, "support", "Поддержка", "☎",
            Block(BlockTypes.Header, 0, 0, 980, 56),
            Block(BlockTypes.Support, 20, 72, 940, 572));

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
