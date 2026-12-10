using System.Drawing.Drawing2D;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Фон окна: глубокий градиент и мягкие световые пятна («аврора») в акцентном
/// цвете. Если задана картинка, она рисуется поверх с затемнением.
///
/// Кадр рисуется один раз в кеш-битмап и переиспользуется: так фон не стоит
/// ничего в простое и не даёт артефактов при перерисовке вложенных панелей.
/// Ощущение «жизни» даёт пульсация акцентной кнопки (перерисовывается только
/// она). Кеш сбрасывается при смене размера, акцента или загрузке фона.
/// </summary>
public sealed class AuroraBackdrop : Panel
{
    private readonly Func<Image?> _image;
    private readonly List<Control> _surfaces = [];

    private Bitmap? _cache;
    private int _cacheW;
    private int _cacheH;
    private bool _cacheDirty = true;

    public AuroraBackdrop(Func<Image?> image)
    {
        _image = image;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(8, 10, 14);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }

    /// <summary>Акцентный цвет «авроры».</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent
    {
        get;
        set
        {
            field = value;
            _cacheDirty = true;
        }
    } = Color.FromArgb(63, 185, 80);

    /// <summary>Интенсивность свечения (0–100).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Intensity
    {
        get;
        set
        {
            field = value;
            _cacheDirty = true;
        }
    } = 70;

    /// <summary>Регистрирует панель, которая рисует фон в своей области.</summary>
    public void RegisterSurface(Control surface)
    {
        if (!_surfaces.Contains(surface))
        {
            _surfaces.Add(surface);
        }
    }

    /// <summary>Сбрасывает кеш (например, загрузился фон или сменился цвет).</summary>
    public void InvalidateBackdrop()
    {
        _cacheDirty = true;
        Invalidate();
        InvalidateSurfaces();
    }

    private void InvalidateSurfaces()
    {
        for (var i = _surfaces.Count - 1; i >= 0; i--)
        {
            var surface = _surfaces[i];
            if (surface is { IsDisposed: false, IsHandleCreated: true })
            {
                surface.Invalidate();
            }
            else
            {
                _surfaces.RemoveAt(i);
            }
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        PaintRegion(e.Graphics, ClientRectangle, Point.Empty);
    }

    /// <summary>
    /// Рисует фон в области дочернего контрола. <paramref name="clipChild"/> —
    /// область в координатах контрола, <paramref name="rootOriginInChild"/> —
    /// где находится левый верхний угол фона в тех же координатах. Так вложенные
    /// панели рисуют «свою» часть фона без смещения и призраков.
    /// </summary>
    public void PaintRegion(Graphics g, Rectangle clipChild, Point rootOriginInChild)
    {
        var full = ClientRectangle;
        if (full.Width <= 0 || full.Height <= 0)
        {
            return;
        }

        var cache = EnsureCache(full.Size);
        if (cache is null)
        {
            return;
        }

        var srcX = clipChild.X - rootOriginInChild.X;
        var srcY = clipChild.Y - rootOriginInChild.Y;
        var src = new Rectangle(srcX, srcY, clipChild.Width, clipChild.Height);

        g.DrawImage(cache, clipChild, src, GraphicsUnit.Pixel);
    }

    /// <summary>Отдаёт (при необходимости перерисовывает) кеш кадра.</summary>
    private Bitmap? EnsureCache(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0)
        {
            return null;
        }

        if (_cache is not null && _cacheW == size.Width && _cacheH == size.Height && !_cacheDirty)
        {
            return _cache;
        }

        _cache?.Dispose();
        _cache = new Bitmap(size.Width, size.Height);
        _cacheW = size.Width;
        _cacheH = size.Height;

        using (var g = Graphics.FromImage(_cache))
        {
            DrawScene(g, new Rectangle(0, 0, size.Width, size.Height));
        }

        _cacheDirty = false;
        return _cache;
    }

    /// <summary>Перерисовывает сцену (градиент, картинка, пятна).</summary>
    private void DrawScene(Graphics g, Rectangle full)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var brush = new LinearGradientBrush(full,
            Color.FromArgb(13, 16, 22), Color.FromArgb(7, 8, 11), LinearGradientMode.Vertical))
        {
            g.FillRectangle(brush, full);
        }

        var image = _image();
        if (image is not null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var scale = Math.Max((float)full.Width / image.Width, (float)full.Height / image.Height);
            var w = (int)(image.Width * scale);
            var h = (int)(image.Height * scale);
            g.DrawImage(image, new Rectangle(
                full.X + (full.Width - w) / 2, full.Y + (full.Height - h) / 2, w, h));

            using var shade = new LinearGradientBrush(full,
                Color.FromArgb(178, 8, 10, 14), Color.FromArgb(244, 8, 10, 14), LinearGradientMode.Vertical);
            g.FillRectangle(shade, full);
        }

        // Два статичных световых пятна: сверху-слева и снизу-справа.
        DrawBlob(g, full, full.Width * 0.18f, full.Height * 0.12f, full.Width * 0.7f, 70);
        DrawBlob(g, full, full.Width * 0.9f, full.Height * 0.95f, full.Width * 0.6f, 46);
    }

    private void DrawBlob(Graphics g, Rectangle rect, float cx, float cy, float radius, int alpha)
    {
        var a = (int)(alpha * (Intensity / 100.0));
        if (a <= 0)
        {
            return;
        }

        var r = (int)radius;
        var bounds = new Rectangle((int)cx - r, (int)cy - r, r * 2, r * 2);

        using var path = new GraphicsPath();
        path.AddEllipse(bounds);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = Color.FromArgb(Math.Clamp(a, 0, 255), Accent),
            SurroundColors = [Color.FromArgb(0, Accent)]
        };

        g.FillPath(brush, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cache?.Dispose();
        }

        base.Dispose(disposing);
    }
}
