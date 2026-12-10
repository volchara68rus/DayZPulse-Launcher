using System.Drawing.Drawing2D;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Мелкие помощники рисования для «неонового» оформления лаунчера: смешение
/// цветов, скруглённые пути и мягкое свечение (glow). Свечение — это несколько
/// расширяющихся скруглённых прямоугольников с убывающей прозрачностью: так
/// достигается «неон» без реального размытия (его в GDI+ нет).
/// </summary>
public static class Ui
{
    /// <summary>Смешивает два цвета: t=0 → a, t=1 → b.</summary>
    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.R * (1 - t) + b.R * t),
            (int)(a.G * (1 - t) + b.G * t),
            (int)(a.B * (1 - t) + b.B * t));
    }

    /// <summary>Цвет с заданной прозрачностью (0–255).</summary>
    public static Color Alpha(Color color, int alpha) =>
        Color.FromArgb(Math.Clamp(alpha, 0, 255), color);

    /// <summary>Разбирает HEX-цвет (#RRGGBB). Некорректный — fallback.</summary>
    public static Color ParseHex(string? hex, Color fallback)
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

    /// <summary>Путь со скруглёнными углами по прямоугольнику.</summary>
    public static GraphicsPath Round(Rectangle rect, int radius)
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

    /// <summary>
    /// Рисует мягкое свечение вокруг прямоугольника. <paramref name="strength"/>
    /// (0–100) задаёт интенсивность, <paramref name="spread"/> — на сколько
    /// пикселей свечение выходит за границы.
    /// </summary>
    public static void Glow(Graphics g, Rectangle rect, int radius, Color color, int strength, int spread = 14)
    {
        if (strength <= 0)
        {
            return;
        }

        var layers = 5;
        var alpha0 = (int)(strength * 2.55f / layers * 2.4f);

        for (var i = layers; i >= 1; i--)
        {
            var grow = spread * i / layers;
            var a = Math.Clamp(alpha0 / i, 0, 255);
            if (a <= 0)
            {
                continue;
            }

            var r = new Rectangle(rect.X - grow, rect.Y - grow, rect.Width + grow * 2, rect.Height + grow * 2);
            using var path = Round(r, radius + grow);
            using var brush = new SolidBrush(Alpha(color, a));
            g.FillPath(brush, path);
        }
    }
}
