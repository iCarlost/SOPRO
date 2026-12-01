using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de columnas de APU (issue #239): viste el chrome y los
    /// controles propios del diálogo con los tokens de la paleta activa del
    /// proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro) y con el módulo hermano de
    /// columnas del presupuesto (#237).
    ///
    /// Sólo colores: layout, geometría, fuentes, splitter, tamaño de ventana,
    /// <c>Text</c>, títulos y comportamiento quedan intactos. No llama a
    /// <c>CargarFuentes</c>/<c>CargarColumnas</c>, no toca servicios ni
    /// persistencia, y no muta <c>Items</c>/<c>SelectedIndex</c>/<c>Value</c>/
    /// <c>Checked</c>, <c>Enabled</c>, orden de filas o columnas, ni estado
    /// funcional. Es idempotente: puede volver a llamarse sin acumular
    /// pintados.
    ///
    /// Exclusiones deliberadas:
    /// - <c>btnColorFondo</c>/<c>btnColorTexto</c>/
    ///   <c>btnColorFondoContenido</c>/<c>btnColorTextoContenido</c>: son
    ///   muestras literales del formato que el usuario edita (fondo/texto del
    ///   encabezado y del contenido); sus colores los poseen
    ///   <c>CargarFormatoEnPanel</c>/<c>SeleccionarColor</c>.
    /// - <c>lblPreviewEnc</c>/<c>lblPreviewCon</c>: su fuente y colores los
    ///   posee <c>ActualizarPreview</c> (muestran el formato real).
    /// - Estilos por FILA del grid (<see cref="DataGridViewRow"/>.
    ///   <c>DefaultCellStyle</c>): el fondo persistido de la columna y el gris
    ///   de la oculta son datos del usuario.
    /// </summary>
    public partial class FormColumnasAPU
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>
        /// y después de <c>CargarColumnas</c> (para no ser pisada por el
        /// estado inicial del status).
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana y aire alrededor de las dos mitades del
            // splitter: fondo central del tema. SplitterDistance lo fija el
            // propio formulario (Shown) y aquí no se toca.
            BackColor = SoproTheme.Colors.CenterBg;
            splitMain.Panel1.BackColor = SoproTheme.Colors.CenterBg;
            splitMain.Panel2.BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarGrid();
            TemarFormato();
            TemarPie();
            TemarStatus();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // Título estático: primer plano del encabezado de diálogo,
            // resuelto contra la paleta activa. Fuente y texto intactos.
            lblTitulo.BackColor = Color.Transparent;
            lblTitulo.ForeColor = SoproTheme.Colors.OnHeader;
        }

        /// <summary>
        /// Handler estable (método con nombre) para poder des-suscribirlo antes
        /// de suscribirlo: no acumula pintados si el tema se aplica de nuevo.
        /// Sólo dibuja el hairline: ninguna geometría.
        /// </summary>
        private void PanelTop_TemaPaint(object? sender, PaintEventArgs e)
        {
            var rect = panelTop.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var pen = new Pen(SoproTheme.Colors.HeaderBottom);
            e.Graphics.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        /// <summary>
        /// Chrome A NIVEL DE REJILLA del grid: fondo, líneas y encabezado de
        /// columna compartido, más los colores de selección del estilo base.
        /// Los estilos POR FILA (fondo persistido de la columna y gris de la
        /// oculta) son datos del usuario y no se tocan: al leer-
        /// mutar-reasignar el estilo COMPARTIDO del control, las filas que no
        /// definen fondo heredan la superficie y las que sí lo definen
        /// siguen ganando por precedencia. Anchos, alturas, orden,
        /// visibilidad y lectura de datos intactos.
        /// </summary>
        private void TemarGrid()
        {
            dgvColumnas.BackgroundColor = SoproTheme.Colors.Surface;
            dgvColumnas.GridColor = SoproTheme.Colors.GridLine;
            dgvColumnas.EnableHeadersVisualStyles = false;

            var encabezado = dgvColumnas.ColumnHeadersDefaultCellStyle;
            encabezado.BackColor = SoproTheme.Colors.HeaderBg;
            encabezado.ForeColor = SoproTheme.Colors.Ink;
            encabezado.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezado.SelectionForeColor = SoproTheme.Colors.Ink;
            dgvColumnas.ColumnHeadersDefaultCellStyle = encabezado;

            // Selección de fila completa con los tokens del preset (el fondo
            // de celda base NO se fija aquí: lo resuelve la cascada de
            // estilos por fila existente). Patrón read-mutate-assign-back:
            // mutar el getter directo se pierde en este runtime.
            var baseStyle = dgvColumnas.DefaultCellStyle;
            baseStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            baseStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvColumnas.DefaultCellStyle = baseStyle;
        }

        private void TemarFormato()
        {
            // Carril derecho: aire del cuerpo con tarjetas en superficie.
            panelFormato.BackColor = SoproTheme.Colors.CenterBg;

            // Rótulo de la columna seleccionada: acento de marca, mismo
            // registro que el módulo hermano de columnas del presupuesto.
            lblColumnaSeleccionada.BackColor = Color.Transparent;
            lblColumnaSeleccionada.ForeColor = SoproTheme.Colors.Brand;

            // Tarjetas de formato: superficie del tema; su ForeColor en Ink2
            // viste el rótulo del grupo y los rótulos de campo que heredan
            // (el Designer no les fija color). Las muestras de color
            // (btnColor*) y la vista previa (lblPreview*) quedan FUERA: son
            // datos del formato que el usuario edita.
            foreach (var grupo in new[] { grpEncabezado, grpContenido, grpPreview })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Editores: superficie del tema con tinta de dato. Los Items,
            // SelectedIndex y Value no se tocan: el combo de fuentes lo
            // posee CargarFuentes y el panel CargarFormatoEnPanel. Los
            // botones +/- de los numéricos se alinean con la misma superficie.
            cboFuente.BackColor = SoproTheme.Colors.Surface;
            cboFuente.ForeColor = SoproTheme.Colors.Ink;
            cboFuenteContenido.BackColor = SoproTheme.Colors.Surface;
            cboFuenteContenido.ForeColor = SoproTheme.Colors.Ink;
            cboAlineacion.BackColor = SoproTheme.Colors.Surface;
            cboAlineacion.ForeColor = SoproTheme.Colors.Ink;

            nudTamaño.BackColor = SoproTheme.Colors.Surface;
            nudTamaño.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudTamaño.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;

            nudTamañoContenido.BackColor = SoproTheme.Colors.Surface;
            nudTamañoContenido.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudTamañoContenido.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;

            // Casilla: sólo color (Checked lo posee CargarFormatoEnPanel).
            // La fuente Negrita del Designer queda intacta.
            chkNegrita.BackColor = SoproTheme.Colors.Surface;
            chkNegrita.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarPie()
        {
            // Banda inferior de comandos: superficie secundaria del tema.
            panelButtons.BackColor = SoproTheme.Colors.SecondaryBg;

            // Restaurar: secundario con hairline. Enabled lo posee el panel
            // de formato (se habilita al seleccionar columna); aquí no se toca.
            TemarBotonSecundario(btnRestaurar);

            // Cerrar: salida primaria de marca (registro del Designer).
            btnCerrar.FlatAppearance.BorderSize = 0;
            btnCerrar.ForeColor = SoproTheme.Colors.OnBrand;
            btnCerrar.BackColor = SoproTheme.Colors.RibbonActive;
            btnCerrar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnCerrar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;
        }

        /// <summary>
        /// Botón secundario: superficie con hairline del tema y estados
        /// hover/presionado de la paleta. Sólo colores: Text, Size, eventos,
        /// FlatStyle y Enabled intactos.
        /// </summary>
        private void TemarBotonSecundario(Button boton)
        {
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.ForeColor = SoproTheme.Colors.Ink2;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        private void TemarStatus()
        {
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            lblStatus.ForeColor = SoproTheme.Colors.Muted;
        }
    }
}
