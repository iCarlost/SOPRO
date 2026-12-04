using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo de Presupuesto (issue #223): viste el chrome propio del
    /// formulario con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// Alcance SOLO chrome: header (<c>panelTop</c>, estilo de
    /// <c>lblProyecto</c>), toolbar principal (incluido el botón dinámico
    /// <c>btnReajustarCosto</c>), toolbar del área de trabajo (con píldoras de
    /// estado activo recomputadas vía <c>ActualizarEstadoWorkspace</c>), barra
    /// de estado y chrome A NIVEL DE REJILLA del grid (fondo, líneas y
    /// encabezados compartidos).
    ///
    /// NO toca: el título editable (<c>lblTitulo</c> y su botón de edición los
    /// posee <see cref="EditableReportTitleHelper"/>), la fila de chips de
    /// porcentajes (colores afinados para el header oscuro), el cuerpo del
    /// panel de matrices embebido ni el selector APU embebido
    /// (<c>FormColumnasPersonalizadas</c> y <c>SelectorApuEmbebidoControl</c>
    /// quedan fuera), ni el formato del usuario por columna. El autocompletado
    /// y el preview de APU, excluidos de #223, se tematizan por separado en
    /// <c>FormPresupuesto.AutocompleteApu.TemarAutocompleteApu</c> (issue #273).
    ///
    /// Invariantes de columnas: el chrome del grid se fija en los estilos
    /// COMPARTIDOS del <see cref="Controls.PresupuestoDataGridView"/> para que
    /// herede a las columnas actuales, ocultas, añadidas y a las que
    /// <c>CargarColumnasPersonalizadas</c> reconstruye tras cada recarga o
    /// diálogo (incluido el caso todo-oculto con columnas temporales). Nunca se
    /// enumeran columnas ni se tocan estilos de columna/celda/fila, Tag, orden,
    /// ancho, <c>DisplayIndex</c> ni visibilidad; <c>colId</c>,
    /// <c>colNumero</c>, <c>colRelleno</c> y las columnas temporales conservan
    /// su comportamiento. Sin escrituras (<c>SaveChanges</c>,
    /// <c>PersistirOrdenColumnas</c>, eventos de ancho, servicios).
    /// </summary>
    public partial class FormPresupuesto
    {
        /// <summary>
        /// Relleno de la píldora activa del workspace: token de selección del
        /// preset (reemplazo temático del histórico <c>#DDEBF7</c>, casi
        /// idéntico en el preset azul). Lo consume
        /// <c>ActualizarEstadoWorkspace</c> para que el estado activo se
        /// recompute siempre con el tema vigente.
        /// </summary>
        internal static Color RellenoPildoraActiva => SoproTheme.Colors.SelBg;

        /// <summary>
        /// Aplica el tema completo del módulo. Idempotente: puede volver a
        /// llamarse para reaplicar el chrome. No recalcula estado del workspace:
        /// el estado de las píldoras lo posee <c>ActualizarEstadoWorkspace</c>,
        /// que ya consume <see cref="RellenoPildoraActiva"/> (token del preset).
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana y aire del workspace: fondo central del tema
            // (lo usa también el ChromeFlotanteHost como aire de las tarjetas).
            AplicarTemaFondo();

            TemarHeader();
            TemarToolbarPrincipal();
            TemarToolbarWorkspace();
            TemarStatus();

            // Autocompletado y preview de APU (issue #273, excluido de #223):
            // viste la lista desplegable y la tarjeta de vista previa.
            TemarAutocompleteApu();
        }

        /// <summary>
        /// Fondo que capturan los <c>ChromeFlotanteHost</c> al construirse:
        /// DEBE fijarse ANTES de <c>AplicarChromeFlotante</c> (el host toma el
        /// <see cref="Form.BackColor"/> y el fondo de <c>panelMatrices</c> como
        /// aire de la tarjeta). No hospeda ni reparenta nada.
        /// </summary>
        internal void AplicarTemaFondo()
        {
            BackColor = SoproTheme.Colors.CenterBg;
            panelMatrices.BackColor = SoproTheme.Colors.CenterBg;
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            // Los chips de porcentajes ya están afinados para el header oscuro
            // (rellenos translúcidos): aquí no se repasan.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo y su botón de edición NO se tocan: los posee el helper
            // del título editable (configurado o fallback sobre HeaderDark).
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

        /// <summary>
        /// Toolbar principal de comandos. Reaplicable: cubre también el botón
        /// dinámico <c>btnReajustarCosto</c> creado por
        /// <c>InicializarBotonReajustarCosto</c> en el constructor.
        /// </summary>
        private void TemarToolbarPrincipal()
        {
            panelToolbar.BackColor = SoproTheme.Colors.SecondaryBg;
            panelToolbar.Renderer = new RendererToolbarPresupuesto();

            foreach (ToolStripItem item in panelToolbar.Items)
            {
                item.BackColor = SoproTheme.Colors.SecondaryBg;
                item.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Comandos de acción en tinta plena; salida apagada, sin competir.
            btnToggleMatrices.ForeColor = SoproTheme.Colors.Ink;
            btnColumnas.ForeColor = SoproTheme.Colors.Ink;
            btnImportarExcel.ForeColor = SoproTheme.Colors.Ink;
            btnExplosion.ForeColor = SoproTheme.Colors.Ink;
            if (_btnReajustarCosto != null)
                _btnReajustarCosto.ForeColor = SoproTheme.Colors.Ink;
            btnCerrar.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Toolbar del área de trabajo: misma banda secundaria que la toolbar
        /// principal, con renderer que conserva la píldora activa (su relleno
        /// ES el estado y el hover no debe taparlo). El estado de las píldoras
        /// lo recomputa <c>ActualizarEstadoWorkspace</c> (única fuente, ya con
        /// el token del tema); el menú desplegable de posición queda nativo.
        /// </summary>
        private void TemarToolbarWorkspace()
        {
            workspaceToolbar.BackColor = SoproTheme.Colors.SecondaryBg;
            workspaceToolbar.Renderer = new RendererToolbarPresupuesto(conservarPildoras: true);

            lblWorkspaceTitulo.ForeColor = SoproTheme.Colors.Muted;
            btnWorkspacePosicion.ForeColor = SoproTheme.Colors.Ink2;
            btnWorkspaceMatriz.ForeColor = SoproTheme.Colors.Ink2;
            btnWorkspaceSelector.ForeColor = SoproTheme.Colors.Ink2;
            btnWorkspaceCerrar.ForeColor = SoproTheme.Colors.Muted;

            // El estado de las píldoras (activo/inactivo, Enabled, fuente) NO se
            // recolorea aquí: <c>ActualizarEstadoWorkspace</c> es el dueño del
            // estado y ya recomputa los rellenos con <see cref="RellenoPildoraActiva"/>
            // en cada transición del workspace y en la carga inicial.
        }

        private void TemarStatus()
        {
            // Barra de estado: banda de encabezado del grid, cuadrada y plana
            // (el renderer solo pinta el hairline superior, sin bordes
            // redondeados). El total de costo directo sube a tinta de dato.
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            statusStrip.Renderer = new RendererStatusPresupuesto();
            lblTotalConceptos.ForeColor = SoproTheme.Colors.Muted;
            lblCostoDirecto.ForeColor = SoproTheme.Colors.Ink;
        }

        /// <summary>
        /// Chrome a nivel de rejilla del presupuesto. Idempotente y reaplicable:
        /// se fija en los estilos COMPARTIDOS del grid (no por columna) para que
        /// herede a las columnas actuales, ocultas, añadidas y a las que
        /// <c>CargarColumnasPersonalizadas</c> reconstruye tras cada recarga o
        /// diálogo (incluido el caso todo-oculto con columnas temporales).
        ///
        /// Sólo toca fondo, líneas y encabezados: ni zebra, ni estilos de
        /// columna/celda/fila (el formato del usuario y la cascada de
        /// CellFormatting quedan intactos), ni la columna de relleno.
        /// Debe llamarse DESPUÉS de <c>DgvCeldaHelper.Aplicar</c>, que fija
        /// tonos duros en los encabezados de fila.
        /// </summary>
        internal void AplicarTemaGrids()
        {
            // Surface es blanco en los tres presets: el cuerpo de la hoja
            // permanece blanco y la cascada de formato sobre filas tipadas
            // (blanco/negro) se respeta tal cual.
            dgvPresupuesto.BackgroundColor = SoproTheme.Colors.Surface;
            dgvPresupuesto.GridColor = SoproTheme.Colors.GridLine;
            dgvPresupuesto.EnableHeadersVisualStyles = false;

            // Encabezados de columna a nivel de grid: toda columna los hereda.
            var encabezados = dgvPresupuesto.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezados.Font = SoproTheme.Fonts.GridHeader;
            dgvPresupuesto.ColumnHeadersDefaultCellStyle = encabezados;

            // Encabezados de fila: DgvCeldaHelper fija un gris claro y un azul
            // de selección duros tras su llamada; se re-mapea al preset sin
            // editar el helper compartido (mismo patrón read-mutate-assign-back).
            var encabezadosFila = dgvPresupuesto.RowHeadersDefaultCellStyle;
            encabezadosFila.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadosFila.ForeColor = SoproTheme.Colors.Ink2;
            encabezadosFila.SelectionBackColor = SoproTheme.Colors.SelBg;
            encabezadosFila.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvPresupuesto.RowHeadersDefaultCellStyle = encabezadosFila;
        }

        /// <summary>
        /// Renderer de las toolbars del módulo (principal y workspace): fondo
        /// plano en superficie secundaria, estados hover/presionado con tokens
        /// MÁS contorno de marca (los rellenos solos quedan ~1:1 contra la
        /// banda; el contorno aporta el ≥3:1 de affordance). Sin borde general
        /// (ChromeFlotanteHost dibuja el hairline de la tarjeta).
        ///
        /// Cubre ambas rutas de la API de renderizado de comandos:
        /// <see cref="ToolStripButton"/> (<c>OnRenderButtonBackground</c>) y
        /// <see cref="ToolStripDropDownButton"/> (<c>OnRenderDropDownButtonBackground</c>,
        /// el botón "Posición" del workspace). Con <paramref name="conservarPildoras"/>
        /// (workspace), un ítem con relleno EXPLÍCITO no transparente (píldora
        /// activa en <see cref="RellenoPildoraActiva"/>) conserva su relleno en
        /// hover/presionado: el relleno es su estado. Texto deshabilitado y
        /// flecha del desplegable usan el token apagado del tema.
        /// </summary>
        private sealed class RendererToolbarPresupuesto : ToolStripProfessionalRenderer
        {
            private readonly bool _conservarPildoras;

            public RendererToolbarPresupuesto(bool conservarPildoras = false)
                => _conservarPildoras = conservarPildoras;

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
                => PintarFondoComando(e);

            /// <summary>
            /// Ruta explícita del <see cref="ToolStripDropDownButton"/> ("Posición"
            /// del workspace): la API de renderizado separa el DropDownButton del
            /// ToolStripButton, así que se cubre la suya delegando en la MISMA
            /// lógica de fondo. El menú desplegable sigue nativo.
            /// </summary>
            protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
                => PintarFondoComando(e);

            /// <summary>
            /// Fondo común de comandos (Button y DropDownButton): hover/presionado
            /// con tokens de la paleta activa MÁS contorno de marca; la píldora
            /// activa del workspace conserva su relleno explícito.
            /// </summary>
            private void PintarFondoComando(ToolStripItemRenderEventArgs e)
            {
                if (e.Item is not ToolStripButton and not ToolStripDropDownButton) return;
                if (!e.Item.Selected && !e.Item.Pressed) return;

                // Píldora activa del workspace: su relleno explícito ES su
                // estado; hover/presionado no lo tapan.
                if (_conservarPildoras
                    && !e.Item.BackColor.IsEmpty
                    && e.Item.BackColor != Color.Transparent)
                {
                    return;
                }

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

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                if (e.Item != null)
                    e.ArrowColor = e.Item.Enabled
                        ? SoproTheme.Colors.Ink2
                        : SoproTheme.Colors.Disabled;

                base.OnRenderArrow(e);
            }
        }

        /// <summary>
        /// Renderer mínimo de la barra de estado: relleno plano en la banda de
        /// encabezado del grid y hairline superior de 1px. Sin bordes
        /// redondeados ni gradiente nativo: la barra se mantiene CUADRADA
        /// (StatusStrip usa renderer de sistema por omisión y este lo
        /// reemplaza con un equivalente plano).
        /// </summary>
        private sealed class RendererStatusPresupuesto : ToolStripProfessionalRenderer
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
