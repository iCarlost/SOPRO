using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de columnas del presupuesto (issue #237): viste el
    /// chrome y los controles propios del diálogo con los tokens de la paleta
    /// activa del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos (Presupuesto #223, Porcentajes #229, Financiamiento #219).
    ///
    /// Sólo colores: layout, geometría, fuentes, splitter, tamaño de ventana,
    /// <c>Text</c>, <c>StartPosition</c> y comportamiento quedan intactos.
    /// Nunca toca valores ni estado funcional: no llama a
    /// <c>CargarFuentes</c>/<c>CargarColumnas</c>/servicios, no muta
    /// <c>Items</c>/<c>SelectedIndex</c>/<c>Value</c>/<c>Checked</c>,
    /// <c>Enabled</c>, <c>ReadOnly</c> ni los flags de bloqueo
    /// (<c>_mutacionesBloqueadas</c>, <c>Requiere*</c>). Es idempotente: puede
    /// volver a llamarse sin acumular pintados ni suscripciones.
    ///
    /// Exclusiones deliberadas:
    /// - <c>btnColorFondo</c>/<c>btnColorTexto</c>: son muestras literales del
    ///   formato que el usuario edita (fondo/texto); sus colores los poseen
    ///   <c>CargarFormatoEnPanel</c>/<c>ActualizarPreview</c>.
    /// - <c>lblPreview</c>: su fuente y colores los posee
    ///   <c>ActualizarPreview</c> (muestra el formato real de la columna).
    /// - Estilos por FILA del grid (<see cref="DataGridViewRow.DefaultCellStyle"/>):
    ///   el fondo persistido de la columna y el gris de la oculta son datos.
    /// </summary>
    public partial class FormColumnasPersonalizadas
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>
        /// y después de <c>CargarColumnas</c> (para no ser pisada por el
        /// estado inicial del status), y es idempotente: puede volver a
        /// llamarse como costura de reaplicado.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana y aire alrededor de las dos mitades del
            // splitter: fondo central del tema.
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
            // resuelto contra la paleta activa (blanco / casi blanco,
            // ≥12:1 sobre HeaderDark). Fuente y texto intactos.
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
            // registro que los datos destacados de los módulos hermanos.
            lblColumnaSeleccionada.BackColor = Color.Transparent;
            lblColumnaSeleccionada.ForeColor = SoproTheme.Colors.Brand;

            // Tarjetas de formato: superficie del tema; su ForeColor en Ink2
            // viste el rótulo del grupo y los rótulos de campo que heredan
            // (el Designer no les fija color).
            foreach (var grupo in new[] { grpFuente, grpAlineacion, grpColores, grpPreview })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Editores: superficie del tema con tinta de dato. Los Items,
            // SelectedIndex, Value y su DataSource no se tocan: el combo de
            // fuentes y el de alineación los posee CargarFuentes y
            // CargarFormatoEnPanel. Los botones +/- del numérico se alinean
            // con la misma superficie.
            cboFuente.BackColor = SoproTheme.Colors.Surface;
            cboFuente.ForeColor = SoproTheme.Colors.Ink;
            cboAlineacion.BackColor = SoproTheme.Colors.Surface;
            cboAlineacion.ForeColor = SoproTheme.Colors.Ink;

            nudTamaño.BackColor = SoproTheme.Colors.Surface;
            nudTamaño.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudTamaño.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;

            // Casillas: sólo color (Checked lo posee CargarFormatoEnPanel).
            // La fuente Negrita/Cursiva del Designer queda intacta.
            chkNegrita.BackColor = SoproTheme.Colors.Surface;
            chkNegrita.ForeColor = SoproTheme.Colors.Ink2;
            chkCursiva.BackColor = SoproTheme.Colors.Surface;
            chkCursiva.ForeColor = SoproTheme.Colors.Ink2;

            TemarBotonesFormato();
        }

        private void TemarBotonesFormato()
        {
            // Aplicar a todas: acción primaria de marca (mismo patrón que
            // Porcentajes y FSR). Texto/eventos intactos.
            btnAplicarATodas.FlatAppearance.BorderSize = 0;
            btnAplicarATodas.ForeColor = SoproTheme.Colors.OnBrand;
            btnAplicarATodas.BackColor = SoproTheme.Colors.RibbonActive;
            btnAplicarATodas.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnAplicarATodas.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Restaurar: secundario con hairline. Enabled lo posee
            // CargarColumnas y BloquearMutaciones; aquí nunca se toca.
            TemarBotonSecundario(btnRestaurarFormato);
        }

        private void TemarPie()
        {
            // Banda inferior de comandos: superficie secundaria del tema.
            panelButtons.BackColor = SoproTheme.Colors.SecondaryBg;

            // Comandos de edición: secundarios con hairline sobre la banda.
            TemarBotonSecundario(btnNueva);
            TemarBotonSecundario(btnEliminar);
            TemarBotonSecundario(btnPredeterminadas);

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
