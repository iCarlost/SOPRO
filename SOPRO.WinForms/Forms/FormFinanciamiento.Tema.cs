using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo de Financiamiento (issue #219): viste el chrome y los
    /// controles propios del formulario con los tokens de la paleta activa
    /// del proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// NO toca el cálculo, la persistencia, la transferencia al proyecto ni
    /// los formatos de exportación. Tampoco modifica el título editable: su
    /// fuente/texto/color los posee <see cref="EditableReportTitleHelper"/>
    /// (con <c>btnEditarTituloReporte_Financiamiento</c>) y aquí nunca se
    /// pisan. La advertencia <c>lblSinPrograma</c> conserva su DarkOrange
    /// semántico del Designer: no existe repasado genérico de ForeColor en
    /// el header que la pise.
    ///
    /// El grid de flujo es SOLO chrome: fondo, líneas y encabezados de
    /// columna. Las celdas (estilos por columna del usuario, zebra, fallback
    /// blanco del colDummy, overlays por celda y los semánticos rosa/verde
    /// del saldo y DarkRed/DarkGreen del interés) quedan intactos.
    /// </summary>
    public partial class FormFinanciamiento
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>,
        /// después de <c>ConfigurarGrid</c> y <c>EnsureReferenceLabels</c>
        /// (para no ser pisada por el estilo legacy del grid ni por los
        /// rótulos de referencia dinámicos) y es idempotente: puede volver a
        /// llamarse como costura de reaplicado. El <see cref="Form.BackColor"/>
        /// ya debe estar fijado a <c>CenterBg</c> ANTES de hospedar el chrome
        /// flotante, porque el host lo captura como aire de la tarjeta.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (lo usa también el
            // ChromeFlotanteHost como aire alrededor de header y toolbar).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarToolbar();
            TemarParametros();
            TemarResultado();
            TemarStatus();
        }

        /// <summary>
        /// Chrome de rejilla del módulo. Debe llamarse DESPUÉS de
        /// <c>ConfigurarGrid</c> (que pinta fondo blanco, líneas grises y
        /// encabezados #33334C con valores fijos). Sólo toca fondo, líneas y
        /// encabezado de columna: ni zebra, ni estilos por columna, ni
        /// overlays de celda.
        /// </summary>
        internal void AplicarTemaGrid()
        {
            dgvFlujo.BackgroundColor = SoproTheme.Colors.Surface;
            dgvFlujo.GridColor = SoproTheme.Colors.GridLine;
            dgvFlujo.EnableHeadersVisualStyles = false;

            var encabezado = dgvFlujo.ColumnHeadersDefaultCellStyle;
            encabezado.BackColor = SoproTheme.Colors.HeaderBg;
            encabezado.ForeColor = SoproTheme.Colors.Ink;
            encabezado.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezado.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezado.Font = SoproTheme.Fonts.GridHeader;
            dgvFlujo.ColumnHeadersDefaultCellStyle = encabezado;

            // Los colores de CELDA (fondo/fuente por columna y por celda)
            // vienen de la configuración del usuario en BD y se resuelven
            // en la cascada de formato: aquí no se tocan.
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo no se toca: su fuente/texto/color los posee el helper
            // del título editable (enganchado antes en el constructor).
            // lblSinPrograma tampoco: su DarkOrange es semántica del Designer.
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
            panelToolbar.Renderer = new RendererToolbarFinanciamiento();

            foreach (ToolStripItem item in panelToolbar.Items)
            {
                item.BackColor = SoproTheme.Colors.SecondaryBg;
                item.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Comandos en tinta; salida apagada, sin competir.
            btnCalcular.ForeColor = SoproTheme.Colors.Ink;
            btnConfigColumnas.ForeColor = SoproTheme.Colors.Ink;
            btnTransferir.ForeColor = SoproTheme.Colors.Ink;
            btnCerrar.ForeColor = SoproTheme.Colors.Muted;

            // Selector de modelo: sólo color y relieve, nunca Items ni
            // SelectedIndex (lo posee ConfigurarComboModeloFinanciamiento).
            cboModeloFinanciamiento.FlatStyle = FlatStyle.Flat;
            cboModeloFinanciamiento.BackColor = SoproTheme.Colors.Surface;
            cboModeloFinanciamiento.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarParametros()
        {
            // Carril de parámetros: aire del cuerpo con tarjetas en superficie.
            panelParams.BackColor = SoproTheme.Colors.CenterBg;

            // Tarjetas (GroupBoxes): superficie del tema; su ForeColor en Ink2
            // viste los rótulos que heredan (Designer no les fija color).
            foreach (var grupo in new[] { gbTasas, gbContrato, gbBaseCalculo })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Valor derivado destacado: tinta de dato (el #33334C del Designer
            // resuelto contra la paleta activa).
            lblTasaEfectiva.ForeColor = SoproTheme.Colors.Ink;

            // Editores numéricos: superficie del tema con tinta; los botones
            // +/- los tiñe el sistema, se alinean con la misma superficie.
            foreach (var nud in new[]
            {
                nudTIIE, nudPuntos, nudAnticipo, nudPeriodosAmort, nudDesfase
            })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                if (nud.Controls.Count > 0)
                    nud.Controls[0].BackColor = SoproTheme.Colors.Surface;
            }

            // Radios de la base del %: sólo color (Checked lo posee la carga
            // de parámetros).
            rbAcumulable.BackColor = SoproTheme.Colors.Surface;
            rbAcumulable.ForeColor = SoproTheme.Colors.Ink2;
            rbSobreCD.BackColor = SoproTheme.Colors.Surface;
            rbSobreCD.ForeColor = SoproTheme.Colors.Ink2;

            // Rótulos de referencia creados dinámicamente por
            // EnsureReferenceLabels: rótulo apagado, valor en tinta.
            if (_lblCostoDirectoRef != null)
                _lblCostoDirectoRef.ForeColor = SoproTheme.Colors.Ink2;
            if (_lblCostoIndirectoRef != null)
                _lblCostoIndirectoRef.ForeColor = SoproTheme.Colors.Ink2;
            if (_lblCostoDirectoValor != null)
                _lblCostoDirectoValor.ForeColor = SoproTheme.Colors.Ink;
            if (_lblCostoIndirectoValor != null)
                _lblCostoIndirectoValor.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarResultado()
        {
            // Banda inferior de resultado: superficie secundaria con tarjeta.
            panelResultado.BackColor = SoproTheme.Colors.SecondaryBg;
            gbResultado.BackColor = SoproTheme.Colors.Surface;
            gbResultado.ForeColor = SoproTheme.Colors.Ink2;

            // Rótulos heredan Ink2 del grupo; los valores de dato (el
            // #33334C del Designer) pasan a tinta activa.
            lblInteresesNeg.ForeColor = SoproTheme.Colors.Ink;
            lblInteresesPos.ForeColor = SoproTheme.Colors.Ink;
            lblFinanciamientoNeto.ForeColor = SoproTheme.Colors.Ink;
            lblPorcentaje.ForeColor = SoproTheme.Colors.Ink;

            // Fecha de cálculo: tono apagado legible sobre la superficie.
            lblFechaCalculo.ForeColor = SoproTheme.Colors.Muted;
        }

        private void TemarStatus()
        {
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            lblStatus.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Renderer mínimo de la toolbar del módulo: fondo en superficie
        /// secundaria y, en hover/presionado, relleno con los tokens del tema
        /// MÁS contorno de marca (los rellenos solos quedan ~1:1 contra la
        /// banda; el contorno de marca da ≥3:1 de affordance en los tres
        /// presets). Sin borde general (ChromeFlotanteHost dibuja el suyo).
        /// Sólo afecta a esta toolbar.
        /// </summary>
        private sealed class RendererToolbarFinanciamiento : ToolStripProfessionalRenderer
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
