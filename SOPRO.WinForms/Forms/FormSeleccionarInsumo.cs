using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using SOPRO.Application.Contracts;
using SOPRO.Application.DTOs.Insumos;
using SOPRO.Application.Models;
using SOPRO.Application.Models.ExternalProjects;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    public partial class FormSeleccionarInsumo : Form
    {
        private const string ScopeAllTag = SelectorUiDefaults.ScopeAllTag;
        private const string ScopeCurrentTag = SelectorUiDefaults.ScopeCurrentTag;
        private const string ScopeRecentTag = SelectorUiDefaults.ScopeRecentTag;
        private const string ScopeFavoritesTag = SelectorUiDefaults.ScopeFavoritesTag;
        private const string ExaminarTag = SelectorUiDefaults.ExaminarTag;
        private const int MaxProjectsInCombo = SelectorUiDefaults.MaxProjectsInCombo;
        private const int MaxRowsInGrid = SelectorUiDefaults.MaxRowsInGrid;
        private const string MensajeProyectoOrigenCatalogo = "Seleccione un proyecto de origen en «Origen» o use «Examinar archivo...».";

        private readonly SOPROContext _context;
        private readonly int _proyectoId;
        private readonly TipoComponenteMatriz _tipoComponente;
        private readonly bool _modoCatalogo;
        private readonly ExternalInsumoImportService _externalInsumoImportService = new(new ProjectDbContextFactory());
        private readonly ProjectIndexService _projectIndexService;
        private readonly InsumoSearchService _insumoSearchService;
        private readonly ProjectUsageService _projectUsageService;
        private readonly string _projectNameActual;
        private readonly Dictionary<string, object> _selectedItems = new(StringComparer.OrdinalIgnoreCase);

        private string? _externalProjectPath;
        private bool _cboProyectoLoading;
        private bool _showingSearchResults;
        private bool _suppressPersistentSelectionSync;
        private string _searchScopeTag = ScopeAllTag;
        private System.Windows.Forms.Timer? _searchDebounceTimer;

        private static readonly Color AccumulatedRowBackColor = SystemColors.Highlight;
        private static readonly Color AccumulatedRowSelectionBackColor = SystemColors.Highlight;

        public List<object> InsumosSeleccionados { get; private set; }
        public List<ComponenteMatriz> ComponentesSeleccionados { get; private set; }
        public decimal Cantidad { get; private set; }
        public decimal PrecioUnitario { get; private set; }
        public decimal Importe { get; private set; }
        public int CantidadImportada { get; private set; }
        public bool ModoCatalogo => _modoCatalogo;

        internal IDiagnosticsSink? DiagnosticsSink { get; }
        internal string? ProductVersion { get; }

        /// <summary>
        /// <paramref name="diagnosticsSink"/> y <paramref name="productVersion"/> son
        /// opcionales: solo los aporta la composición que ya los tiene (catálogo de
        /// mano de obra del proyecto). El selector los reenvía al editor de mano de
        /// obra que crea un insumo nuevo. Las aperturas sin sink (edición de
        /// matrices, importadores) conservan el comportamiento sin diagnóstico.
        /// </summary>
        public FormSeleccionarInsumo(
            SOPROContext context,
            int proyectoId,
            TipoComponenteMatriz tipoComponente,
            bool modoCatalogo = false,
            ProjectWorkspaceService? workspaceService = null,
            IDiagnosticsSink? diagnosticsSink = null,
            string? productVersion = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _proyectoId = proyectoId;
            _tipoComponente = tipoComponente;
            _modoCatalogo = modoCatalogo;
            DiagnosticsSink = diagnosticsSink;
            ProductVersion = productVersion;
            if (_modoCatalogo)
                _searchScopeTag = ScopeRecentTag;
            workspaceService ??= new ProjectWorkspaceService();
            _projectIndexService = new ProjectIndexService(workspaceService);
            _projectUsageService = new ProjectUsageService(workspaceService);
            _insumoSearchService = new InsumoSearchService(_projectIndexService, _projectUsageService, workspaceService, new ProjectDbContextFactory());
            _projectNameActual = _context.Proyectos.Find(_proyectoId)?.Nombre ?? Path.GetFileNameWithoutExtension(_context.DatabasePath);

            InsumosSeleccionados = new List<object>();
            ComponentesSeleccionados = new List<ComponenteMatriz>();

            InitializeComponent();
            ApplyRenderOptimizations();
            ConfigurarFormulario();
            InitializeFavoritosContextMenu();
            PopulateProyectoCombo();
            KeyPreview = true;
            Shown += FormSeleccionarInsumo_Shown;
            KeyDown += FormSeleccionarInsumo_KeyDown;
            txtBuscar.KeyDown += txtBuscar_KeyDown;
            dgvInsumos.SelectionChanged += dgvInsumos_SelectionChanged;
            dgvInsumos.KeyDown += dgvInsumos_KeyDown;
            dgvInsumos.KeyPress += dgvInsumos_KeyPress;
            dgvInsumos.CellDoubleClick += dgvInsumos_CellDoubleClick;
            CargarInsumosActuales();
            AplicarTema();
        }


        // El catálogo de mano de obra solo contiene individuos: al importar desde
        // otro proyecto las cuadrillas quedan fuera para no traer matrices ajenas.
        private bool IncluirManoDeObraIndividual => _modoCatalogo || _tipoComponente != TipoComponenteMatriz.ManoDeObra || rbMOTodos.Checked || rbMOIndividual.Checked;
        private bool IncluirCuadrillas => !_modoCatalogo && _tipoComponente == TipoComponenteMatriz.ManoDeObra && (rbMOTodos.Checked || rbMOCuadrillas.Checked);







    }
}
