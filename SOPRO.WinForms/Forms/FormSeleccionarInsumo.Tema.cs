using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del selector/importador de insumos (issue #241): viste el chrome y
    /// los controles propios del formulario con los tokens de la paleta activa
    /// del proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro) y con los módulos hermanos de
    /// la familia de insumos (#207 catálogos, #221 explosión).
    ///
    /// NO toca la carga (<c>CargarInsumosActuales</c>/<c>CargarInsumosExternos</c>),
    /// el filtro y la búsqueda transversal, la aceptación/importación
    /// (<c>btnAceptar_Click</c>), la selección acumulada ni los favoritos.
    /// Los <c>Items</c>/<c>SelectedIndex</c> del combo de origen los poseen
    /// <c>PopulateProyectoCombo</c>/<c>SelectScopeInCombo</c>; la visibilidad
    /// por modo la posee <c>ConfigurarFormulario</c> (aquí nunca se pisa); el
    /// <c>Value</c> del numérico de cantidad y todos los textos quedan
    /// intactos, igual que las fuentes y la geometría del Designer.
    ///
    /// El grid es SOLO chrome: fondo, líneas y encabezado de columna. Ni el
    /// <c>DefaultCellStyle</c> del grid ni el de filas: el estado acumulado y
    /// toda selección de fila usan <see cref="SystemColors.Highlight"/> + blanco
    /// (<c>ApplyAccumulatedState</c>) y esa semántica de contraste no se
    /// altera. El menú contextual de favoritos y los diálogos de archivo
    /// nativos quedan tal cual.
    /// </summary>
    public partial class FormSeleccionarInsumo
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>,
        /// <c>ConfigurarFormulario</c> y la primera carga del grid: aquí sólo
        /// se asignan estilos, así que el orden respecto de la carga es libre,
        /// pero la costura aprobada corre al final del constructor. Sólo
        /// colores y estados de relieve: idempotente, puede volver a llamarse
        /// sin acumular pintados.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (aire alrededor del
            // grid y de las bandas).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarBusqueda();
            TemarFiltroMO();
            TemarBotones();
            TemarGrid();
            TemarPie();
            TemarEstado();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // Título estático: primer plano del encabezado de diálogo,
            // resuelto contra la paleta activa (≥12:1 sobre HeaderDark).
            // Fuente/texto intactos (el texto real lo fija ConfigurarFormulario).
            lblTitulo.BackColor = Color.Transparent;
            lblTitulo.ForeColor = SoproTheme.Colors.OnHeader;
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

        private void TemarBusqueda()
        {
            // Rótulos de búsqueda y origen: texto de lectura sobre el cuerpo
            // del tema (≥5:1 en los tres presets). Texto y fuente intactos.
            lblBuscar.ForeColor = SoproTheme.Colors.Ink2;
            lblProyecto.ForeColor = SoproTheme.Colors.Ink2;

            // Caja de búsqueda: superficie del tema con tinta; el filtro que
            // lee Filtro() no se toca (texto/eventos quedan intactos).
            txtBuscar.BackColor = SoproTheme.Colors.Surface;
            txtBuscar.ForeColor = SoproTheme.Colors.Ink;

            // Combo de origen: sólo color y relieve; nunca Items ni
            // SelectedIndex (los poseen PopulateProyectoCombo y
            // SelectScopeInCombo). El desplegable queda nativo.
            cboProyecto.FlatStyle = FlatStyle.Flat;
            cboProyecto.BackColor = SoproTheme.Colors.Surface;
            cboProyecto.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarFiltroMO()
        {
            // Banda del filtro de mano de obra: superficie del tema (es chrome
            // flotante sobre el cuerpo; su Visible lo posee
            // ConfigurarFormulario y aquí nunca se pisa).
            panelFiltroMO.BackColor = SoproTheme.Colors.Surface;

            // Radios: sólo color (Checked/TabIndex/eventos los posee la lógica
            // de cuadrillas). Con UseVisualStyleBackColor en false el glifo y
            // la cara toman los colores del tema en lugar del gris nativo.
            foreach (var radio in new[] { rbMOTodos, rbMOIndividual, rbMOCuadrillas })
            {
                radio.UseVisualStyleBackColor = false;
                radio.BackColor = SoproTheme.Colors.Surface;
                radio.ForeColor = SoproTheme.Colors.Ink2;
            }
        }

        private void TemarBotones()
        {
            // Agregar/Importar: acción primaria de marca. Texto (incluido el
            // cambio de ConfigurarFormulario), DialogResult, AcceptButton y
            // eventos intactos.
            btnAceptar.FlatAppearance.BorderSize = 0;
            btnAceptar.ForeColor = SoproTheme.Colors.OnBrand;
            btnAceptar.BackColor = SoproTheme.Colors.RibbonActive;
            btnAceptar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnAceptar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Nuevo: secundario con hairline (mismo registro que los botones
            // de diálogo sobre superficies claras). Se viste aunque
            // ConfigurarFormulario lo oculte en modo catálogo, para conservar
            // su semántica si se muestra.
            TemarBotonSecundario(btnNuevoInsumo);

            // Cancelar: salida neutral, apagada sin competir con la primaria
            // (mismo registro que las salidas de los módulos hermanos).
            TemarBotonSecundario(btnCancelar, textoApagado: true);
        }

        /// <summary>
        /// Botón secundario: superficie con hairline del tema y estados
        /// hover/presionado de la paleta. Sólo colores: Text, Size,
        /// FlatStyle (ya plano en el Designer), Enabled y eventos intactos.
        /// </summary>
        private void TemarBotonSecundario(Button boton, bool textoApagado = false)
        {
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.ForeColor = textoApagado ? SoproTheme.Colors.Muted : SoproTheme.Colors.Ink2;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        private void TemarGrid()
        {
            // Canvas de rejilla: fondo, líneas y encabezado de columna. En los
            // tres presets Surface es blanco, así que el cuerpo de la hoja
            // conserva su lectura sobre las filas existentes.
            //
            // NADA de DefaultCellStyle del grid ni de filas: el estado
            // acumulado y toda selección de fila usan SystemColors.Highlight +
            // blanco (ApplyAccumulatedState) y esa semántica no se altera.
            dgvInsumos.BackgroundColor = SoproTheme.Colors.Surface;
            dgvInsumos.GridColor = SoproTheme.Colors.GridLine;
            dgvInsumos.EnableHeadersVisualStyles = false;

            // Encabezado de columna a nivel de grid: toda columna sin estilo
            // propio lo hereda (ninguna lo tiene aquí). Patrón
            // read-mutate-assign-back: el getter devuelve una copia desechable.
            var encabezados = dgvInsumos.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezados.Font = SoproTheme.Fonts.GridHeader;
            dgvInsumos.ColumnHeadersDefaultCellStyle = encabezados;
        }

        private void TemarPie()
        {
            // Tarjeta inferior de cantidad: superficie del tema. El borde
            // FixedSingle del Designer y la geometría quedan intactos.
            panelBottom.BackColor = SoproTheme.Colors.Surface;

            // Rótulo "Cantidad:" (negrita del Designer) y unidad mostrada:
            // tinta de dato activa. Textos intactos (el "---" inicial lo
            // actualiza la selección).
            lblCantidadLabel.ForeColor = SoproTheme.Colors.Ink;
            lblUnidad.ForeColor = SoproTheme.Colors.Ink;

            // Numérico de cantidad: superficie con tinta; el área editable
            // interna y los botones +/- del sistema se alinean con la misma
            // superficie (glifos nativos intactos). Value/Min/Max/Decimals
            // nunca se tocan; Visible lo posee ConfigurarFormulario.
            nudCantidad.BackColor = SoproTheme.Colors.Surface;
            nudCantidad.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudCantidad.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;
        }

        private void TemarEstado()
        {
            // Barra de estado: banda plana en el token de encabezado del grid,
            // cuadrada (el renderer sustituye el gradiente nativo por un
            // relleno plano con hairline superior). El texto que escriben la
            // carga, la búsqueda y los favoritos queda intacto: aquí sólo
            // color de la banda y del ítem.
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            statusStrip.Renderer = new RendererStatusSelector();
            lblStatus.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Renderer mínimo de la barra de estado del módulo: relleno plano en
        /// el token de encabezado y hairline superior de 1px, sin bordes
        /// redondeados ni gradiente nativo. Sólo afecta a esta barra (el menú
        /// contextual de favoritos queda nativo).
        /// </summary>
        private sealed class RendererStatusSelector : ToolStripProfessionalRenderer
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
