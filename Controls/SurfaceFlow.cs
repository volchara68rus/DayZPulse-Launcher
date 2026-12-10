using System.Windows.Forms;

namespace DayZPulseLauncher.Controls;

/// <summary>
/// FlowLayoutPanel, который сам рисует фон окна в своей области. Нужен для
/// списков (серверы, моды, магазин): прозрачные вложенные панели в WinForms
/// дают чёрные прямоугольники, а такой контейнер рисует «аврору» явно.
/// </summary>
public sealed class SurfaceFlow : FlowLayoutPanel
{
    public SurfaceFlow(AuroraBackdrop? backdrop)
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
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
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
}
