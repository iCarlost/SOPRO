using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Controls
{
    /// <summary>
    /// Tema de la toolbar del host embebido del selector APU (issue #243): viste
    /// <c>pnlToolbar</c>/<c>tsAcciones</c> con los tokens de la paleta activa del
    /// proceso (<see cref="SoproTheme"/>), coherente con los tres presets (Azul
    /// claro, Grafito claro, Verde claro) y con el registro de bandas de comandos
    /// del módulo de Presupuesto (#223).
    ///
    /// Se aplica DESPUÉS de <c>ApplyCorporateToolbarStyle</c> (que fija métricas,
    /// jerarquía y padding): aquí sólo se re-mapean colores, el glifo de "Nueva
    /// Matriz" se regenera con la marca del preset (el clon anterior se dispone;
    /// <see cref="SoproIconProvider.GetIcon"/> devuelve un clon independiente del
    /// caché, sin otros consumidores). Textos, fuentes, paddings, Overflow.Never,
    /// Enabled y eventos intactos; nada se reconstruye ni reparenta y el formulario
    /// interior NO se toca aquí (su tema corre en <c>FormSeleccionarAPU.Tema.cs</c>,
    /// tras <c>ConfigureForWorkspaceContentHost</c>).
    /// </summary>
    public partial class SelectorApuEmbebidoControl
    {
        /// <summary>
        /// Aplica el tema de la banda de comandos del host. Sólo colores y
        /// estados de relieve; idempotente, puede volver a llamarse sin
        /// acumular suscripciones ni filtrar gráficos.
        /// </summary>
        internal void AplicarTema()
        {
            // Banda de comandos: superficie secundaria del tema (en el preset
            // azul es casi idéntica al gris corporativo anterior). El strip se
            // funde con su panel contenedor.
            pnlToolbar.BackColor = SoproTheme.Colors.SecondaryBg;
            tsAcciones.BackColor = SoproTheme.Colors.SecondaryBg;
            tsAcciones.Renderer = new RendererToolbarHostSelectorApu();

            foreach (ToolStripItem item in tsAcciones.Items)
                item.BackColor = SoproTheme.Colors.SecondaryBg;

            // Título del host: marca del preset (mismo registro que los
            // comandos primarios). Fuente negrita del Designer intacta.
            lblTitulo.ForeColor = SoproTheme.Colors.Brand;

            // Jerarquía por color (la de fuente/padding la fijó
            // ApplyCorporateToolbarStyle): Nueva Matriz es el comando primario;
            // Editar/Asignar quedan en tinta secundaria; Volver es la salida
            // neutral, apagada sin competir. El estado Enabled lo sigue
            // poseyendo UpdateActionStates.
            btnNuevaMatriz.ForeColor = SoproTheme.Colors.Brand;
            btnEditar.ForeColor = SoproTheme.Colors.Ink2;
            btnAsignar.ForeColor = SoproTheme.Colors.Ink2;
            btnVolver.ForeColor = SoproTheme.Colors.Muted;

            // Glifo de Nueva Matriz alineado con la marca del preset. El clon
            // anterior (generado por ApplyCorporateToolbarStyle con el acento
            // corporativo fijo) se dispone: GetIcon entrega un clon
            // independiente, sin otros consumidores. El tamaño es el mismo
            // token, sin cambios de métrica.
            var glifoAnterior = btnNuevaMatriz.Image;
            btnNuevaMatriz.Image = SoproIconProvider.GetIcon(
                SoproIconType.Matrices,
                SoproTheme.Colors.Brand,
                SoproUiMetrics.RibbonGlyphButtonIconSize);
            glifoAnterior?.Dispose();
        }

        /// <summary>
        /// Renderer de la banda de comandos del host: fondo plano en superficie
        /// secundaria, hairline inferior que separa la banda del formulario
        /// interior, y estados hover/presionado con tokens MÁS contorno de
        /// marca (los rellenos solos quedan ~1:1 contra la banda; el contorno
        /// aporta el ≥3:1 de affordance). Texto deshabilitado usa el token
        /// apagado del tema (los Enabled los posee UpdateActionStates).
        /// </summary>
        private sealed class RendererToolbarHostSelectorApu : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using var brush = new SolidBrush(SoproTheme.Colors.SecondaryBg);
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                // Hairline inferior de 1px: cierre discreto de la banda sobre el
                // formulario interior (la banda no lleva borde superior: es la
                // primera superficie del host).
                using var pen = new Pen(SoproTheme.Colors.SidebarHairline);
                e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item is not ToolStripButton) return;
                if (!e.Item.Selected && !e.Item.Pressed) return;

                var rect = new Rectangle(Point.Empty, e.Item.Size);

                Color fondo = e.Item.Pressed
                    ? SoproTheme.RibbonClaro.Presionado
                    : SoproTheme.Colors.HoverBg;

                using (var brush = new SolidBrush(fondo))
                    e.Graphics.FillRectangle(brush, rect);

                // Affordance: contorno de marca sobre el relleno suave.
                using (var pen = new Pen(SoproTheme.Colors.BrandMd))
                    e.Graphics.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e.Item != null && !e.Item.Enabled)
                    e.TextColor = SoproTheme.Colors.Disabled;

                base.OnRenderItemText(e);
            }
        }
    }
}
