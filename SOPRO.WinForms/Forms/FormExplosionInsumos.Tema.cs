using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo de Explosión de Insumos (issue #221): viste el chrome y
    /// los controles propios del formulario con los tokens de la paleta activa
    /// del proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// NO toca el cálculo (<c>GenerarExplosion</c>), la persistencia ni los
    /// formatos de exportación. Tampoco modifica el título editable: su
    /// fuente/texto/color los posee <see cref="EditableReportTitleHelper"/>
    /// (con su botón de edición dinámico) y aquí nunca se pisan. El combo de
    /// filtro conserva sus <c>Items</c> y su <c>SelectedIndex</c> (los posee
    /// <c>CargarFiltros</c>): aquí sólo cambia el relieve y el color.
    ///
    /// El grid de la explosión es SOLO chrome: fondo, líneas, encabezado de
    /// columna y encabezados de fila. Las celdas (estilos por columna del
    /// usuario, estilos de rol de <c>EstilosFilaPredeterminados</c>, overlays
    /// y el fallback del <c>colDummy</c>) quedan intactos; el fallback
    /// #33334C/blanco del encabezado en pantalla lo re-mapea
    /// <see cref="ExplosionGridRenderService"/> (cambio aprobado por #221).
    /// </summary>
    public partial class FormExplosionInsumos
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>
        /// y después de hospedar el chrome flotante (el <see cref="Form.BackColor"/>
        /// ya se fijó a <c>CenterBg</c> ANTES de hospedar, porque el host lo
        /// captura como aire de la tarjeta). Es idempotente: puede volver a
        /// llamarse como costura de reaplicado sin acumular pintados.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (lo usa también el
            // ChromeFlotanteHost como aire alrededor del header). Se re-fija
            // aquí para que el reaplicado no dependa del orden del constructor.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
        }

        /// <summary>
        /// Chrome de rejilla del módulo. Debe llamarse al FINAL de
        /// <c>ConfigurarGrid</c> (que pinta fondo blanco, líneas grises,
        /// encabezados #33334C y deja <see cref="DgvCeldaHelper"/> con su gris
        /// fijo de encabezados de fila). Sólo toca fondo, líneas, encabezado
        /// de columna y encabezados de fila: ni estilos por columna, ni
        /// <c>DefaultCellStyle</c>, ni zebra, ni overlays, ni el colDummy.
        /// Idempotente: asignaciones puras de estilo a nivel de rejilla.
        /// </summary>
        internal void AplicarTemaGrid()
        {
            dgvExplosion.BackgroundColor = SoproTheme.Colors.Surface;
            dgvExplosion.GridColor = SoproTheme.Colors.GridLine;
            dgvExplosion.EnableHeadersVisualStyles = false;

            var encabezado = dgvExplosion.ColumnHeadersDefaultCellStyle;
            encabezado.BackColor = SoproTheme.Colors.HeaderBg;
            encabezado.ForeColor = SoproTheme.Colors.Ink;
            encabezado.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezado.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezado.Font = SoproTheme.Fonts.GridHeader;
            dgvExplosion.ColumnHeadersDefaultCellStyle = encabezado;

            // Encabezados de fila: DgvCeldaHelper fija un gris claro fijo tras
            // su llamada; se re-mapea al preset sin tocar el helper compartido.
            // Sólo afecta a la banda de encabezados de fila: ninguna celda de
            // datos lee este estilo (sus colores vienen del estilo por columna
            // y del overlay de rol).
            var encabezadosFila = dgvExplosion.RowHeadersDefaultCellStyle;
            encabezadosFila.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadosFila.ForeColor = SoproTheme.Colors.Ink2;
            encabezadosFila.SelectionBackColor = SoproTheme.Colors.SelBg;
            encabezadosFila.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvExplosion.RowHeadersDefaultCellStyle = encabezadosFila;
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo no se toca: su fuente/texto/color los posee el helper
            // del título editable (enganchado antes en el constructor), junto
            // con su botón de edición dinámico.
            lblFiltro.BackColor = Color.Transparent;
            lblFiltro.ForeColor = SoproTheme.Colors.SubtitleText;

            // Selector de filtro: sólo color y relieve, nunca Items ni
            // SelectedIndex (los posee CargarFiltros).
            cmbFiltro.FlatStyle = FlatStyle.Flat;
            cmbFiltro.BackColor = SoproTheme.Colors.Surface;
            cmbFiltro.ForeColor = SoproTheme.Colors.Ink;

            // Cierre: rol secundario del tema (superficie clara con hairline,
            // hover y presionado suaves) sobre la banda oscura; mantiene su
            // texto, geometría y evento del Designer.
            btnCerrar.BackColor = SoproTheme.Colors.Surface;
            btnCerrar.ForeColor = SoproTheme.Colors.Ink2;
            btnCerrar.FlatAppearance.BorderSize = 1;
            btnCerrar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCerrar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCerrar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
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
    }
}
