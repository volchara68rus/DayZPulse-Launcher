using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Кнопка, нарисованная целиком вручную: без системной рамки, с подсветкой при
/// наведении и «нажатии» и скруглёнными углами. Обычный WinForms <see cref="Button"/>
/// даже с Flat-стилем проступает светлой рамкой и выдаёт «родной» вид.
/// </summary>
public sealed class FlatButton : Control
{
    private bool _hover;
    private bool _down;
    private bool _selected;

    public FlatButton()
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
        Font = new Font("Segoe UI", 9.5f);
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    // Настройки стиля — поля, а не свойства: так конструктор WinForms не
    // пытается их сериализовать, а инициализатор объекта ими пользуется.

    /// <summary>Радиус скругления углов.</summary>
    public int Radius = 8;

    /// <summary>Заливка при наведении (прозрачная — не подсвечивать).</summary>
    public Color HoverBack = Color.Transparent;

    /// <summary>Заливка при нажатии.</summary>
    public Color DownBack = Color.Transparent;

    /// <summary>Заливка выбранного состояния (используется вызывающим кодом).</summary>
    public Color SelectedBack = Color.Transparent;

    /// <summary>Цвет рамки (прозрачная — без рамки).</summary>
    public Color BorderColor = Color.Transparent;

    /// <summary>Толщина рамки в пикселях.</summary>
    public int BorderSize = 1;

    /// <summary>Выравнивание текста.</summary>
    public ContentAlignment TextAlign = ContentAlignment.MiddleCenter;

    /// <summary>Отступ текста слева (для пунктов меню с иконкой).</summary>
    public int TextPadding = 12;

    /// <summary>Выбрана ли кнопка (например, активная вкладка).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }

            _selected = value;
            Invalidate();
        }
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width, Height);

        // Фон: выбранное → нажатие → наведение → обычный BackColor.
        var fill = _selected && SelectedBack.A > 0 ? SelectedBack
            : _down && DownBack.A > 0 ? DownBack
            : _hover && HoverBack.A > 0 ? HoverBack
            : BackColor;

        if (fill.A > 0)
        {
            using var path = RoundPath(rect, Radius);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }

        if (BorderColor.A > 0)
        {
            using var path = RoundPath(rect, Radius);
            using var pen = new Pen(BorderColor, BorderSize);
            g.DrawPath(pen, path);
        }

        if (Text.Length > 0)
        {
            var color = Enabled ? ForeColor : Color.FromArgb(110, ForeColor);
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

            flags |= TextAlign switch
            {
                ContentAlignment.MiddleLeft => TextFormatFlags.Left,
                ContentAlignment.MiddleRight => TextFormatFlags.Right,
                _ => TextFormatFlags.HorizontalCenter
            };

            var left = TextAlign == ContentAlignment.MiddleLeft ? TextPadding : 4;
            var textRect = new Rectangle(left, 0, Math.Max(0, Width - left - 4), Height);

            TextRenderer.DrawText(g, Text, Font, textRect, color, flags);
        }
    }

    private static GraphicsPath RoundPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var r = Math.Max(0, Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2));
        var d = r * 2;

        if (d <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }

        // Внутренняя область: чтобы рамка не срезалась краем контрола.
        var b = new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1);

        path.AddArc(b.X, b.Y, d, d, 180, 90);
        path.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
        path.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
