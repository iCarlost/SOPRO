using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo Programa de Obra (issue #227): viste el chrome propio
    /// del formulario con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// Alcance SOLO chrome: fondo de la ventana (aire que capturan los
    /// <c>ChromeFlotanteHost</c>), header (<c>panelTop</c> con subtítulo),
    /// toolbar principal (<c>toolPrograma</c>: rótulos, combos de vista y
    /// comandos), banda de estado <c>lblEstado</c> y chrome A NIVEL DE REJILLA
    /// de los cinco grids (fondo, líneas, encabezado de columna y banda de
    /// encabezados de fila).
    ///
    /// NO toca: el título editable (<c>lblTitulo</c> y su botón de edición los
    /// posee <see cref="EditableReportTitleHelper"/>), el control del Gantt y
    /// su <c>VisualSettings</c> persistido, el layout JSON persistido, ambos
    /// splitters, las pestañas, <c>_picCurvaS</c>/<c>_lblCurvaResumen</c>, los
    /// diálogos de columnas/calendario ni los reportes PDF/Excel. Tampoco la
    /// configuración de columnas del usuario: Visible, ancho, orden,
    /// HeaderText, Tag, fuente, alineación y wrap permanecen intactos, igual
    /// que el <c>DefaultCellStyle</c> del cuerpo y los overlays de formato (el
    /// fallback temático de los encabezados por columna vive en
    /// <see cref="AplicarEstiloPrograma"/>). Sin escrituras
    /// (<c>SaveChanges</c>, <c>GuardarLayoutPersistido</c>) ni disparadores de
    /// reconfiguración o selección.
    /// </summary>
    public partial class FormProgramaObra
    {
        /// <summary>
        /// Fondo que capturan los <c>ChromeFlotanteHost</c> al construirse:
        /// DEBE fijarse ANTES de <c>AplicarSuperficiesRedondeadas</c> (el host
        /// toma el <see cref="Form.BackColor"/> como aire de la tarjeta). No
        /// hospeda ni reparenta nada.
        /// </summary>
        internal void AplicarTemaFondo()
        {
            BackColor = SoproTheme.Colors.CenterBg;
        }

        /// <summary>
        /// Aplica el tema del chrome del módulo. Idempotente: puede volver a
        /// llamarse sin acumular pintados (los handlers usan des/suscripción).
        /// Debe llamarse DESPUÉS de que <c>ConfigurarFormulario</c> enganchó
        /// el helper del título editable (que se auto-configura contra el
        /// header oscuro). El chrome de rejilla va aparte en
        /// <see cref="AplicarTemaGrid"/> (al final de <c>ConfigurarGrids</c>).
        /// </summary>
        internal void AplicarTema()
        {
            TemarHeader();
            TemarToolbar();
            TemarEstado();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo y su botón de edición NO se tocan: los posee el helper
            // del título editable (configurado o fallback sobre HeaderDark).
            lblSubtitulo.BackColor = Color.Transparent;
            lblSubtitulo.ForeColor = SoproTheme.Colors.SubtitleText;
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

        /// <summary>
        /// Toolbar principal de comandos y selectores. Reaplicable: cubre
        /// rótulos, combos y botones existentes del Designer. Nunca toca Items,
        /// DataSource, selección, visibilidad ni habilitación.
        /// </summary>
        private void TemarToolbar()
        {
            toolPrograma.BackColor = SoproTheme.Colors.SecondaryBg;
            toolPrograma.Renderer = new RendererToolbarPrograma();

            foreach (ToolStripItem item in toolPrograma.Items)
            {
                item.BackColor = SoproTheme.Colors.SecondaryBg;
                item.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Rótulos de selectores apagados; comandos en tinta plena; salida
            // apagada, sin competir.
            lblTipoPeriodo.ForeColor = SoproTheme.Colors.Muted;
            lblVistaCurva.ForeColor = SoproTheme.Colors.Muted;
            lblPieGantt.ForeColor = SoproTheme.Colors.Muted;
            lblEtiquetaSegmentoGantt.ForeColor = SoproTheme.Colors.Muted;

            btnRecalcular.ForeColor = SoproTheme.Colors.Ink;
            btnRecargar.ForeColor = SoproTheme.Colors.Ink;
            btnCalendario.ForeColor = SoproTheme.Colors.Ink;
            btnSincronizar.ForeColor = SoproTheme.Colors.Ink;
            btnReconstruir.ForeColor = SoproTheme.Colors.Ink;
            btnBorrarPrograma.ForeColor = SoproTheme.Colors.Ink;
            btnToggleDetalle.ForeColor = SoproTheme.Colors.Ink;
            btnConfigColumnas.ForeColor = SoproTheme.Colors.Ink;
            btnCerrar.ForeColor = SoproTheme.Colors.Muted;

            // Selectores de vista: sólo color y relieve; nunca Items,
            // DataSource, SelectedItem ni eventos (los posee la configuración
            // del formulario).
            TemarCombo(cmbTipoPeriodo);
            TemarCombo(cmbVistaCurva);
            TemarCombo(cmbPieGantt);
            TemarCombo(cmbEtiquetaSegmentoGantt);
        }

        private static void TemarCombo(ToolStripComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = SoproTheme.Colors.Surface;
            combo.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarEstado()
        {
            // Banda de estado: es un Label (no StatusStrip). Sólo color: se
            // conserva texto, BorderStyle.FixedSingle, Dock, padding y
            // geometría del Designer. Sin renderer ni handlers.
            lblEstado.BackColor = SoproTheme.Colors.HeaderBg;
            lblEstado.ForeColor = SoproTheme.Colors.Ink2;
        }

        /// <summary>
        /// Chrome a nivel de rejilla de los cinco grids del módulo (costura para
        /// reaplicación global). Debe llamarse al FINAL de <c>ConfigurarGrids</c>
        /// (después de <c>AplicarEstiloSOPRO</c> y <see cref="DgvCeldaHelper.Aplicar"/>
        /// en cada grid). Idempotente y reaplicable: se fija en los estilos
        /// COMPARTIDOS del grid (no por columna) para que herede a las columnas
        /// actuales y a las añadidas al reconstruirse (Curva S limpia y agrega
        /// columnas en caliente).
        ///
        /// Sólo toca fondo, líneas y encabezados: ni zebra, ni
        /// <c>DefaultCellStyle</c>, ni modos de selección/cuerpo, ni estilos
        /// por columna, ni visibilidad de encabezados de fila (el fallback
        /// temático del encabezado por columna de <c>dgvActividades</c> vive
        /// en <see cref="AplicarEstiloPrograma"/>).
        /// </summary>
        internal void AplicarTemaGrid()
        {
            AplicarTemaGridsDetalle();
            AplicarTemaGridCurvaS();
        }

        /// <summary>
        /// Chrome de rejilla de los CUATRO grids del Designer. Se llama desde
        /// <c>ConfigurarGrids</c> después de sus <c>AplicarEstiloSOPRO</c> +
        /// <c>DgvCeldaHelper</c>; la Curva S se viste aparte en
        /// <see cref="AplicarTemaGridCurvaS"/> porque ese grid se reconstruye
        /// por su cuenta.
        /// </summary>
        private void AplicarTemaGridsDetalle()
        {
            TemarGrid(dgvActividades);
            TemarGrid(dgvPeriodos);
            TemarGrid(dgvDistribucion);
            TemarGrid(dgvDependencias);
        }

        /// <summary>
        /// Chrome de rejilla SOLO de <c>_dgvCurvaS</c>, nulo-seguro. Costura del
        /// ciclo de vida: <c>ConfigurarGridCurvaS</c> limpia y reconstruye las
        /// columnas en cada llamada y su <c>AplicarEstiloSOPRO</c> +
        /// <c>DgvCeldaHelper</c> re-fijan los tokens duros (fondo blanco, grises
        /// de encabezado), así que este grid se viste al FINAL de cada llamada,
        /// después de <c>AplicarVistaCurvaS</c>. Idempotente: no reconfigura
        /// visibilidad de vistas/columnas ni toca datos, resumen, gráfica ni
        /// Gantt; el chrome a nivel de grid se hereda a las columnas nuevas.
        /// </summary>
        internal void AplicarTemaGridCurvaS()
        {
            TemarGrid(_dgvCurvaS);
        }

        private static void TemarGrid(DataGridView? dgv)
        {
            if (dgv is null) return;

            // Surface es blanco en los tres presets: el cuerpo de la hoja
            // permanece blanco y los colores por columna del usuario se
            // respetan tal cual.
            dgv.BackgroundColor = SoproTheme.Colors.Surface;
            dgv.GridColor = SoproTheme.Colors.GridLine;
            dgv.EnableHeadersVisualStyles = false;

            // Encabezados de columna a nivel de grid: toda columna SIN
            // configuración propia los hereda (columnas nuevas de Curva S).
            // Patrón read-mutate-assign-back: el getter del estilo puede
            // devolver copias, así que se reasigna SIEMPRE el objeto style.
            var encabezados = dgv.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezados.Font = SoproTheme.Fonts.GridHeader;
            dgv.ColumnHeadersDefaultCellStyle = encabezados;

            // Encabezados de fila: DgvCeldaHelper fija grises y azules duros
            // tras su llamada. Aquí sólo se re-mapean sus colores al preset,
            // sin editar el helper compartido ni tocar la visibilidad.
            var encabezadosFila = dgv.RowHeadersDefaultCellStyle;
            encabezadosFila.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadosFila.ForeColor = SoproTheme.Colors.Ink2;
            encabezadosFila.SelectionBackColor = SoproTheme.Colors.SelBg;
            encabezadosFila.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgv.RowHeadersDefaultCellStyle = encabezadosFila;
        }

        /// <summary>
        /// Fondo de PANTALLA del encabezado de una columna con configuración
        /// persistida. Los centinela históricos <c>#FFFFFF</c> (fondo) y
        /// <c>#000000</c> (fuente) significan "sin color elegido": los siembra
        /// el reset del diálogo de columnas. Con un centinela, un valor vacío
        /// o no parseable, el encabezado usa el token del tema activo; un
        /// color persistido DISTINTO del centinela prevalece siempre. Sólo
        /// afecta al encabezado en pantalla: el cuerpo
        /// (<c>DefaultCellStyle</c>) conserva los colores persistidos tal cual
        /// (el blanco/negro del cuerpo es legible y NO es centinela).
        /// </summary>
        internal static Color ColorFondoEncabezadoTema(string? colorHtml)
        {
            var color = TryParseHtmlColor(colorHtml);
            return color is null || color.Value.ToArgb() == Color.White.ToArgb()
                ? SoproTheme.Colors.HeaderBg
                : color.Value;
        }

        /// <summary>Fuente de PANTALLA del encabezado; centinela <c>#000000</c>. Ver <see cref="ColorFondoEncabezadoTema"/>.</summary>
        internal static Color ColorFuenteEncabezadoTema(string? colorHtml)
        {
            var color = TryParseHtmlColor(colorHtml);
            return color is null || color.Value.ToArgb() == Color.Black.ToArgb()
                ? SoproTheme.Colors.Ink
                : color.Value;
        }

        private static Color? TryParseHtmlColor(string? colorHtml)
        {
            if (string.IsNullOrWhiteSpace(colorHtml)) return null;
            try { return ColorTranslator.FromHtml(colorHtml); }
            catch { return null; }
        }

        /// <summary>
        /// Renderer de la toolbar del módulo: fondo plano en superficie
        /// secundaria y, en hover/presionado, relleno con los tokens del tema
        /// MÁS contorno de marca (los rellenos solos quedan ~1:1 contra la
        /// banda; el contorno aporta el ≥3:1 de affordance). Sin borde general
        /// (ChromeFlotanteHost dibuja el hairline de la tarjeta). Los menús
        /// desplegables de los combos quedan nativos. Sólo afecta a esta
        /// toolbar.
        /// </summary>
        private sealed class RendererToolbarPrograma : ToolStripProfessionalRenderer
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

                // Affordance: contorno de marca sobre el relleno suave.
                using var pen = new Pen(SoproTheme.Colors.BrandMd);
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
