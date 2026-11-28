using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo de Utilidad (issue #215): viste el chrome y los controles
    /// propios del formulario con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// NO toca el cálculo, la transferencia al presupuesto, la persistencia ni
    /// los formatos/colores de exportación PDF/Excel (paleta del reporte).
    /// Tampoco modifica el título editable: su fuente/color configurado los
    /// posee <see cref="EditableReportTitleHelper"/> y aquí no se pisan.
    /// Los rótulos de valor con verde semántico fijo #16A34A
    /// (<c>lblPorcentaje</c>, <c>lblBase</c>) se respetan tal cual los define
    /// el Designer; no se reutilizan los acentos de dato de Indirectos.
    /// </summary>
    public partial class FormUtilidad
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>
        /// y ANTES de hospedar el chrome flotante, porque el host toma el
        /// <see cref="Form.BackColor"/> como fondo de la tarjeta.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (lo usa también el
            // ChromeFlotanteHost como aire alrededor de header y toolbar).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarToolbar();
            TemarCuerpo();
            TemarEntradas();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo no se toca: su fuente/color los fija el helper del
            // título editable (configurado o fallback #FFFFFF sobre HeaderDark).
            lblProyecto.BackColor = Color.Transparent;
            lblProyecto.ForeColor = SoproTheme.Colors.SubtitleText;
        }

        /// <summary>
        /// Handler estable (método con nombre) para poder des-suscribirlo antes
        /// de suscribirlo: no acumula pintados si el tema se aplica de nuevo.
        /// </summary>
        private void PanelTop_TemaPaint(object? sender, PaintEventArgs e)
        {
            var rect = panelTop.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var pen = new Pen(SoproTheme.Colors.HeaderBottom);
            e.Graphics.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        private void TemarToolbar()
        {
            panelToolbar.BackColor = SoproTheme.Colors.SecondaryBg;
            panelToolbar.Renderer = new RendererToolbarUtilidad();

            foreach (ToolStripItem item in panelToolbar.Items)
            {
                item.BackColor = SoproTheme.Colors.SecondaryBg;
                item.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Comandos en tinta; salida apagada, sin competir.
            btnCalcular.ForeColor = SoproTheme.Colors.Ink;
            btnTransferir.ForeColor = SoproTheme.Colors.Ink;
            btnCerrar.ForeColor = SoproTheme.Colors.Muted;
        }

        private void TemarCuerpo()
        {
            // Aire del cuerpo alrededor de las tarjetas.
            panelBody.BackColor = SoproTheme.Colors.CenterBg;

            // Tarjetas (GroupBoxes): superficie del tema; su ForeColor en
            // Ink2 viste los rótulos que heredan.
            foreach (var grupo in new[] { gbBase, gbEntrada, gbResultado })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Valores de datos en tinta (los verdes #16A34A de lblPorcentaje
            // y lblBase quedan tal cual el Designer los define).
            lblCD.ForeColor = SoproTheme.Colors.Ink;
            lblCI.ForeColor = SoproTheme.Colors.Ink;
            lblF.ForeColor = SoproTheme.Colors.Ink;
            lblModoCalculo.ForeColor = SoproTheme.Colors.Ink;
            lblImporteUtilidad.ForeColor = SoproTheme.Colors.Ink;
            lblImporteISR.ForeColor = SoproTheme.Colors.Ink;
            lblImportePTU.ForeColor = SoproTheme.Colors.Ink;
            lblUtilidadNeta.ForeColor = SoproTheme.Colors.Ink;

            // Ayudas y nota: tono apagado legible sobre la superficie.
            lblAyudaISR.ForeColor = SoproTheme.Colors.Muted;
            lblAyudaPTU.ForeColor = SoproTheme.Colors.Muted;
            lblNotaTransferencia.ForeColor = SoproTheme.Colors.Muted;
        }

        private void TemarEntradas()
        {
            // Editores numéricos: superficie del tema (neutral clara en los
            // tres presets) con tinta; los botones +/- los tiñe el sistema,
            // se alinean con la misma superficie.
            foreach (var nud in new[] { nudUtilidadDirecta, nudUtilidadNeta, nudISR, nudPTU })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                if (nud.Controls.Count > 0)
                    nud.Controls[0].BackColor = SoproTheme.Colors.Surface;
            }

            cboModo.FlatStyle = FlatStyle.Flat;
            cboModo.BackColor = SoproTheme.Colors.Surface;
            cboModo.ForeColor = SoproTheme.Colors.Ink;
        }

        /// <summary>
        /// Renderer mínimo de la toolbar del módulo: fondo en superficie
        /// secundaria y, en hover/presionado, relleno con los tokens del tema
        /// MÁS contorno de marca (los rellenos solos quedan ~1:1 contra la
        /// banda; el contorno de marca da ≥3:1 de affordance en los tres
        /// presets). Sin borde general (ChromeFlotanteHost dibuja el suyo).
        /// Sólo afecta a esta toolbar.
        /// </summary>
        private sealed class RendererToolbarUtilidad : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using var brush = new SolidBrush(SoproTheme.Colors.SecondaryBg);
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                // Sin borde: ChromeFlotanteHost dibuja el hairline de la tarjeta.
            }

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item is not ToolStripButton button) return;
                if (!button.Selected && !button.Pressed) return;

                var rect = new Rectangle(Point.Empty, button.Size);

                Color fondo = button.Pressed
                    ? SoproTheme.RibbonClaro.Presionado
                    : SoproTheme.Colors.HoverBg;

                using (var brush = new SolidBrush(fondo))
                    e.Graphics.FillRectangle(brush, rect);

                // Affordance: los rellenos claros contrastan ~1:1 con la banda;
                // el contorno de marca aporta el ≥3:1 no textual.
                using var pen = new Pen(SoproTheme.Colors.BrandMd);
                e.Graphics.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
            }
        }
    }
}
