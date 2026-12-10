using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// «Стеклянная» карточка: рисует фон окна в своей области, а поверх —
/// полупрозрачную заливку, светлую кромку, мягкую тень и необязательное
/// свечение в акцентном цвете. Фон рисуется явно, потому что в WinForms
/// полупрозрачная панель иначе компонуется с «пустым» буфером и темнит окно.
/// </summary>
public sealed class GlassPanel : Panel
{
    public GlassPanel(AuroraBackdrop? backdrop = null)
    {
        Backdrop = backdrop;
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Color.FromArgb(9, 11, 15);
        backdrop?.RegisterSurface(this);
    }

    /// <summary>Источник фона окна.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AuroraBackdrop? Backdrop { get; set; }

    /// <summary>Радиус скругления.</summary>
    public int Radius = 14;

    /// <summary>Цвет заливки (с прозрачностью).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Fill = Color.FromArgb(196, 18, 22, 29);

    /// <summary>Цвет рамки.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Border = Color.FromArgb(38, 255, 255, 255);

    /// <summary>Сила свечения вокруг (0 — без свечения).</summary>
    public int GlowStrength;

    /// <summary>Цвет свечения.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GlowColor = Color.Empty;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Сначала — фон окна (аврора) в области карточки.
        if (Backdrop is not null)
        {
            var screen = PointToScreen(Point.Empty);
            var origin = Backdrop.PointToClient(screen);
            Backdrop.PaintRegion(g, ClientRectangle, new Point(-origin.X, -origin.Y));
        }
        else
        {
            using var back = new SolidBrush(BackColor);
            g.FillRectangle(back, ClientRectangle);
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        if (GlowStrength > 0 && GlowColor != Color.Empty)
        {
            // Свечение рисуем строго внутри карточки: иначе оно «залипает» на
            // соседних панелях, которые перерисовываются не каждый кадр.
            var state = g.Save();
            g.SetClip(rect, CombineMode.Intersect);
            Ui.Glow(g, rect, Radius, GlowColor, GlowStrength, 12);
            g.Restore(state);
        }

        using (var path = Ui.Round(rect, Radius))
        using (var brush = new SolidBrush(Fill))
        {
            g.FillPath(brush, path);
        }

        using (var path = Ui.Round(rect, Radius))
        using (var pen = new Pen(Border, 1))
        {
            g.DrawPath(pen, path);
        }

        if (Height > 2)
        {
            using var highlight = new LinearGradientBrush(
                new Rectangle(0, 0, Width, 2), Color.FromArgb(46, Color.White), Color.FromArgb(0, Color.White),
                LinearGradientMode.Vertical);
            g.FillRectangle(highlight, 1, 1, Width - 2, 1);
        }
    }
}

/// <summary>Пилюля-бейдж: маленькая скруглённая плашка с текстом и точкой.</summary>
public sealed class StatusPill : Control
{
    public StatusPill()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor,
            true);

        BackColor = Color.Transparent;
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
    }

    /// <summary>Цвет точки и рамки.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; } = Color.FromArgb(63, 185, 80);

    /// <summary>Показывать пульсирующую точку.</summary>
    public bool Dot = true;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);

        using (var path = Ui.Round(rect, Height / 2))
        using (var brush = new SolidBrush(Ui.Alpha(Accent, 34)))
        {
            g.FillPath(brush, path);
        }

        using (var path = Ui.Round(rect, Height / 2))
        using (var pen = new Pen(Ui.Alpha(Accent, 110), 1))
        {
            g.DrawPath(pen, path);
        }

        var left = 10;
        if (Dot)
        {
            using var dot = new SolidBrush(Accent);
            g.FillEllipse(dot, left, Height / 2 - 3, 6, 6);
            left += 12;
        }

        TextRenderer.DrawText(g, Text, Font,
            new Rectangle(left, 0, Width - left - 8, Height), Accent,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}
