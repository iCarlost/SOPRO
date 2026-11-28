using SOPRO.Application.Contracts;
using SOPRO.Application.Models.Catalogs;
using SOPRO.Application.Models.Matrices;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Application.UseCases.Matrices;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;
using SOPRO.Data.Repositories;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;
using SOPRO.WinForms.Undo;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SOPRO.WinForms.Forms
{
    public partial class FormMatrices : Form, IGridFormato, IBusquedaGrid, IRecalculable, IConsolidacionInsumos, IGridSeleccionFormato
    {
        private readonly SOPROContext _context;
        private readonly ProjectSessionInfo _sessionInfo;
        private readonly IProjectDbContextFactory _factory = new ProjectDbContextFactory();
        private readonly DeleteMatricesBatch _deleteMatricesBatch;
        private readonly MatrixCatalogViewService _matrixCatalogViewService = new();
        private readonly MatrixUsageLookupService _matrixUsageLookupService = new();
        private readonly PreviewMatricesBatchDeletion _previewMatricesBatchDeletion;
        private readonly MatrixConsolidationService _matrixConsolidationService = new();
        private readonly CatalogoMatricesExportService _exportService = new(new ProjectDbContextFactory());
        private readonly int _proyectoId;
        private readonly bool _modoEmbebido;
        private readonly IDiagnosticsSink? _diagnosticsSink;
        private readonly string? _productVersion;
        private readonly EventHandler _onInsumos;
        private bool _suscripcionesGlobalesLiberadas;
        private ContextMenuStrip? _menuMatrices;

        private Matriz _matrizSeleccionada;
        private List<ColumnaMatriz> _columnasConfig = new();
        private List<Matriz> _listaActual = new();
        private List<MatrixGridRowDisplay> _rowsActuales = new();
        private bool _cargandoColumnas = false;

        public DataGridView GridPrincipal => dgvMatrices;
        public DataGridView GridBusqueda => dgvMatrices;
        public event EventHandler ColumnaSeleccionadaCambiada;
        public event EventHandler EstadoConsolidacionCambiado;

        private ColumnaMatriz _colMatRibbon;
        private ColumnaPersonalizada _columnaRibbon;
        public ColumnaPersonalizada ColumnaSeleccionada => _columnaRibbon;

        // ── Formato de celdas por selección (paso 5.2) ───────────────────────
        /// <summary>Tipo de reporte estable de este módulo para la persistencia de formato.</summary>
        internal const string FormatoTipoReporte = "APU";

        /// <summary>Vista por defecto (comodín) del reporte APU/matrices.</summary>
        internal const string FormatoVista = "";

        /// <summary>
        /// Prefijo local de fila del catálogo (una fila = una Matriz). La matriz no
        /// es una fila del reporte APU (que usa <c>C:</c>/<c>COMP:</c>/<c>PU:</c>),
        /// por lo que se identifica con su propio prefijo estable para no colisionar
        /// con las claves de dominio del APU.
        /// </summary>
        internal const string PrefijoMatriz = "M:";

        private readonly FormatoReporteService _formatoReporteService;
        private Dictionary<ReportCellAddress, ReportStyleOverlay>? _overlaysFormato;
        private readonly List<CambioFormatoSeleccion> _pendientesFormato = new();
        private bool _flushFormatoProgramado;
        private bool _seleccionPorEncabezado;
        private readonly UndoManager _undoManager = new();

        public FormMatrices(SOPROContext context, int proyectoId, bool modoEmbebido = false)
            : this(context, proyectoId, modoEmbebido, diagnosticsSink: null, productVersion: null)
        {
        }

        /// <summary>
        /// Seam de composición: el catálogo de matrices recibe el sink/versión
        /// opcionales de la sesión para propagarlos a los editores de matriz que
        /// abre. El constructor público conserva el comportamiento sin diagnóstico.
        /// </summary>
        internal FormMatrices(
            SOPROContext context,
            int proyectoId,
            bool modoEmbebido,
            IDiagnosticsSink? diagnosticsSink,
            string? productVersion)
        {
            InitializeComponent();
            FormRenderHelper.OptimizeForGridRendering(this);

            // Chrome del catálogo (issue #211): antes de
            // AplicarSuperficiesRedondeadas, porque ChromeFlotanteHost captura
            // el BackColor del form al construirse. El modo embebido sigue
            // ocultando panelTop/btnCerrar después de esto.
            CatalogoTema.AplicarChrome(this, panelTop, panelToolbar, panelFiltros, statusStrip, lblBuscar, txtBuscar,
                rbTodos, rbSoloAPU, rbSoloBasicos, rbSoloCuadrillas);

            _context = context ?? throw new ArgumentNullException(nameof(context));
            _deleteMatricesBatch = new DeleteMatricesBatch(_factory);
            _previewMatricesBatchDeletion = new PreviewMatricesBatchDeletion(_factory);
            _proyectoId = proyectoId;
            _modoEmbebido = modoEmbebido;
            _diagnosticsSink = diagnosticsSink;
            _productVersion = productVersion;
            _sessionInfo = LegacySessionBridge.FromLegacy(_context, _proyectoId);
            _formatoReporteService = new FormatoReporteService(_context);

            new EditableReportTitleHelper(_context, panelTop, lblTitulo, () => _proyectoId, ReportTitleModuleKeys.CatalogoMatrices).Attach();

            btnExportarExcel.Visible = false;
            btnImportarExcel.Visible = false;
            dgvMatrices.AplicarEstiloSOPRO();

            _columnasConfig = ColumnasMatrizHelper.ObtenerColumnas(_context, _proyectoId);

            ConfigurarModoEmbebido();
            AplicarSuperficiesRedondeadas();
            ConfigurarGrid();

            Load += async (_, __) => await CargarMatricesAsync();
            dgvMatrices.ColumnHeaderMouseClick += (_, e) => NotificarColumnaSeleccionada(e.ColumnIndex);
            dgvMatrices.ColumnWidthChanged += DgvMatrices_ColumnWidthChanged;
            FormDatosProyecto.DecimalesActualizados += OnDecimalesActualizados_Mat;
            dgvMatrices.KeyDown += dgvMatrices_KeyDown;
            dgvMatrices.CellFormatting += DgvMatrices_CellFormatting;
            dgvMatrices.CellMouseDown += dgvMatrices_CellMouseDown;

            // ── Formato por celda (paso 5.2) ─────────────────────────────────
            // El pintado aplica el override persistido/en memoria DESPUÉS del estilo
            // de columna (se suscribe al final para ganar en la cascada). Los overrides
            // se cargan al terminar cada binding.
            dgvMatrices.DataBindingComplete += (_, __) => CargarOverlaysFormato();
            dgvMatrices.CellFormatting += DgvMatrices_CellFormattingFormato;
            dgvMatrices.CellMouseDown += DgvMatrices_CellMouseDownFormato;
            dgvMatrices.KeyDown += DgvMatrices_KeyDownFormato;

            _onInsumos = (_, __) => RecargarTrasCambioDeInsumos();
            FormCatalogoMateriales.InsumosModificados += _onInsumos;
            FormCatalogoManoObra.InsumosModificados += _onInsumos;
            FormCatalogoHerramientas.InsumosModificados += _onInsumos;
            FormCatalogoMaquinaria.InsumosModificados += _onInsumos;
            FormEditarMatriz.MatrizGuardada += _onInsumos;

            // Liberar SIEMPRE las suscripciones a eventos estáticos: el form se embebe
            // (TopLevel=false) en las pestañas de FormProyecto y el cierre del proyecto
            // puede descartarlo sin pasar por OnFormClosed. Los eventos estáticos
            // retendrían esta instancia y su contexto ya liberado, y una guarda de
            // matriz en otro proyecto dispararía el manejador obsoleto.
            this.Disposed += (s, e) => LiberarSuscripcionesGlobales();
        }

        /// <summary>
        /// Chrome flotante: header, toolbar y banda de filtros flotan con aire,
        /// borde y sombra. dgvMatrices y statusStrip quedan intactos.
        /// </summary>
        private void AplicarSuperficiesRedondeadas()
        {
            ChromeFlotanteHost.Hospedar(panelTop, this, "panelTopHost", BackColor);
            ChromeFlotanteHost.Hospedar(panelToolbar, this, "panelToolbarHost", BackColor, insetSuperiorLogico: 0);
            ChromeFlotanteHost.Hospedar(panelFiltros, this, "panelFiltrosHost", BackColor, insetSuperiorLogico: 0);
        }






        internal IDiagnosticsSink? DiagnosticsSink => _diagnosticsSink;

        internal new string? ProductVersion => _productVersion;

        /// <summary>
        /// Seam de composición: el editor de matriz recibe el sink/versión del
        /// catálogo para propagarlos a su selector de insumos y a la guarda.
        /// </summary>
        internal FormEditarMatriz CrearEditorMatriz(Matriz? matriz = null, TipoMatriz? tipoInicial = null)
            => new(_context, _proyectoId, matriz, tipoInicial, null, _diagnosticsSink, _productVersion);

        private int DecimalesImporte => _context.Proyectos.Find(_proyectoId)?.DecimalesImporte ?? 2;



    }
}
