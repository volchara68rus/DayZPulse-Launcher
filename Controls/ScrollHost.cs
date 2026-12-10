using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Контейнер вертикальной прокрутки со своим тонким скроллбаром: системный
/// светлый скроллбар выбивается из тёмного оформления. Внутрь кладётся одна
/// панель (<see cref="Host"/>), у которой должна быть включена автоматическая
/// высота по содержимому.
/// </summary>
public sealed class ScrollHost : Panel
{
    private Control? _inner;
    private int _offset;
    private int _contentHeight;
    private bool _dragging;
    private int _dragStartY;
    private int _dragStartOffset;
    private bool _updating;

    public ScrollHost()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        BackColor = Color.FromArgb(9, 11, 15);
        Padding = new Padding(0, 0, 10, 0);
    }

    /// <summary>Источник фона окна, если хост должен быть «прозрачным».</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AuroraBackdrop? Backdrop { get; set; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Backdrop is null)
        {
            base.OnPaintBackground(e);
            return;
        }

        var screen = PointToScreen(Point.Empty);
        var origin = Backdrop.PointToClient(screen);
        Backdrop.PaintRegion(e.Graphics, ClientRectangle, new Point(-origin.X, -origin.Y));
    }

    /// <summary>Цвет ползунка.</summary>
    public Color ThumbColor = Color.FromArgb(70, 255, 255, 255);

    /// <summary>Цвет ползунка под курсором.</summary>
    public Color ThumbHoverColor = Color.FromArgb(120, 255, 255, 255);

    /// <summary>Ширина дорожки прокрутки.</summary>
    public int TrackWidth = 8;

    private bool HasScrollbar => _contentHeight > ClientSize.Height + 1;

    private int TrackHeight => Math.Max(0, ClientSize.Height - 8);

    private int ThumbHeight => HasScrollbar
        ? Math.Max(40, (int)((float)ClientSize.Height / _contentHeight * TrackHeight))
        : TrackHeight;

    /// <summary>Кладёт внутрь прокручиваемую панель.</summary>
    public void Host(Control inner)
    {
        _inner = inner;
        inner.Location = new Point(0, 0);
        Controls.Add(inner);

        inner.Layout += (_, _) => UpdateExtent();
        inner.ControlAdded += (_, _) => UpdateExtent();
        inner.ControlRemoved += (_, _) => UpdateExtent();

        UpdateExtent();
    }

    /// <summary>Пересчитывает размер содержимого и границы прокрутки.</summary>
    private void UpdateExtent()
    {
        if (_updating || _inner is null)
        {
            return;
        }

        _updating = true;
        try
        {
            // Высота содержимого задаётся вызывающим кодом (см. LayoutCards);
            // ширину подгоняем под контейнер без учёта дорожки прокрутки.
            _contentHeight = Math.Max(_inner.Height, _inner.MinimumSize.Height);
            var maxOffset = Math.Max(0, _contentHeight - ClientSize.Height);

            if (_offset > maxOffset)
            {
                _offset = maxOffset;
            }

            _inner.Top = -_offset;
        }
        finally
        {
            _updating = false;
        }

        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Padding = new Padding(0, 0, TrackWidth + 2, 0);
        UpdateExtent();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollBy(-e.Delta / 120 * 56);
        base.OnMouseWheel(e);
    }

    /// <summary>Прокрутка на указанное число пикселей (может быть отрицательным).</summary>
    public void ScrollBy(int delta)
    {
        if (!HasScrollbar)
        {
            return;
        }

        var maxOffset = Math.Max(0, _contentHeight - ClientSize.Height);
        var next = Math.Clamp(_offset + delta, 0, maxOffset);

        if (next == _offset)
        {
            return;
        }

        _offset = next;
        if (_inner is not null)
        {
            _inner.Top = -_offset;
        }

        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (HasScrollbar && e.Button == MouseButtons.Left &&
            e.X >= ClientSize.Width - TrackWidth - 2)
        {
            var top = ThumbTop();
            var bottom = top + ThumbHeight;

            if (e.Y >= top && e.Y <= bottom)
            {
                _dragging = true;
                _dragStartY = e.Y;
                _dragStartOffset = _offset;
            }
            else
            {
                // Клик по дорожке — прокрутка на страницу.
                ScrollBy(e.Y < top ? -ClientSize.Height : ClientSize.Height);
            }
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging && HasScrollbar)
        {
            var maxOffset = Math.Max(0, _contentHeight - ClientSize.Height);
            var maxThumbTop = Math.Max(1, TrackHeight - ThumbHeight);
            var delta = (e.Y - _dragStartY) * maxOffset / maxThumbTop;
            _offset = Math.Clamp(_dragStartOffset + delta, 0, maxOffset);

            if (_inner is not null)
            {
                _inner.Top = -_offset;
            }

            Invalidate();
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _dragging = false;
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        if (!HasScrollbar)
        {
            return;
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var x = ClientSize.Width - TrackWidth - 1;
        var y = 4 + ThumbTop();
        var h = ThumbHeight;

        using var path = RoundedRect(new Rectangle(x, y, TrackWidth, h), TrackWidth / 2);
        using var brush = new SolidBrush(_dragging ? ThumbHoverColor : ThumbColor);
        g.FillPath(brush, path);
    }

    private int ThumbTop()
    {
        if (!HasScrollbar)
        {
            return 0;
        }

        var maxOffset = Math.Max(1, _contentHeight - ClientSize.Height);
        var maxThumbTop = Math.Max(1, TrackHeight - ThumbHeight);
        return _offset * maxThumbTop / maxOffset;
    }

    private static GraphicsPath RoundedRect(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
