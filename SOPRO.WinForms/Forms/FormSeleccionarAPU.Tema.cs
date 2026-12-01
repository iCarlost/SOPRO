using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del selector de matrices APU (issue #243): viste el chrome propio del
    /// formulario compartido por el diálogo independiente
    /// (<c>ApuSelectorDialogService</c>) y el host embebido del workspace
    /// (<c>SelectorApuEmbebidoControl</c>), con los tokens de la paleta activa del
    /// proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro) y con el módulo hermano de
    /// insumos (#241).
    ///
    /// NO toca la carga de matrices (<c>CargarMatricesProyectoActual</c>), la
    /// búsqueda transversal, la aceptación (<c>btnAceptar_Click</c>) ni la
    /// creación/edición de matrices. Los <c>Items</c>/<c>SelectedIndex</c> de los
    /// combos los poseen <c>PopulateProyectoCombo</c>/<c>InitializeTipoSelector</c>;
    /// el <c>Value</c> del numérico de cantidad y todos los textos quedan intactos,
    /// igual que las fuentes y la geometría del Designer. Los estilos de fila
    /// existentes (base, alternas y selección) se preservan tal cual.
    ///
    /// El grid es SOLO chrome: fondo, líneas y encabezado de columna. Ni el
    /// <c>DefaultCellStyle</c> del grid ni el de filas alternas (zebra): el
    /// relleno de fila alterna lo fija <c>AplicarEstiloSOPRO</c> y la selección
    /// de fila completa usa <c>SelBg</c> con tinta negra
    /// (<c>ApplySelectorGridSelectionStyle</c>); esa semántica de contraste no
    /// se altera. El contorno de la celda activa se tokeniza en
    /// <c>FormSeleccionarAPU.cs</c> (<see cref="SoproTheme"/>.Colors.BrandMd).
    /// El menú contextual de favoritos queda nativo.
    ///
    /// La aplicación es idempotente: corre al final del constructor (diálogo) y de
    /// nuevo tras <c>ConfigureForEmbeddedHost</c> (embebido), porque esa
    /// composición declara superficies propias del layout; en modo embebido el
    /// cuerpo queda con <see cref="SoproTheme"/>.Colors.Surface, que es blanco en
    /// los tres presets y coincide con el blanco que la ruta <c>Resize</c>
    /// (<c>ApplyEmbeddedHostLayout</c>) reaplica: sin conflictos de paleta ni
    /// cambios de layout.
    /// </summary>
    public partial class FormSeleccionarAPU
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>,
        /// el estilo corporativo del constructor y, en modo embebido, tras
        /// <c>ConfigureForEmbeddedHost</c>. Sólo colores y estados de relieve;
        /// idempotente, puede volver a llamarse sin acumular pintados.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: superficie del tema (blanco en los tres
            // presets). La ruta Resize del modo embebido reaplica blanco en cada
            // cambio de tamaño: mismo token, sin conflicto de paleta.
            BackColor = SoproTheme.Colors.Surface;

            TemarHeader();
            TemarBusqueda();
            TemarResumen();
            TemarBotones();
            TemarGrid();
            TemarEstado();
        }

        private void TemarHeader()
        {
            // Banda de encabezado del diálogo: HeaderDark con hairline inferior.
            // En modo embebido la banda queda oculta (lo posee
            // ApplyEmbeddedHostLayout); se viste igual para conservar la
            // semántica del diálogo independiente.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // Título estático: primer plano del encabezado de diálogo, resuelto
            // contra la paleta activa. Fuente y texto intactos (el texto real lo
            // fija el modo: "Seleccionar Matriz" en embebido).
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
            // Rótulo de búsqueda: texto de lectura sobre el cuerpo del tema.
            // Texto y fuente intactos.
            lblBuscar.ForeColor = SoproTheme.Colors.Ink2;

            // Caja de búsqueda: superficie del tema con tinta; el filtro que lee
            // la búsqueda transversal no se toca (texto/eventos intactos).
            txtBuscar.BackColor = SoproTheme.Colors.Surface;
            txtBuscar.ForeColor = SoproTheme.Colors.Ink;

            // Combos de tipo y de proyecto/origen: sólo color y relieve; nunca
            // Items ni SelectedIndex (los poseen InitializeTipoSelector y
            // PopulateProyectoCombo). El desplegable queda nativo.
            _cboTipo.FlatStyle = FlatStyle.Flat;
            _cboTipo.BackColor = SoproTheme.Colors.Surface;
            _cboTipo.ForeColor = SoproTheme.Colors.Ink;
            _cboProyecto.FlatStyle = FlatStyle.Flat;
            _cboProyecto.BackColor = SoproTheme.Colors.Surface;
            _cboProyecto.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarResumen()
        {
            // Tarjeta de resumen (Cantidad/Unidad/Costo/Importe): superficie del
            // tema. La geometría y el borde los poseen el Designer y el layout
            // embebido; aquí sólo color. El ancho/las visibilidades no se tocan.
            panelInfo.BackColor = SoproTheme.Colors.Surface;

            // Rótulos de los grupos métricos: tinta secundaria de lectura.
            lblCantidadLabel.ForeColor = SoproTheme.Colors.Ink2;
            lblUnidadLabel.ForeColor = SoproTheme.Colors.Ink2;
            lblCostoLabel.ForeColor = SoproTheme.Colors.Ink2;
            lblImporteLabel.ForeColor = SoproTheme.Colors.Ink2;

            // Valores de dato: tinta plena; los valores monetarios con acento
            // corporativo pasan a la marca del preset. Textos intactos.
            lblUnidad.ForeColor = SoproTheme.Colors.Ink;
            lblCostoUnitario.ForeColor = SoproTheme.Colors.Brand;
            lblImporte.ForeColor = SoproTheme.Colors.Brand;

            // Numérico de cantidad: superficie con tinta; el área editable
            // interna y los botones +/- del sistema se alinean con la misma
            // superficie (glifos nativos intactos). Value/Min/Max/Decimals y los
            // eventos nunca se tocan; en embebido su edición alimenta
            // CantidadActualVisible, que el host lee antes de disponer el
            // selector.
            nudCantidad.BackColor = SoproTheme.Colors.Surface;
            nudCantidad.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudCantidad.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;
        }

        private void TemarBotones()
        {
            // Acciones internas (visibles en el diálogo; ocultas en embebido por
            // ApplyEmbeddedHostLayout). Se visten en ambos modos para conservar
            // su semántica si se muestran. Asignar y Nueva Matriz: primaria de
            // marca (el glifo blanco de Nueva Matriz lo fijó
            // ApplyCorporateVisuals y sigue legible sobre RibbonActive en los
            // tres presets). Texto, DialogResult, Enabled y eventos intactos.
            TemarBotonPrimario(btnAceptar);
            TemarBotonPrimario(btnNuevaMatriz);

            // Editar: secundario con hairline (mismo registro que los botones de
            // diálogo sobre superficies claras). Enabled lo controla la
            // selección del grid.
            TemarBotonSecundario(btnEditarMatriz);

            // Cancelar: salida neutral, apagada sin competir con la primaria.
            TemarBotonSecundario(btnCancelar, textoApagado: true);
        }

        /// <summary>
        /// Botón primario: acento activo del preset con estados hover/presionado
        /// de la paleta. Sólo colores.
        /// </summary>
        private void TemarBotonPrimario(Button boton)
        {
            boton.FlatAppearance.BorderSize = 0;
            boton.ForeColor = SoproTheme.Colors.OnBrand;
            boton.BackColor = SoproTheme.Colors.RibbonActive;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;
        }

        /// <summary>
        /// Botón secundario: superficie con hairline del tema y estados
        /// hover/presionado de la paleta. Sólo colores.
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
            // NADA de DefaultCellStyle del grid: la selección de fila completa
            // (SelBg con tinta negra) la fijó ApplySelectorGridSelectionStyle y
            // esa semántica de contraste no se altera.
            dgvMatrices.BackgroundColor = SoproTheme.Colors.Surface;
            dgvMatrices.GridColor = SoproTheme.Colors.GridLine;
            dgvMatrices.EnableHeadersVisualStyles = false;

            // Encabezado de columna a nivel de grid: toda columna sin estilo
            // propio de encabezado lo hereda. Patrón read-mutate-assign-back: el
            // getter devuelve una copia desechable. La fuente que fijó
            // AplicarEstiloSOPRO se conserva (misma métrica, geometría intacta).
            var encabezados = dgvMatrices.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            dgvMatrices.ColumnHeadersDefaultCellStyle = encabezados;

            // Zebra y estilos de fila NO se tocan: el relleno de fila alterna
            // (AplicarEstiloSOPRO) y los SelectionBackColor/SelectionForeColor de
            // fila alterna (ApplySelectorGridSelectionStyle, selección uniforme
            // sobre el zebra) conservan sus valores existentes.
        }

        private void TemarEstado()
        {
            // Barra de estado: banda plana en el token de encabezado del grid,
            // cuadrada (el renderer sustituye el gradiente nativo por un relleno
            // plano con hairline superior). Queda oculta en modo embebido (lo
            // posee ApplyEmbeddedHostLayout); aquí sólo color de la banda y del
            // ítem. El texto que escriben la carga, la búsqueda y los favoritos
            // queda intacto.
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            statusStrip.Renderer = new RendererStatusSelectorApu();
            lblStatus.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Renderer mínimo de la barra de estado del selector: relleno plano en
        /// el token de encabezado y hairline superior de 1px, sin bordes
        /// redondeados ni gradiente nativo. Sólo afecta a esta barra (el menú
        /// contextual de favoritos queda nativo).
        /// </summary>
        private sealed class RendererStatusSelectorApu : ToolStripProfessionalRenderer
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
