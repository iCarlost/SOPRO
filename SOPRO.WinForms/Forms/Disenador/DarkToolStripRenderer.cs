using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms.Disenador;

/// <summary>
/// Renderer del toolbar del diseñador PDF. Históricamente era un chrome
/// oscuro de constantes fijas; con el tema de la plantilla de reporte
/// (issue #233) se reemplazó módulo-locally: resuelve los colores contra el
/// preset activo en CADA pintado (propiedades, no constantes capturadas), así
/// que cubre ClaroAzul, Grafito y ClaroVerde sin estado propio.
///
/// El texto usa el ForeColor de cada ítem, de modo que las señales de estado
/// (p. ej. Snap activo/apagado) siguen legibles tras el tematizado;
/// deshabilitado usa el subtítulo apagado del chrome oscuro. Todos los
/// pinceles se crean con <c>using</c> en los caminos de render. Solo
/// pintura: no crea ítems ni toca el contenido del lienzo.
/// </summary>
public class DarkToolStripRenderer : ToolStripProfessionalRenderer
{
    private static Color Fondo   => SoproTheme.Colors.HeaderDark;
    private static Color Hover   => SoproTheme.Colors.RibbonHover;
    private static Color Presion => SoproTheme.Colors.RibbonDown;
    private static Color Marcado => SoproTheme.Colors.RibbonActive;
    private static Color Borde   => SoproTheme.Colors.RibbonSeparatorDark;
    private static Color Apagado => SoproTheme.Colors.SubtitleText;

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(Fondo);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(Fondo);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is not ToolStripButton b) return;
        if (!b.Pressed && !b.Checked && !b.Selected) return;

        Color fondo = b.Pressed ? Presion : b.Checked ? Marcado : Hover;
        using var brush = new SolidBrush(fondo);
        e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, b.Size));
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is ToolStripMenuItem mi && mi.Enabled && (mi.Selected || mi.Pressed))
        {
            using var brush = new SolidBrush(mi.Pressed ? Presion : Hover);
            e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, mi.Size));
            return;
        }
        base.OnRenderMenuItemBackground(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int x = e.Item.Width / 2;
        using var p = new Pen(Borde);
        e.Graphics.DrawLine(p, x, 4, x, e.Item.Height - 4);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // El ForeColor del ítem manda (señales de estado); solo el estado
        // deshabilitado se fuerza al token apagado del chrome oscuro.
        if (!e.Item.Enabled) e.TextColor = Apagado;
        base.OnRenderItemText(e);
    }
}
