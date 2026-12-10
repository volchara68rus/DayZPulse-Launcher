using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Кнопка с неоновым свечением: по умолчанию акцентная заливка с глоу, при
/// наведении — блик и усиленное свечение, при нажатии — затемнение. Если
/// включить <see cref="Ghost"/>, это тихая кнопка со стеклянным фоном и рамкой.
/// Свечение анимируется таймером (плавное «дыхание»).
/// </summary>
public sealed class GlowButton : Control
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private float _phase;

    private bool _hover;
    private bool _down;

    public GlowButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Color.Transparent;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 11f, FontStyle.Bold);
        Cursor = Cursors.Hand;
        TabStop = false;
        Size = new Size(200, 48);
        Accent = Color.FromArgb(63, 185, 80);
    }

    /// <summary>Акцентный цвет кнопки.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Accent { get; set; }

    /// <summary>Радиус скругления.</summary>
    public int Radius = 12;

    /// <summary>Интенсивность свечения (0–100).</summary>
    public int GlowStrength = 60;

    /// <summary>Тихая кнопка: стеклянный фон вместо акцентной заливки.</summary>
    public bool Ghost;

    /// <summary>Прозрачность фона под кнопкой (для стеклянного вида).</summary>
    public int FillAlpha = 255;

    /// <summary>Внутренний отступ: место под свечение вокруг кнопки.</summary>
    public int Pad = 12;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(Pad, Pad, Math.Max(1, Width - 1 - Pad * 2), Math.Max(1, Height - 1 - Pad * 2));

        var pulse = 0.75f + 0.25f * (float)Math.Sin(_phase);

        if (!Ghost)
        {
            // Неоновая заливка + мягкое свечение вокруг.
            Ui.Glow(g, rect, Radius, Accent, (int)(GlowStrength * pulse * (_hover ? 1.35f : 1f)), Pad + 2);

            using var fillPath = Ui.Round(rect, Radius);
            using (var brush = new LinearGradientBrush(
                rect,
                Ui.Blend(Accent, Color.White, _hover ? 0.22f : 0.10f),
                Ui.Blend(Accent, Color.Black, _down ? 0.18f : 0.06f),
                LinearGradientMode.Vertical))
            {
                g.FillPath(brush, fillPath);
            }

            if (_hover)
            {
                using var shine = new LinearGradientBrush(
                    rect, Color.FromArgb(70, Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Horizontal);
                using var glowPath = Ui.Round(rect, Radius);
                g.FillPath(shine, glowPath);
            }

            var textColor = Color.FromArgb(12, 12, 14);
            DrawText(g, rect, Enabled ? textColor : Color.FromArgb(120, textColor));
        }
        else
        {
            var fill = _down
                ? Color.FromArgb(90, Color.White)
                : _hover
                    ? Color.FromArgb(46, Color.White)
                    : Color.FromArgb(24, Color.White);

            using (var path = Ui.Round(rect, Radius))
            using (var brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
            }

            if (_hover)
            {
                using var path = Ui.Round(rect, Radius);
                using var pen = new Pen(Ui.Alpha(Accent, 150), 1);
                g.DrawPath(pen, path);
            }

            DrawText(g, rect, Enabled ? ForeColor : Ui.Alpha(ForeColor, 110));
        }
    }

    private void DrawText(Graphics g, Rectangle rect, Color color)
    {
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        TextRenderer.DrawText(g, Text, Font, rect, color, flags);
    }

    /// <summary>Запускает или останавливает анимацию свечения.</summary>
    public void SetAnimated(bool animated)
    {
        if (animated)
        {
            _timer.Tick -= OnTick;
            _timer.Tick += OnTick;
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _phase += 0.12f;
        if (_phase > MathF.PI * 2)
        {
            _phase -= MathF.PI * 2;
        }

        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _down = true;
            Invalidate();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _down = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
