using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo Programa de Insumos (issue #225): viste el chrome propio
    /// del formulario con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// Alcance SOLO chrome: fondo de la ventana (aire que capturan los
    /// <c>ChromeFlotanteHost</c>), header (<c>panelTop</c> con subtítulo y
    /// resumen), toolbar principal (rótulos, combos de filtro y comandos),
    /// barra de estado cuadrada y chrome A NIVEL DE REJILLA del grid (fondo,
    /// líneas, encabezado de columna y banda de encabezados de fila).
    ///
    /// NO toca: el título editable (<c>lblTitulo</c> y su botón de edición los
    /// posee <see cref="EditableReportTitleHelper"/>), el control del Gantt y
    /// su <c>VisualSettings</c> persistido, el layout JSON persistido, el
    /// splitter, el diálogo <c>FormColumnasAPU</c> ni los reportes PDF/Excel.
    /// Tampoco la configuración de columnas del usuario: Visible, ancho,
    /// orden, HeaderText, Tag, fuente, alineación y wrap permanecen intactos,
    /// igual que el <c>DefaultCellStyle</c> del cuerpo y los overlays
    /// <c>INS:{id}</c> (el fallback temático de los encabezados por columna
    /// vive en <see cref="AplicarEstiloInsumos"/>). Sin escrituras
    /// (<c>SaveChanges</c>, <c>GuardarLayoutPersistido</c>) ni disparadores
    /// de reconfiguración o selección.
    /// </summary>
    public partial class FormProgramaInsumos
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
        /// <see cref="AplicarTemaGrid"/> (al final de <c>ConfigurarGrid</c>).
        /// </summary>
        internal void AplicarTema()
        {
            TemarHeader();
            TemarToolbar();
            TemarStatus();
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
            lblResumen.ForeColor = SoproTheme.Colors.SubtitleText;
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
        /// rótulos, combos y botones existentes del Designer.
        /// </summary>
        private void TemarToolbar()
        {
            toolStripTop.BackColor = SoproTheme.Colors.SecondaryBg;
            toolStripTop.Renderer = new RendererToolbarInsumos();

            foreach (ToolStripItem item in toolStripTop.Items)
            {
                item.BackColor = SoproTheme.Colors.SecondaryBg;
                item.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Rótulos de filtro apagados; comandos en tinta plena; salida
            // apagada, sin competir.
            lblTipoTool.ForeColor = SoproTheme.Colors.Muted;
            lblVistaTool.ForeColor = SoproTheme.Colors.Muted;
            btnRecargar.ForeColor = SoproTheme.Colors.Ink;
            btnConfigColumnas.ForeColor = SoproTheme.Colors.Ink;
            btnCerrar.ForeColor = SoproTheme.Colors.Muted;

            // Selectores de filtro: sólo color y relieve; nunca Items,
            // SelectedItem ni eventos (los posee la carga del formulario).
            cboTipo.FlatStyle = FlatStyle.Flat;
            cboTipo.BackColor = SoproTheme.Colors.Surface;
            cboTipo.ForeColor = SoproTheme.Colors.Ink;
            cboVista.FlatStyle = FlatStyle.Flat;
            cboVista.BackColor = SoproTheme.Colors.Surface;
            cboVista.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarStatus()
        {
            // Barra de estado: banda de encabezado del grid, cuadrada y plana
            // (el renderer sólo pinta el hairline superior, sin bordes
            // redondeados ni gradiente nativo).
            statusStrip1.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip1.ForeColor = SoproTheme.Colors.Muted;
            statusStrip1.Renderer = new RendererStatusInsumos();
            lblEstado.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Chrome a nivel de rejilla del módulo. Debe llamarse al FINAL de
        /// <c>ConfigurarGrid</c> (después de <c>AplicarEstiloSOPRO</c> y de
        /// <see cref="DgvCeldaHelper.Aplicar"/>, que fija tonos duros en los
        /// encabezados de fila) y ANTES de la primera <c>ConstruirGrid</c>:
        /// el relleno <c>colDummy</c> copia los estilos a nivel de rejilla en
        /// el momento de crearse. Idempotente y reaplicable: se fija en los
        /// estilos COMPARTIDOS del grid (no por columna) para que herede a
        /// las columnas actuales, ocultas y añadidas en cada reconstrucción.
        ///
        /// Sólo toca fondo, líneas y encabezados: ni zebra, ni
        /// <c>DefaultCellStyle</c>, ni selección/multi-selección, ni estilos
        /// por columna (el fallback temático del encabezado por columna vive
        /// en <see cref="AplicarEstiloInsumos"/>, que corre tras cada
        /// reconstrucción con la configuración persistida).
        /// </summary>
        internal void AplicarTemaGrid()
        {
            // Surface es blanco en los tres presets: el cuerpo de la hoja
            // permanece blanco y los colores por columna del usuario se
            // respetan tal cual.
            dgvProgramaInsumos.BackgroundColor = SoproTheme.Colors.Surface;
            dgvProgramaInsumos.GridColor = SoproTheme.Colors.GridLine;
            dgvProgramaInsumos.EnableHeadersVisualStyles = false;

            // Encabezados de columna a nivel de grid: toda columna SIN
            // configuración propia los hereda (colDummy, columnas nuevas).
            var encabezados = dgvProgramaInsumos.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezados.Font = SoproTheme.Fonts.GridHeader;
            dgvProgramaInsumos.ColumnHeadersDefaultCellStyle = encabezados;

            // Encabezados de fila: DgvCeldaHelper fija un gris claro y un azul
            // de selección duros tras su llamada, y deja la banda VISIBLE
            // (RowHeadersVisible=true pisa el false de ConfigurarGrid). Aquí
            // sólo se re-mapean sus colores al preset, sin editar el helper
            // compartido ni tocar la visibilidad (patrón
            // read-mutate-assign-back porque el getter del estilo puede
            // devolver copias).
            var encabezadosFila = dgvProgramaInsumos.RowHeadersDefaultCellStyle;
            encabezadosFila.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadosFila.ForeColor = SoproTheme.Colors.Ink2;
            encabezadosFila.SelectionBackColor = SoproTheme.Colors.SelBg;
            encabezadosFila.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvProgramaInsumos.RowHeadersDefaultCellStyle = encabezadosFila;
        }

        /// <summary>
        /// Fondo de PANTALLA del encabezado de una columna con configuración
        /// persistida. Los centinela históricos <c>#FFFFFF</c> (fondo) y
        /// <c>#000000</c> (fuente) significan "sin color elegido": los siembra
        /// el ctor de la entidad y el reset del diálogo de columnas. Con un
        /// centinela, un valor vacío o no parseable, el encabezado usa el
        /// token del tema activo; un color persistido DISTINTO del centinela
        /// prevalece siempre. Sólo afecta al encabezado en pantalla: el
        /// cuerpo (<c>DefaultCellStyle</c>) conserva los colores persistidos
        /// tal cual (el blanco/negro del cuerpo es legible y NO es centinela).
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
        private sealed class RendererToolbarInsumos : ToolStripProfessionalRenderer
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

        /// <summary>
        /// Renderer mínimo de la barra de estado: relleno plano en la banda de
        /// encabezado del grid y hairline superior de 1px. Sin bordes
        /// redondeados ni gradiente nativo: la barra se mantiene CUADRADA
        /// (StatusStrip usa renderer de sistema por omisión y este lo
        /// reemplaza con un equivalente plano).
        /// </summary>
        private sealed class RendererStatusInsumos : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using var brush = new SolidBrush(SoproTheme.Colors.HeaderBg);
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using var pen = new Pen(SoproTheme.Colors.SurfaceBorder);
                e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
            }
        }
    }
}
