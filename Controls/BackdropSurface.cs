using System.Drawing.Drawing2D;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// Панель, которая сама рисует фон окна (анимированную «аврору») в своей
/// области, а поверх — необязательную «вуаль» (затемнение) и рамку.
/// Непрозрачный BackColor заставляет WinForms вызвать наш OnPaintBackground;
/// иначе прозрачные панели в цепочке дают чёрные прямоугольники.
/// </summary>
public sealed class BackdropSurface : Panel
{
    public BackdropSurface(AuroraBackdrop? backdrop)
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

    /// <summary>Источник фона (обычно корневая панель окна).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public AuroraBackdrop? Backdrop { get; set; }

    /// <summary>Цвет «вуали» поверх фона (для затемнённых областей).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Veil = Color.Transparent;

    /// <summary>Прозрачность вуали (0 — нет).</summary>
    public int VeilAlpha;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;

        if (Backdrop is null)
        {
            base.OnPaintBackground(e);
        }
        else
        {
            var screen = PointToScreen(Point.Empty);
            var origin = Backdrop.PointToClient(screen);
            Backdrop.PaintRegion(e.Graphics, ClientRectangle, new Point(-origin.X, -origin.Y));
        }

        if (VeilAlpha > 0)
        {
            using var brush = new SolidBrush(Ui.Alpha(Veil, VeilAlpha));
            g.FillRectangle(brush, ClientRectangle);
        }
    }
}
