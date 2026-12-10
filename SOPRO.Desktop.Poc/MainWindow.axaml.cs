using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;

namespace Sopro.DesktopPoc
{
    public partial class MainWindow : Window
    {

        private readonly PocProjectController _controller = new();
        private readonly ObservableCollection<string> _log = [];
        private readonly ObservableCollection<PocBudgetRow> _rows = [];
        private readonly RowSelectionModel _rowSelection = new();
        private readonly Func<Task<string?>> _readClipboard;
        private readonly Func<string, Task> _writeClipboard;
        private readonly CellSelectionBehavior _cellSelection;
        private readonly Dictionary<DataGridColumn, string> _columnInternalNames = [];
        private readonly Dictionary<string, string> _internalNameByIdentity = new(StringComparer.Ordinal);
        private readonly Dictionary<DataGridColumn, int> _columnIds = [];
        private IReadOnlyList<BudgetGridColumnDefinition> _columnDefinitions = [];
        private IReadOnlyList<BudgetColumnSnapshot> _orderSnapshot = [];
        private bool _restoringColumns;
        private bool _orderCommitScheduled;
        private bool _orderWriteInFlight;
        private bool _orderReconciliationRequired;
        private bool _rowReorderInFlight;
        private int _rowReorderExecutionCount;
        internal Func<Task>? RowReorderBeforePersistForProbe { get; set; }
        private bool _rowOrderReconciliationRequired;
        private IPointer? _rowDragPointer;
        private PocBudgetRow? _rowDragOrigin;
        private Point _rowDragStart;
        private bool _rowDragStarted;
        private KeyModifiers _rowDragModifiers;
        private int[] _rowDragSelectedIds = [];
        private int[] _rowDragRowIdsAtStart = [];
        private int[] _rowDragBlockIdsAtStart = [];
        private int _rowDragSessionAtStart;
        private ResolvedRowDrop? _rowDragDestination;
        private double _rowDragZoneForProbe;
        private readonly DispatcherTimer _rowDragAutoScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
        private Point _rowDragPointerPosition;
        private int _rowDragAutoScrollTickCount;
        private int _rowDragAutoScrollTerminalIntoViewCountForProbe;
        private int _rowDragAutoScrollTargetIdForProbe;
        private string _rowDragRejectReasonForProbe = string.Empty;
        private enum RowDropZone { Before, Inside, After }
        private enum RowDropMode { Direct, Projected }
        private enum ProjectedDropEdge { Top, Bottom }
        private sealed record RowDropHit(int TargetIndex, RowDropZone Zone, int? BoundaryBeforeId,
            int? BoundaryAfterId, double IndicatorLineY);
        private sealed record ResolvedRowDrop(
            int TargetConceptId,
            bool TargetIsAggregator,
            RowDropZone Zone,
            int? BoundaryBeforeConceptId,
            int? BoundaryAfterConceptId,
            int[] BlockConceptIds,
            int[] RootConceptIds,
            Rect Viewport,
            Rect TargetBounds,
            double IndicatorLineY,
            RowDropMode Mode,
            ProjectedDropEdge? ProjectedEdge,
            int ProjectedSideSign,
            double ProjectedHitX,
            int SessionGeneration,
            int[] RowIds,
            RowReorderPlanBuilder.Plan Plan)
        {
            public int TargetIndex { get; init; }
            public bool InsertBefore => Zone == RowDropZone.Before;
            public bool IntoTarget => Zone == RowDropZone.Inside;
            public string Label => Zone switch
            {
                RowDropZone.Before => "Antes",
                RowDropZone.Inside => "Dentro como primer hijo",
                _ => TargetIsAggregator ? "Después del bloque" : "Después"
            };
            public bool ProjectedByAutoScroll => Mode == RowDropMode.Projected;
        }
        private bool _typeReconciliationRequired;
        private bool _budgetEditDispatchPending;
        private bool _closing;
        private int _sessionGeneration;
        private bool _editando;
        private bool _altaConceptoEnCurso;
        private int _typeOptionMouseSelectionCount;

        internal static bool DebeCancelarCierre(bool escrituraPresupuestoEnCurso)
            => escrituraPresupuestoEnCurso;

        public MainWindow() : this(new PocProjectController())
        {
        }

        internal MainWindow(
            PocProjectController controller,
            Func<Task<string?>>? readClipboard = null,
            Func<string, Task>? writeClipboard = null)
        {
            _controller = controller;
            _readClipboard = readClipboard ?? LeerPortapapelesAsync;
            _writeClipboard = writeClipboard ?? EscribirPortapapelesAsync;
            InitializeComponent();
            ListLog.ItemsSource = _log;
            GridPresupuesto.ItemsSource = _rows;
            _rowDragAutoScrollTimer.Tick += OnRowDragAutoScrollTick;
            _cellSelection = new CellSelectionBehavior(
                GridPresupuesto,
                row => ((PocBudgetRow)row).ConceptId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                (row, identity) => ((PocBudgetRow)row).GetValue(_internalNameByIdentity.GetValueOrDefault(identity, identity)),
                ColumnIdentity);
            GridPresupuesto.CellEditEnding += OnCellEditEnding;
            GridPresupuesto.ColumnDisplayIndexChanged += (_, _) => ProgramarGuardadoOrdenColumnas();
            GridPresupuesto.BeginningEdit += OnBeginningEdit;
            GridPresupuesto.AddHandler(
                InputElement.KeyDownEvent,
                OnGridKeyDown,
                RoutingStrategies.Tunnel);
            GridPresupuesto.AddHandler(
                InputElement.PointerPressedEvent,
                OnRowSelectorPointerPressed,
                RoutingStrategies.Tunnel);
            GridPresupuesto.AddHandler(
                InputElement.PointerMovedEvent,
                OnRowSelectorPointerMoved,
                RoutingStrategies.Tunnel);
            GridPresupuesto.AddHandler(
                InputElement.PointerReleasedEvent,
                OnRowSelectorPointerReleased,
                RoutingStrategies.Tunnel);
            GridPresupuesto.AddHandler(
                InputElement.PointerCaptureLostEvent,
                OnRowSelectorPointerCaptureLost,
                RoutingStrategies.Direct);
            AddHandler(InputElement.KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

            BtnElegirOrigen.Click += OnElegirOrigen;
            BtnPreparar.Click += OnPrepararCopia;
            BtnCerrar.Click += OnCerrarSesion;
            BtnReabrir.Click += OnReabrirCopia;
            BtnVerificarBloqueo.Click += OnVerificarBloqueo;
            BtnAgregarConcepto.Click += OnAgregarConcepto;
            BtnElegirApu.Click += OnElegirApu;
            BtnConsultarApu.Click += OnConsultarApu;
            BtnMoverFilaArriba.Click += (_, _) => MoverFilasSeleccionadas(arriba: true);
            BtnMoverFilaAbajo.Click += (_, _) => MoverFilasSeleccionadas(arriba: false);

            CargarColumnas(BudgetLoadService.BuildTemporaryBaseColumnDefinitions());
            MostrarFixturePorDefecto();
            EstablecerEstado(preparando: false);
            Log("Prototipo listo. Elige un proyecto de prueba y prepara la copia.");
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            if (DebeCancelarCierre(
                    _budgetEditDispatchPending || _altaConceptoEnCurso || _orderWriteInFlight
                    || _orderCommitScheduled || _rowReorderInFlight))
            {
                e.Cancel = true;
                Log("No se puede cerrar mientras hay una escritura del presupuesto o de sus columnas en curso. Espera a que termine.");
                return;
            }

            _closing = true;
            _rowDragAutoScrollTimer.Stop();
            CancelarArrastreFila();
            _sessionGeneration++;
            // El cierre de la ventana cierra la sesión: libera contexto y candado
            // y evita dejar el proyecto bloqueado o con residuos en el workspace.
            try
            {
                if (_controller.IsSessionOpen)
                {
                    _controller.CloseSession();
                }
            }
            catch
            {
                // El cierre de la ventana no se bloquea por un fallo de sesión;
                // el candado es best-effort y un .lock sobrante no bloquea la
                // siguiente apertura (el candado es el handle, no el archivo).
            }
            finally
            {
                base.OnClosing(e);
            }
        }

        private void MostrarFixturePorDefecto()
        {
            try
            {
                TxtOrigen.Text = PocProjectController.FindDefaultFixturePath();
            }
            catch (FileNotFoundException)
            {
                TxtOrigen.Text = string.Empty;
            }
        }

        private void Log(string message)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _log.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
                if (_log.Count > 0)
                {
                    ListLog.ScrollIntoView(_log[^1]);
                }
            });
        }

        private void EstablecerEstado(bool preparando)
        {
            BtnPreparar.IsEnabled = !preparando && !_controller.IsSessionOpen;
            BtnElegirOrigen.IsEnabled = !preparando && !_controller.IsSessionOpen;
            BtnCerrar.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_budgetEditDispatchPending && !_altaConceptoEnCurso
                && !_orderWriteInFlight && !_orderCommitScheduled && !_rowReorderInFlight;
            BtnReabrir.IsEnabled = !preparando && !_controller.IsSessionOpen && _controller.CopyPath is not null;
            BtnVerificarBloqueo.IsEnabled = !preparando && _controller.IsSessionOpen;
            BtnAgregarConcepto.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_rowReorderInFlight && !_typeReconciliationRequired;
            BtnMoverFilaArriba.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_rowReorderInFlight && !_rowOrderReconciliationRequired
                && !_typeReconciliationRequired
                && _rowSelection.SelectedIds.Count > 0;
            BtnMoverFilaAbajo.IsEnabled = BtnMoverFilaArriba.IsEnabled;
            BtnElegirApu.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_rowReorderInFlight && !_typeReconciliationRequired;
            BtnConsultarApu.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_rowReorderInFlight && !_typeReconciliationRequired;
            // Sin sesión abierta la grilla no admite edición: nada que guardar.
            GridPresupuesto.IsEnabled = !preparando && _controller.IsSessionOpen
                && !_typeReconciliationRequired && !_budgetEditDispatchPending && !_altaConceptoEnCurso
                && !_rowReorderInFlight && !_rowOrderReconciliationRequired;
        }

        private async void OnElegirOrigen(object? sender, RoutedEventArgs e)
        {
            var options = new FilePickerOpenOptions
            {
                Title = "Elegir proyecto de prueba (nunca se modifica)",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Proyecto SOPRO") { Patterns = ["*.soproproj", "*.db", "*.sopro"] }
                ]
            };

            var files = await StorageProvider.OpenFilePickerAsync(options);
            if (files.Count > 0)
            {
                TxtOrigen.Text = files[0].TryGetLocalPath() ?? string.Empty;
            }
        }

        private async void OnPrepararCopia(object? sender, RoutedEventArgs e)
        {
            CancelarArrastreFila();
            var sourcePath = TxtOrigen.Text?.Trim() ?? string.Empty;
            if (sourcePath.Length == 0 || !File.Exists(sourcePath))
            {
                Log("Indica una ruta de proyecto de prueba que exista.");
                return;
            }

            var copyName = $"PoC-{DateTime.Now:yyyyMMdd-HHmmss}";
            EstablecerEstado(preparando: true);
            Log($"Origen seleccionado: {sourcePath}");
            Log($"Hash SHA-256 del original: {PocProjectController.HashFileSha256(sourcePath)}");

            string origenSeguro;
            try
            {
                origenSeguro = _controller.PrepararOrigenTemporal(sourcePath);
            }
            catch (Exception ex)
            {
                Log($"No se pudo preparar el origen temporal: {ex.Message}");
                EstablecerEstado(preparando: false);
                return;
            }

            if (!string.Equals(origenSeguro, sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                Log("Fixture predeterminado detectado: se duplica desde una copia temporal "
                    + $"({origenSeguro}) para no dejar .lock junto al archivo del repositorio.");
            }
            else
            {
                Log("Proyecto elegido por el usuario: se duplica en su ubicación (por diseño el "
                    + "candado del origen deja un .lock junto a ese archivo mientras dura la "
                    + "preparación y el archivo persiste según el diseño vigente).");
            }

            try
            {
                var snapshot = await Task.Run(() => _controller.PrepareCopyAndOpen(origenSeguro, copyName));
                _sessionGeneration++;
                Log($"Copia publicada en el workspace: {snapshot.CopyPath}");
                Log($"Proyecto abierto con el ciclo de vida existente: \"{snapshot.ProjectName}\" "
                    + $"(esquema soportado {snapshot.SchemaVersion}, IVA {snapshot.ProjectIva})");
                MostrarSnapshot(snapshot);
                CargarColumnas();
                RefrescarFilas();
            }
            catch (Exception ex)
            {
                Log($"No se pudo preparar la copia ({ex.GetType().Name}): {ex.Message}");
                if (_controller.CopyPath is not null)
                {
                    Log($"Atención: quedó una copia en {_controller.CopyPath} que no se pudo eliminar; "
                        + "revísala manualmente.");
                }
            }
            finally
            {
                EstablecerEstado(preparando: false);
            }
        }

        private void OnCerrarSesion(object? sender, RoutedEventArgs e)
        {
            if (_budgetEditDispatchPending || _altaConceptoEnCurso
                || _orderWriteInFlight || _orderCommitScheduled || _rowReorderInFlight)
            {
                Log("Espera a que termine la escritura del presupuesto antes de cerrar la sesión.");
                return;
            }
            try
            {
                CancelarArrastreFila();
                _sessionGeneration++;
                _controller.CloseSession();
                Log("Sesión cerrada: contexto y candado liberados.");
                PanelInfo.IsVisible = false;
                _rows.Clear();
                _rowSelection.Reconcile(Array.Empty<int>());
                _cellSelection.Reconcile();
            }
            catch (Exception ex)
            {
                Log($"No se pudo cerrar la sesión: {ex.Message}");
            }
            finally
            {
                EstablecerEstado(preparando: false);
            }
        }

        private async void OnReabrirCopia(object? sender, RoutedEventArgs e)
        {
            CancelarArrastreFila();
            EstablecerEstado(preparando: true);
            try
            {
                var snapshot = await Task.Run(() => _controller.ReopenCopy());
                _sessionGeneration++;
                _typeReconciliationRequired = false;
                Log($"Copia reabierta: \"{snapshot.ProjectName}\".");
                MostrarSnapshot(snapshot);
                CargarColumnas();
                RefrescarFilas();
            }
            catch (Exception ex)
            {
                Log($"No se pudo reabrir la copia: {ex.Message}");
            }
            finally
            {
                EstablecerEstado(preparando: false);
            }
        }

        private void OnVerificarBloqueo(object? sender, RoutedEventArgs e)
        {
            var rejection = _controller.TrySecondOpenExpectingLockRejection();
            Log(rejection is null
                ? "FALLO: la segunda apertura no fue rechazada; el candado no está funcionando."
                : "Segunda apertura en este mismo proceso rechazada como se esperaba (candado del workspace). "
                + "La verificación entre procesos corresponde a la sonda --probar-bloqueo del selfcheck.");
        }

        private async void OnAgregarConcepto(object? sender, RoutedEventArgs e)
        {
            _altaConceptoEnCurso = true;
            EstablecerEstado(preparando: true);
            try
            {
                var result = await Task.Run(_controller.AddConceptAtEnd);
                var recargaCorrecta = RefrescarFilas();
                if (!recargaCorrecta)
                {
                    Log("No se pudo recargar la grilla tras el alta. La sesión sigue abierta; "
                        + "intenta una recarga cuando sea posible.");
                    return;
                }

                if (result.IsCommitted)
                {
                    var added = result.ConfirmedConceptId is int id
                        ? _rows.FirstOrDefault(row => row.ConceptId == id)
                        : null;
                    if (added is not null)
                    {
                        GridPresupuesto.SelectedItem = added;
                        GridPresupuesto.CurrentColumn = GridPresupuesto.Columns.FirstOrDefault();
                        GridPresupuesto.ScrollIntoView(added, GridPresupuesto.Columns.FirstOrDefault());
                    }
                    Log(added is not null
                        ? "Concepto vacío agregado al final y seleccionado. Completa después sus campos; esta acción no crea matriz."
                        : "Alta confirmada, pero no se identificó la fila en la recarga; no se cambió la selección.");
                }
                else
                {
                    Log($"Alta no confirmada ({result.Status}). No se reintentó; grilla recargada. "
                        + "Comprueba si quedó creada antes de volver a actuar. " + result.Message);
                }
            }
            catch (Exception ex)
            {
                Log($"Error durante el alta: {ex.GetType().Name}: {ex.Message}. No se reintentó.");
                try
                {
                    if (!RefrescarFilas())
                        Log("La recarga de recuperación también falló; revisa la copia antes de continuar.");
                }
                catch (Exception refreshException)
                {
                    Log($"Error al intentar recuperar la grilla: {refreshException.Message}");
                }
            }
            finally
            {
                _altaConceptoEnCurso = false;
                EstablecerEstado(preparando: false);
            }
        }

        private async void OnElegirApu(object? sender, RoutedEventArgs e)
        {
            if (GridPresupuesto.SelectedItem is not PocBudgetRow destination
                || destination.Tipo != "Concepto")
            {
                Log("Selecciona primero una fila de tipo Concepto como destino.");
                return;
            }

            IReadOnlyList<PocApuOption> options;
            try
            {
                options = await Task.Run(() => _controller.LoadAssignableApus(destination));
            }
            catch (Exception ex)
            {
                Log($"No se pudo cargar el catálogo APU: {ex.Message}");
                return;
            }

            if (options.Count == 0)
            {
                Log("No hay matrices APU disponibles sin duplicados o conflictos para esta fila.");
                return;
            }

            var picker = new ApuPickerWindow(options);
            var selected = await picker.ShowDialog<PocApuOption?>(this);
            if (selected is not null)
                AplicarAsignacionClave(destination, selected.Clave, explicitApuSelection: true);
        }

        private async void OnConsultarApu(object? sender, RoutedEventArgs e)
        {
            var requestedSession = _controller.Session;
            if (requestedSession is null)
            {
                Log("Abre una sesión de proyecto antes de consultar matrices APU.");
                return;
            }

            try
            {
                var matrices = await Task.Run(() => _controller.LoadApuDetails(requestedSession));
                if (!PocProjectController.IsSameSession(requestedSession, _controller.Session))
                {
                    Log("La sesión cambió durante la consulta; no se abrió información del proyecto anterior.");
                    return;
                }
                if (matrices.Count == 0)
                {
                    Log("El proyecto no contiene matrices de tipo APU.");
                    return;
                }

                await new ApuConsultationWindow(matrices).ShowDialog(this);
            }
            catch (Exception ex)
            {
                Log($"No se pudo consultar el catálogo APU: {ex.Message}");
            }
        }

        internal void MostrarSnapshot(PocSessionSnapshot snapshot)
        {
            TxtCopia.Text = snapshot.CopyPath;
            PanelInfo.IsVisible = true;
            TxtInfoProyecto.Text = $"Proyecto: {snapshot.ProjectName} — Ubicación: {snapshot.ProjectLocation} "
                + $"— Inicio: {snapshot.ProjectStartDate} — IVA: {snapshot.ProjectIva}";
            TxtInfoGrilla.Text = $"Grilla cargada con BudgetLoadService: {snapshot.RowCount} filas "
                + $"({snapshot.EditableRowCount} con matriz editable).";
        }

        internal bool RefrescarFilas()
        {
            CancelarArrastreFila();
            try
            {
                var filas = _controller.LoadRows();
                _rows.Clear();
                foreach (var fila in filas)
                {
                    _rows.Add(fila);
                }
                _cellSelection.Reconcile();
                _rowSelection.Reconcile(_rows.Select(row => row.ConceptId).ToArray());
                AplicarSeleccionVisualDeFilas();
                return true;
            }
            catch (Exception ex)
            {
                Log($"No se pudo recargar la grilla: {ex.Message}");
                return false;
            }
        }

        private void CargarColumnas()
        {
            var view = _controller.LoadColumnView();
            CargarColumnas(view.Definitions, view.Configuration);
        }

        private void CargarColumnas(
            IReadOnlyList<BudgetGridColumnDefinition> definitions,
            IReadOnlyList<BudgetColumnSnapshot>? configuration = null)
        {
            _restoringColumns = true;
            try
            {
                _orderSnapshot = configuration?.ToArray()
                    ?? (_controller.IsSessionOpen
                        ? _controller.LoadColumnConfiguration()
                        : Array.Empty<BudgetColumnSnapshot>());
                _columnDefinitions = definitions;
                var sourceIds = definitions.Where(definition => !definition.IsFillColumn)
                    .Select(definition => definition.SourceColumn?.Id ?? 0).Where(id => id > 0).ToArray();
                var snapshotIds = _orderSnapshot.Select(column => column.Id).ToArray();
                _orderReconciliationRequired = _controller.IsSessionOpen
                    && (sourceIds.Length != snapshotIds.Length
                        || !sourceIds.Order().SequenceEqual(snapshotIds.Order())
                        || !definitions.Where(definition => !definition.IsFillColumn)
                            .All(definition => definition.SourceColumn is not null
                                && _orderSnapshot.Any(snapshot =>
                                    snapshot.Id == definition.SourceColumn.Id
                                    && snapshot.NombreInterno == definition.SourceColumn.NombreInterno
                                    && snapshot.Nombre == definition.SourceColumn.Nombre
                                    && snapshot.Orden == definition.SourceColumn.Orden
                                    && snapshot.Visible == definition.SourceColumn.Visible
                                    && snapshot.AnchoColumna == definition.SourceColumn.AnchoColumna
                                    && snapshot.ProyectoId == definition.SourceColumn.ProyectoId
                                    && snapshot.TipoColumna == definition.SourceColumn.TipoColumna
                                    && snapshot.TipoDato == definition.SourceColumn.TipoDato
                                    && snapshot.Formula == definition.SourceColumn.Formula
                                    && snapshot.Imprimible == definition.SourceColumn.Imprimible
                                    && snapshot.Totalizar == definition.SourceColumn.Totalizar
                                    && snapshot.CondicionTotalizacion == definition.SourceColumn.CondicionTotalizacion
                                    && snapshot.FormatoNumerico == definition.SourceColumn.FormatoNumerico
                                    && snapshot.FormatoFecha == definition.SourceColumn.FormatoFecha
                                    && snapshot.Alineacion == definition.SourceColumn.Alineacion
                                    && snapshot.NombreFuente == definition.SourceColumn.NombreFuente
                                    && snapshot.TamanoFuente == definition.SourceColumn.TamanoFuente
                                    && snapshot.ColorFuente == definition.SourceColumn.ColorFuente
                                    && snapshot.ColorFondo == definition.SourceColumn.ColorFondo
                                    && snapshot.Negrita == definition.SourceColumn.Negrita
                                    && snapshot.Cursiva == definition.SourceColumn.Cursiva
                                    && snapshot.WrapTexto == definition.SourceColumn.WrapTexto
                                    && snapshot.AlineacionVertical == definition.SourceColumn.AlineacionVertical
                                    && snapshot.FechaModificacion == definition.SourceColumn.FechaModificacion)));
                GridPresupuesto.Columns.Clear();
                _columnInternalNames.Clear();
                _internalNameByIdentity.Clear();
                _columnIds.Clear();
                GridPresupuesto.Columns.Add(CreateRowSelectorColumn());
                foreach (var definition in _columnDefinitions.Where(column => !column.IsFillColumn))
                {
                    var internalName = definition.SourceColumn?.NombreInterno ?? definition.NombreInterno;
                    var sourceId = definition.SourceColumn?.Id ?? 0;
                    var identity = sourceId > 0
                        ? "column-id:" + sourceId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "column-name:" + internalName;
                    var supportedEdit = internalName is "Clave" or "Descripcion" or "Unidad" or "Cantidad" or "Tipo";
                    var column = new DataGridTemplateColumn
                    {
                        Header = new PocGridHeader(definition.HeaderText, identity),
                        Width = new DataGridLength(Math.Max(40, definition.Width)),
                        IsReadOnly = definition.IsReadOnly || !supportedEdit,
                        CellTemplate = new FuncDataTemplate<PocBudgetRow>((row, _) =>
                        {
                            var text = new TextBlock
                            {
                                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                                Margin = new Avalonia.Thickness(6, 0)
                            };
                            text.Bind(TextBlock.TextProperty, new Binding(BindingPathForColumn(internalName)));
                            if (definition.AlignRight)
                                text.TextAlignment = Avalonia.Media.TextAlignment.Right;
                            else if (definition.AlignCenter)
                                text.TextAlignment = Avalonia.Media.TextAlignment.Center;
                            return text;
                        }, supportsRecycling: true),
                        CellEditingTemplate = internalName == "Tipo" && !definition.IsReadOnly
                            ? new FuncDataTemplate<PocBudgetRow>((row, _) =>
                            {
                                var editor = new ComboBox
                                {
                                    ItemsSource = new[] { "Capitulo", "Subcapitulo", "Nivel 1", "Nivel 2", "Nivel 3" },
                                    SelectedItem = row.Tipo,
                                    MinHeight = 28
                                };
                                editor.SelectionChanged += (_, _) => OnTypeEditorSelectionChanged(row, editor);
                                editor.ContainerPrepared += (_, e) =>
                                {
                                    if (e.Container is ComboBoxItem item)
                                        PrepararOpcionTipoParaRaton(editor, item);
                                };
                                return editor;
                            }, supportsRecycling: true)
                            : supportedEdit && !definition.IsReadOnly
                            ? new FuncDataTemplate<PocBudgetRow>((row, _) =>
                            {
                                var editor = new TextBox
                                {
                                    BorderThickness = new Avalonia.Thickness(0),
                                    Background = Avalonia.Media.Brushes.Transparent,
                                    MinHeight = 28,
                                    TextAlignment = definition.AlignRight
                                        ? Avalonia.Media.TextAlignment.Right
                                        : Avalonia.Media.TextAlignment.Left
                                };
                                editor.Bind(TextBox.TextProperty, new Binding(BindingPathForColumn(internalName)));
                                return editor;
                            }, supportsRecycling: true)
                            : null
                    };
                    column.SortMemberPath = identity;
                    column.IsVisible = definition.IsVisible;
                    _columnInternalNames[column] = internalName;
                    _internalNameByIdentity[identity] = internalName;
                    if (sourceId > 0)
                        _columnIds[column] = sourceId;
                    GridPresupuesto.Columns.Add(column);
                }
            }
            catch
            {
                _orderReconciliationRequired = true;
                GridPresupuesto.CanUserReorderColumns = false;
                GridPresupuesto.Columns.Clear();
                _columnInternalNames.Clear();
                _internalNameByIdentity.Clear();
                _columnIds.Clear();
                throw;
            }
            finally
            {
                // Column insertion may publish several intermediate display indexes.
                _restoringColumns = false;
            }
            _cellSelection.Reconcile();
            _rowSelection.Reconcile(_rows.Select(row => row.ConceptId).ToArray());
            AplicarSeleccionVisualDeFilas();
            GridPresupuesto.CanUserReorderColumns = !_orderReconciliationRequired;
        }

        private static DataGridTemplateColumn CreateRowSelectorColumn()
            => new()
            {
                Header = new PocGridHeader("Fila", CellSelectionBehavior.RowSelectorColumnIdentity),
                Width = new DataGridLength(58),
                IsReadOnly = true,
                CanUserReorder = false,
                CanUserResize = false,
                SortMemberPath = CellSelectionBehavior.RowSelectorColumnIdentity,
                CellTemplate = new FuncDataTemplate<PocBudgetRow>((row, _) =>
                {
                    var marker = new TextBlock
                    {
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                    };
                    marker.Bind(TextBlock.TextProperty, new Binding(nameof(PocBudgetRow.RowSelectionMarker)));
                    ToolTip.SetTip(marker, "Fila completa: clic selecciona; Ctrl alterna; Shift amplía el rango.");
                    return marker;
                }, supportsRecycling: true)
            };

        private void OnRowSelectorPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (_rowDragPointer is not null && _rowDragPointer != e.Pointer)
                CancelarArrastreFila();
            if (!e.GetCurrentPoint(GridPresupuesto).Properties.IsLeftButtonPressed)
                return;
            var hit = GridPresupuesto.InputHitTest(e.GetPosition(GridPresupuesto)) as Control;
            var cell = hit?.GetVisualAncestors().OfType<DataGridCell>().FirstOrDefault()
                ?? hit as DataGridCell;
            if (cell?.DataContext is not PocBudgetRow row
                || !_cellSelection.IsRowSelectorCell(cell))
                return;

            if (_rowOrderReconciliationRequired || _rowReorderInFlight)
            {
                Log(_rowOrderReconciliationRequired
                    ? "No se puede iniciar el arrastre: el orden requiere reconciliación."
                    : "Espera a que termine el guardado del reordenamiento.");
                e.Handled = true;
                return;
            }

            CancelarArrastreFila();
            _rowDragOrigin = row;
            _rowDragStart = e.GetPosition(GridPresupuesto);
            _rowDragModifiers = e.KeyModifiers;
            _rowDragSelectedIds = _rowSelection.SelectedIds.ToArray();
            _rowDragStarted = false;
            _rowDragSessionAtStart = _sessionGeneration;
            _rowDragRowIdsAtStart = _rows.Select(item => item.ConceptId).ToArray();
            var startHierarchy = ConstruirJerarquia(_rows);
            var startIndex = _rows.IndexOf(row);
            var startSelectedIndexes = _rowDragSelectedIds
                .Select(id => Array.FindIndex(_rowDragRowIdsAtStart, candidate => candidate == id))
                .Where(index => index >= 0).ToArray();
            var startBlock = BudgetGridInteractionService.BuildRowDragBlock(startIndex,
                _rowDragSelectedIds.Contains(row.ConceptId) ? startSelectedIndexes : [startIndex],
                startHierarchy);
            _rowDragBlockIdsAtStart = startBlock.Rows.Select(index => _rows[index].ConceptId).ToArray();
            _rowDragPointer = e.Pointer;
            e.Pointer.Capture(GridPresupuesto);
            e.Handled = true;
        }

        private void OnRowSelectorPointerMoved(object? sender, PointerEventArgs e)
        {
            if (_rowDragPointer != e.Pointer || _rowDragOrigin is null)
                return;
            if (!e.GetCurrentPoint(GridPresupuesto).Properties.IsLeftButtonPressed)
            {
                CancelarArrastreFila();
                return;
            }

            var point = e.GetPosition(GridPresupuesto);
            _rowDragPointerPosition = point;
            if (!_rowDragStarted)
            {
                var delta = point - _rowDragStart;
                if (delta.X * delta.X + delta.Y * delta.Y < 25)
                    return;
                _rowDragStarted = true;
            }

            ActualizarDestinoArrastre(point);
            ActualizarAutoScrollArrastre();
            e.Handled = true;
        }

        private void OnRowSelectorPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (_rowDragPointer != e.Pointer || _rowDragOrigin is null)
                return;

            var origin = _rowDragOrigin;
            var didDrag = _rowDragStarted;
            var destination = _rowDragDestination;
            var destinationStillValid = didDrag && destination is not null
                && ValidarDestinoLiberacion(destination, e.GetPosition(GridPresupuesto));
            var modifiers = _rowDragModifiers;
            CancelarArrastreFila();
            if (didDrag)
            {
                e.Handled = true;
                if (destinationStillValid && destination is not null)
                    MoverFilasPorArrastre(origin, destination);
                return;
            }

            SeleccionarFilaCompleta(origin.ConceptId,
                modifiers.HasFlag(KeyModifiers.Shift),
                modifiers.HasFlag(KeyModifiers.Control));
            e.Handled = true;
        }

        private void OnRowSelectorPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            if (_rowDragPointer == e.Pointer)
                CancelarArrastreFila();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _rowDragPointer is not null)
            {
                CancelarArrastreFila();
                e.Handled = true;
            }
        }

        private void ActualizarDestinoArrastre(Point point, bool projectedByAutoScroll = false)
        {
            OcultarIndicadorArrastre();
            if (!EsPuntoDentroViewport(point))
                return;
            var viewport = BoundsViewportFilas();
            if (viewport is null)
                return;
            var rowVisuals = GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .Where(row => row.DataContext is PocBudgetRow && row.Bounds.Height > 0)
                .Select(row => new
                {
                    Row = (PocBudgetRow)row.DataContext!,
                    Index = _rows.IndexOf((PocBudgetRow)row.DataContext!),
                    Bounds = row.TranslatePoint(default, GridPresupuesto) is { } top
                        ? new Rect(top, row.Bounds.Size)
                        : new Rect(),
                    Visual = row
                })
                .Where(row => row.Index >= 0 && row.Bounds.Width > 0
                    && row.Bounds.Intersects(viewport.Value))
                .OrderBy(row => row.Bounds.Top)
                .ToArray();
            var target = rowVisuals.FirstOrDefault(row =>
                point.Y >= row.Bounds.Top && point.Y < row.Bounds.Bottom);
            if (target is null)
                return;

            var fraction = (point.Y - target.Bounds.Top) / target.Bounds.Height;
            _rowDragZoneForProbe = fraction;
            var targetGroup = target.Row.Concepto.EsAgrupador;
            var zone = targetGroup
                ? fraction < 1d / 3d ? RowDropZone.Before
                    : fraction >= 2d / 3d ? RowDropZone.After : RowDropZone.Inside
                : fraction < 0.5 ? RowDropZone.Before : RowDropZone.After;
            var targetBlockEnd = target.Index;
            if (zone == RowDropZone.After && targetGroup)
            {
                var hierarchy = ConstruirJerarquia(_rows);
                var targetBlock = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, target.Index);
                if (targetBlock.Count == 0)
                    return;
                targetBlockEnd = targetBlock[^1];
            }
            var markerTarget = zone == RowDropZone.After && targetGroup
                ? rowVisuals.FirstOrDefault(row => row.Index == targetBlockEnd)
                : target;
            if (markerTarget is null)
                return;
            var lineGridY = zone == RowDropZone.Before
                ? target.Bounds.Top
                : zone == RowDropZone.Inside
                    ? target.Bounds.Bottom
                    : markerTarget.Bounds.Bottom;
            if (lineGridY < viewport.Value.Top || lineGridY > viewport.Value.Bottom)
                return;
            var prepared = PrepararDestinoArrastre(target.Index, targetBlockEnd, zone,
                target.Bounds, viewport.Value, lineGridY, projectedByAutoScroll);
            if (prepared is null)
                return;
            RowDragIndicator.Width = Math.Max(40, RowDragOverlay.Bounds.Width - 16);
            Canvas.SetLeft(RowDragIndicator, 8);
            Canvas.SetTop(RowDragIndicator, prepared.IndicatorLineY - 1.5);
            RowDragLabelText.Text = prepared.Label;
            RowDragLabel.IsVisible = RowDragIndicator.IsVisible = true;
            Canvas.SetLeft(RowDragLabel, 12);
            Canvas.SetTop(RowDragLabel, Math.Max(0, prepared.IndicatorLineY - 24));
            _rowDragDestination = prepared;
        }

        private Rect? BoundsViewportFilas()
        {
            var presenter = GridPresupuesto.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control.GetType().Name == "DataGridRowsPresenter");
            var top = presenter?.TranslatePoint(default, GridPresupuesto);
            return presenter is null || top is null || presenter.Bounds.Width <= 0
                || presenter.Bounds.Height <= 0
                ? null : new Rect(top.Value, presenter.Bounds.Size);
        }

        private static BudgetHierarchyRow[] ConstruirJerarquia(IReadOnlyList<PocBudgetRow> rows)
            => rows.Select((row, index) => new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
                HasContent = row.ConceptId > 0,
                IsConcept = !row.Concepto.EsAgrupador
            }).ToArray();

        private ResolvedRowDrop? PrepararDestinoArrastre(
            int targetIndex, int targetBlockEnd, RowDropZone zone, Rect targetBounds,
            Rect viewport, double lineY, bool projectedByAutoScroll)
        {
            _rowDragRejectReasonForProbe = string.Empty;
            var rows = _rows.ToArray();
            if (targetIndex < 0 || targetIndex >= rows.Length || _controller.Session is null)
                return null;
            if (!JerarquiaDeCatalogo(rows))
            {
                Log("No se puede reordenar: hay agrupadores con niveles fuera del catálogo jerárquico.");
                _rowDragRejectReasonForProbe = "Nivel no canónico.";
                return null;
            }
            var origin = _rowDragOrigin;
            if (origin is null)
                return null;
            var originIndex = Array.IndexOf(rows, origin);
            if (originIndex < 0)
                return null;
            var selectedIndexes = _rowDragSelectedIds
                .Select(id => Array.FindIndex(rows, row => row.ConceptId == id))
                .Where(index => index >= 0).ToArray();
            var selected = _rowDragSelectedIds.Contains(origin.ConceptId)
                ? selectedIndexes : [originIndex];
            var hierarchy = rows.Select((row, index) => new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
                HasContent = row.ConceptId > 0,
                IsConcept = !row.Concepto.EsAgrupador
            }).ToArray();
            var block = BudgetGridInteractionService.BuildRowDragBlock(originIndex, selected, hierarchy);
            var effectiveBlockIds = block.Rows.Select(index => rows[index].ConceptId).ToArray();
            if (!block.IsValid || block.Rows.Count == 0 || block.Rows.Contains(targetIndex)
                || _rowDragSessionAtStart != _sessionGeneration
                || !_rowDragRowIdsAtStart.SequenceEqual(rows.Select(row => row.ConceptId))
                || !_rowDragBlockIdsAtStart.SequenceEqual(effectiveBlockIds))
            {
                _rowDragRejectReasonForProbe = $"Bloque inválido o incluye destino (block={string.Join(",", block.Rows)} target={targetIndex}).";
                return null;
            }
            var target = rows[targetIndex];
            if (zone == RowDropZone.Inside
                && (!target.Concepto.EsAgrupador || target.Concepto.Nivel >= origin.Concepto.Nivel))
            {
                _rowDragRejectReasonForProbe = "Nivel interior inválido.";
                return null;
            }
            var insertionBoundary = zone switch
            {
                RowDropZone.Before => targetIndex,
                RowDropZone.Inside => targetIndex + 1,
                _ => targetBlockEnd + 1
            };
            if (insertionBoundary >= block.FirstRow && insertionBoundary <= block.LastRow + 1)
            {
                _rowDragRejectReasonForProbe = $"Frontera no-op o dentro del bloque (target={targetIndex}, boundary={insertionBoundary}, block={block.FirstRow}-{block.LastRow}, zone={zone}).";
                return null;
            }
            var dropIndex = insertionBoundary <= block.FirstRow
                ? insertionBoundary
                : insertionBoundary - 1;

            var plan = RowReorderPlanBuilder.Build(rows, selected, originIndex, dropIndex,
                _controller.Session.Project.Id);
            if (plan.Command is null || !EsMovimientoJerarquicoSeguro(rows, plan))
            {
                _rowDragRejectReasonForProbe = $"Plan nulo/jerarquía insegura (command={plan.Command is not null}).";
                return null;
            }
            var before = RowReorderPlanBuilder.GetParentIds(rows);
            var movedIds = plan.Block.Rows.Select(index => rows[index].ConceptId).ToHashSet();
            var roots = movedIds.Where(id => before.GetValueOrDefault(id) is not int parentId
                || !movedIds.Contains(parentId)).ToArray();
            var expectedParent = zone == RowDropZone.Inside
                ? target.ConceptId
                : before.GetValueOrDefault(target.ConceptId);
            if (roots.Length == 0
                || roots.Any(id => plan.ResultingParentIds.GetValueOrDefault(id) != expectedParent)
                || movedIds.Any(id => !roots.Contains(id)
                    && before.GetValueOrDefault(id) != plan.ResultingParentIds.GetValueOrDefault(id))
                || rows.Any(row => !movedIds.Contains(row.ConceptId)
                    && before.GetValueOrDefault(row.ConceptId)
                        != plan.ResultingParentIds.GetValueOrDefault(row.ConceptId)))
            {
                _rowDragRejectReasonForProbe = $"Padres resultantes no coinciden (roots={string.Join(",", roots)} expected={expectedParent}; "
                    + $"rootparents={string.Join(",", roots.Select(id => $"{id}:{plan.ResultingParentIds.GetValueOrDefault(id)}"))}).";
                return null;
            }
            var boundaryBefore = insertionBoundary < rows.Length
                ? rows[insertionBoundary].ConceptId : (int?)null;
            var boundaryAfter = insertionBoundary > 0
                ? rows[insertionBoundary - 1].ConceptId : (int?)null;
            var overlayLine = GridPresupuesto.TranslatePoint(new Point(0, lineY), RowDragOverlay);
            if (overlayLine is null)
                return null;
            var projectedSideSign = projectedByAutoScroll
                ? _rowDragPointerPosition.Y < viewport.Top ? -1 : 1
                : 0;
            return new ResolvedRowDrop(target.ConceptId, target.Concepto.EsAgrupador, zone,
                boundaryBefore, boundaryAfter,
                plan.Block.Rows.Select(index => rows[index].ConceptId).ToArray(),
                roots.OrderBy(id => Array.FindIndex(rows, row => row.ConceptId == id)).ToArray(),
                viewport, targetBounds,
                overlayLine.Value.Y,
                projectedByAutoScroll ? RowDropMode.Projected : RowDropMode.Direct,
                projectedByAutoScroll
                    ? projectedSideSign < 0 ? ProjectedDropEdge.Top : ProjectedDropEdge.Bottom
                    : null,
                projectedSideSign,
                projectedByAutoScroll ? _rowDragPointerPosition.X : double.NaN,
                _rowDragSessionAtStart, _rowDragRowIdsAtStart.ToArray(), plan)
            {
                TargetIndex = targetIndex
            };
        }

        private bool ValidarDestinoLiberacion(ResolvedRowDrop destination, Point releasePoint)
        {
            if (!double.IsFinite(releasePoint.X) || !double.IsFinite(releasePoint.Y)
                || destination.SessionGeneration != _sessionGeneration
                || !_rows.Select(row => row.ConceptId).SequenceEqual(destination.RowIds))
                return false;
            var viewport = BoundsViewportFilas();
            if (viewport is null || !MismaGeometria(viewport.Value, destination.Viewport))
                return false;
            if (destination.Mode == RowDropMode.Direct)
            {
                if (!EsPuntoDentroViewport(releasePoint))
                    return false;
                var hit = ResolverHitTestDirecto(releasePoint, viewport.Value);
                if (hit is null || _rows[hit.TargetIndex].ConceptId != destination.TargetConceptId
                    || hit.Zone != destination.Zone
                    || hit.BoundaryBeforeId != destination.BoundaryBeforeConceptId
                    || hit.BoundaryAfterId != destination.BoundaryAfterConceptId)
                    return false;
            }
            else
            {
                if (releasePoint.X < viewport.Value.Left || releasePoint.X > viewport.Value.Right
                    || Math.Abs(releasePoint.X - _rowDragPointerPosition.X) > 0.01
                    || destination.ProjectedEdge is null
                    || destination.ProjectedSideSign == 0
                    || !double.IsFinite(destination.ProjectedHitX)
                    || Math.Abs(releasePoint.X - destination.ProjectedHitX) > 0.01
                    || destination.ProjectedSideSign * (releasePoint.Y - (destination.ProjectedEdge == ProjectedDropEdge.Top
                        ? viewport.Value.Top : viewport.Value.Bottom)) <= 0)
                    return false;
                var projectedY = destination.ProjectedEdge == ProjectedDropEdge.Top
                    ? viewport.Value.Top + 1 : viewport.Value.Bottom - 1;
                var projectedHit = ResolverHitTestDirecto(
                    new Point(destination.ProjectedHitX, projectedY), viewport.Value);
                if (projectedHit is null
                    || _rows[projectedHit.TargetIndex].ConceptId != destination.TargetConceptId
                    || projectedHit.Zone != destination.Zone
                    || projectedHit.BoundaryBeforeId != destination.BoundaryBeforeConceptId
                    || projectedHit.BoundaryAfterId != destination.BoundaryAfterConceptId)
                    return false;
            }
            if (!DestinoSigueVisible(destination))
                return false;
            var expectedLine = destination.Zone switch
            {
                RowDropZone.Before => FilaRealizada(destination.TargetConceptId)?.Bounds.Top,
                RowDropZone.Inside => FilaRealizada(destination.TargetConceptId)?.Bounds.Bottom,
                _ when _rows[destination.TargetIndex].Concepto.EsAgrupador
                    => FilaRealizada(destination.BoundaryAfterConceptId ?? destination.TargetConceptId)?.Bounds.Bottom,
                _ => FilaRealizada(destination.TargetConceptId)?.Bounds.Bottom
            };
            var overlayLine = expectedLine is double gridLine
                ? GridPresupuesto.TranslatePoint(new Point(0, gridLine), RowDragOverlay)?.Y
                : null;
            return overlayLine is double line && double.IsFinite(line)
                && double.IsFinite(destination.IndicatorLineY)
                && Math.Abs(line - destination.IndicatorLineY) < 0.01;
        }

        private RowDropHit? ResolverHitTestDirecto(Point point, Rect viewport)
        {
            if (point.Y < viewport.Top || point.Y >= viewport.Bottom)
                return null;
            var visuals = FilasRealizadasParaArrastre()
                .Select(item =>
                {
                    var index = _rows.IndexOf(item.Row);
                    var bounds = FilaRealizada(item.Row.ConceptId)?.Bounds ?? new Rect();
                    return (item.Row, Index: index, Bounds: bounds);
                })
                .Where(item => item.Index >= 0 && item.Bounds.Height > 0
                    && point.Y >= item.Bounds.Top && point.Y < item.Bounds.Bottom)
                .ToArray();
            if (visuals.Length != 1)
                return null;
            var hit = visuals[0];
            if (hit.Row.ConceptId == _rowDragDestination?.TargetConceptId
                && !MismaGeometria(hit.Bounds, _rowDragDestination.TargetBounds))
                return null;
            var fraction = (point.Y - hit.Bounds.Top) / hit.Bounds.Height;
            var zone = hit.Row.Concepto.EsAgrupador
                ? fraction < 1d / 3d ? RowDropZone.Before
                    : fraction >= 2d / 3d ? RowDropZone.After : RowDropZone.Inside
                : fraction < 0.5 ? RowDropZone.Before : RowDropZone.After;
            var boundary = zone switch
            {
                RowDropZone.Before => hit.Index,
                RowDropZone.Inside => hit.Index + 1,
                _ => BudgetHierarchyService.CollectHierarchicalBlock(ConstruirJerarquia(_rows), hit.Index).LastOrDefault(hit.Index) + 1
            };
            return new RowDropHit(hit.Index, zone,
                boundary < _rows.Count ? _rows[boundary].ConceptId : null,
                boundary > 0 ? _rows[boundary - 1].ConceptId : null,
                hit.Bounds.Bottom);
        }

        private (PocBudgetRow Row, Rect Bounds)? FilaRealizada(int conceptId)
        {
            var visual = GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .FirstOrDefault(row => row.DataContext is PocBudgetRow item
                    && item.ConceptId == conceptId);
            if (visual?.DataContext is not PocBudgetRow budgetRow
                || visual.TranslatePoint(default, GridPresupuesto) is not { } point)
                return null;
            return (budgetRow, new Rect(point, visual.Bounds.Size));
        }

        private static bool MismaGeometria(Rect actual, Rect expected)
            => Math.Abs(actual.X - expected.X) < 0.01
                && Math.Abs(actual.Y - expected.Y) < 0.01
                && Math.Abs(actual.Width - expected.Width) < 0.01
                && Math.Abs(actual.Height - expected.Height) < 0.01;

        private bool EsPuntoDentroViewport(Point point)
        {
            var viewport = ViewportFilasRealizadas();
            var presenter = GridPresupuesto.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control.GetType().Name == "DataGridRowsPresenter");
            var presenterOrigin = presenter?.TranslatePoint(default, GridPresupuesto);
            return viewport is not null && presenter is not null && presenterOrigin is not null
                && point.X >= presenterOrigin.Value.X
                && point.X <= presenterOrigin.Value.X + presenter.Bounds.Width
                && point.Y >= viewport.Value.Top && point.Y <= viewport.Value.Bottom;
        }

        private bool EsPuntoDentroAnchoViewport(Point point)
        {
            var presenter = GridPresupuesto.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control.GetType().Name == "DataGridRowsPresenter");
            var origin = presenter?.TranslatePoint(default, GridPresupuesto);
            return presenter is not null && origin is not null
                && point.X >= origin.Value.X && point.X <= origin.Value.X + presenter.Bounds.Width;
        }

        private bool DestinoSigueVisible(ResolvedRowDrop destination)
        {
            var viewport = ViewportFilasRealizadas();
            var line = RowDragOverlay.TranslatePoint(
                new Point(0, destination.IndicatorLineY), GridPresupuesto)?.Y;
            return viewport is not null && line is not null && line.Value >= viewport.Value.Top
                && line.Value <= viewport.Value.Bottom
                && destination.TargetIndex >= 0 && destination.TargetIndex < _rows.Count;
        }

        private void OcultarIndicadorArrastre()
        {
            _rowDragDestination = null;
            _rowDragZoneForProbe = double.NaN;
            RowDragIndicator.IsVisible = false;
            RowDragLabel.IsVisible = false;
            RowDragLabelText.Text = string.Empty;
        }

        private void CancelarArrastreFila()
        {
            _rowDragAutoScrollTimer.Stop();
            var pointer = _rowDragPointer;
            _rowDragPointer = null;
            _rowDragOrigin = null;
            _rowDragStarted = false;
            _rowDragSelectedIds = [];
            _rowDragRowIdsAtStart = [];
            _rowDragBlockIdsAtStart = [];
            OcultarIndicadorArrastre();
            if (pointer?.Captured == GridPresupuesto)
                pointer.Capture(null);
        }

        private void ActualizarAutoScrollArrastre()
        {
            var viewport = ViewportFilasRealizadas();
            if (!_rowDragStarted || viewport is null || !EsPuntoDentroAnchoViewport(_rowDragPointerPosition))
            {
                _rowDragAutoScrollTimer.Stop();
                if (_rowDragStarted && !EsPuntoDentroAnchoViewport(_rowDragPointerPosition))
                    OcultarIndicadorArrastre();
                return;
            }

            if (_rowDragPointerPosition.Y >= viewport.Value.Top
                && _rowDragPointerPosition.Y <= viewport.Value.Bottom)
                _rowDragAutoScrollTimer.Stop();
            else
                _rowDragAutoScrollTimer.Start();
        }

        private void OnRowDragAutoScrollTick(object? sender, EventArgs e)
        {
            _rowDragAutoScrollTickCount++;
            if (_rowDragPointer is null || _rowDragPointer.Captured != GridPresupuesto || !_rowDragStarted)
            {
                _rowDragAutoScrollTimer.Stop();
                OcultarIndicadorArrastre();
                return;
            }

            var viewport = ViewportFilasRealizadas();
            if (viewport is null || !EsPuntoDentroAnchoViewport(_rowDragPointerPosition))
            {
                _rowDragAutoScrollTimer.Stop();
                OcultarIndicadorArrastre();
                return;
            }

            var top = viewport.Value.Top;
            var bottom = viewport.Value.Bottom;
            var direction = _rowDragPointerPosition.Y < top ? -1
                : _rowDragPointerPosition.Y > bottom ? 1 : 0;
            if (direction == 0)
            {
                _rowDragAutoScrollTimer.Stop();
                return;
            }

            var realized = FilasRealizadasParaArrastre();
            if (realized.Length == 0)
            {
                _rowDragAutoScrollTimer.Stop();
                return;
            }
            var edgeRowIndex = _rows.IndexOf(direction < 0 ? realized[0].Row : realized[^1].Row);
            var nextIndex = edgeRowIndex + direction;
            while (nextIndex >= 0 && nextIndex < _rows.Count && _rows[nextIndex].ConceptId <= 0)
                nextIndex += direction;
            if (nextIndex < 0 || nextIndex >= _rows.Count)
            {
                GridPresupuesto.ScrollIntoView(realized[direction < 0 ? 0 : realized.Length - 1].Row, null);
                GridPresupuesto.UpdateLayout();
                _rowDragAutoScrollTerminalIntoViewCountForProbe++;
                var updatedViewport = ViewportFilasRealizadas();
                if (updatedViewport is null)
                {
                    OcultarIndicadorArrastre();
                }
                else
                {
                    var projectedTerminalPoint = new Point(_rowDragPointerPosition.X,
                        direction < 0 ? updatedViewport.Value.Top + 1 : updatedViewport.Value.Bottom - 1);
                    ActualizarDestinoArrastre(projectedTerminalPoint, projectedByAutoScroll: true);
                    if (_rowDragDestination is not { } terminalDestination
                        || !DestinoSigueVisible(terminalDestination))
                        OcultarIndicadorArrastre();
                }
                _rowDragAutoScrollTimer.Stop();
                return;
            }
            var identity = _rows[nextIndex];
            _rowDragAutoScrollTargetIdForProbe = identity.ConceptId;
            GridPresupuesto.ScrollIntoView(identity, null);
            GridPresupuesto.UpdateLayout();
            var after = FilasRealizadasParaArrastre();
            if (!after.Any(item => ReferenceEquals(item.Row, identity)))
            {
                _rowDragAutoScrollTimer.Stop();
                OcultarIndicadorArrastre();
                return;
            }
            var projectedPoint = new Point(_rowDragPointerPosition.X,
                direction < 0 ? top + 1 : bottom - 1);
            ActualizarDestinoArrastre(projectedPoint, projectedByAutoScroll: true);
            var destination = _rowDragDestination;
            if (destination is null || !DestinoSigueVisible(destination))
                OcultarIndicadorArrastre();
        }

        private ScrollBar? BarraDesplazamientoVertical()
            => GridPresupuesto.GetVisualDescendants().OfType<ScrollBar>()
                .FirstOrDefault(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical
                    && bar.Maximum > bar.Minimum);

        private (double Top, double Bottom)? ViewportFilasRealizadas()
        {
            var presenter = GridPresupuesto.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control.GetType().Name == "DataGridRowsPresenter");
            if (presenter is null || presenter.Bounds.Height <= 0)
                return null;
            var position = presenter.TranslatePoint(default, GridPresupuesto);
            return position is null
                ? null
                : (position.Value.Y, position.Value.Y + presenter.Bounds.Height);
        }

        private (PocBudgetRow Row, double Top, double Bottom)[] FilasRealizadasParaArrastre()
        {
            var viewport = ViewportFilasRealizadas();
            if (viewport is null)
                return [];
            return GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .Where(row => row.DataContext is PocBudgetRow budgetRow
                    && budgetRow.ConceptId > 0 && row.Bounds.Height > 0)
                .Select(row =>
                {
                    var position = row.TranslatePoint(default, GridPresupuesto);
                    return new
                    {
                        Row = (PocBudgetRow)row.DataContext!,
                        Position = position,
                        Height = row.Bounds.Height
                    };
                })
                .Where(item => item.Position is not null
                    && item.Position.Value.Y + item.Height > viewport.Value.Top
                    && item.Position.Value.Y < viewport.Value.Bottom)
                .OrderBy(item => item.Position!.Value.Y)
                .Select(item => (item.Row, item.Position!.Value.Y, item.Position.Value.Y + item.Height))
                .ToArray();
        }

        private async void MoverFilasPorArrastre(
            PocBudgetRow origin, ResolvedRowDrop destination)
        {
            if (_rowReorderInFlight || _rowOrderReconciliationRequired
                || !_controller.IsSessionOpen || !_rows.Contains(origin)
                || destination.SessionGeneration != _sessionGeneration
                || !_rows.Select(row => row.ConceptId).SequenceEqual(destination.RowIds)
                || destination.Plan.Command is null)
                return;
            await EjecutarPlanReordenamiento(destination.Plan);
        }

        private static bool EsMovimientoJerarquicoSeguro(
            IReadOnlyList<PocBudgetRow> original, RowReorderPlanBuilder.Plan plan)
        {
            var before = RowReorderPlanBuilder.GetParentIds(original);
            var movedIds = plan.Block.Rows.Select(index => original[index].ConceptId).ToHashSet();
            foreach (var row in original)
            {
                if (before.GetValueOrDefault(row.ConceptId)
                    == plan.ResultingParentIds.GetValueOrDefault(row.ConceptId))
                    continue;
                var oldParentId = before.GetValueOrDefault(row.ConceptId);
                if (!movedIds.Contains(row.ConceptId)
                    || oldParentId is int parentId && movedIds.Contains(parentId))
                    return false;
            }
            return true;
        }

        internal void SeleccionarFilaCompleta(int conceptId, bool extender, bool alternar)
        {
            var ids = _rows.Select(row => row.ConceptId).ToArray();
            _rowSelection.Select(conceptId, ids, extender, alternar);
            AplicarSeleccionVisualDeFilas();
            EstablecerEstado(preparando: false);
        }

        private void AplicarSeleccionVisualDeFilas()
        {
            var selected = _rowSelection.SelectedIds.ToHashSet();
            foreach (var row in _rows)
                row.SetRowSelected(selected.Contains(row.ConceptId));
        }

        private async void MoverFilasSeleccionadas(bool arriba)
        {
            if (_rowReorderInFlight || _rowOrderReconciliationRequired
                || !_controller.IsSessionOpen || _rows.Count == 0)
                return;
            if (!JerarquiaDeCatalogo(_rows))
            {
                Log("No se puede reordenar: hay agrupadores con niveles fuera del catálogo jerárquico.");
                return;
            }

            var indexes = _rowSelection.GetSelectedIndexes(_rows.Select(row => row.ConceptId).ToArray());
            if (indexes.Count == 0)
                return;
            var anchorIndex = _rowSelection.AnchorId is int anchor
                ? _rows.ToList().FindIndex(row => row.ConceptId == anchor)
                : indexes[0];
            var hierarchy = _rows.Select((row, index) => new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
                HasContent = row.ConceptId > 0,
                IsConcept = !row.Concepto.EsAgrupador
            }).ToArray();
            var block = BudgetGridInteractionService.BuildRowDragBlock(anchorIndex, indexes, hierarchy);
            if (!block.IsValid)
                return;
            var contiguous = indexes.Count == 1
                || indexes[^1] - indexes[0] + 1 == indexes.Count;
            if (!contiguous || !indexes.Contains(anchorIndex))
                Log("La selección de filas no es contigua o no contiene el origen: se moverá solo la fila origen, como en WinForms.");

            var dropIndex = arriba
                ? block.FirstRow - 1
                : Math.Min(_rows.Count - 1, block.LastRow + 1);

            RowReorderPlanBuilder.Plan plan;
            try
            {
                var rows = _rows.ToArray();
                var blockStartsWithAggregator = block.Rows.Count > 0
                    && rows[block.FirstRow].Concepto.EsAgrupador;
                if (blockStartsWithAggregator)
                {
                    var adjacentAggregatorMove = RowReorderPlanBuilder.BuildAdjacentMove(
                        rows, indexes, anchorIndex, arriba, _controller.Session!.Project.Id);
                    if (adjacentAggregatorMove?.Command is null)
                        return;
                    plan = adjacentAggregatorMove;
                }
                else
                {
                    if (dropIndex < 0)
                        return;
                    plan = RowReorderPlanBuilder.Build(
                        rows, indexes, anchorIndex, dropIndex, _controller.Session!.Project.Id);
                }
            }
            catch (Exception ex)
            {
                Log($"No se pudo preparar el movimiento: {ex.Message}");
                return;
            }

            if (plan.Command is null)
                return;

            await EjecutarPlanReordenamiento(plan);
        }

        private static bool JerarquiaDeCatalogo(IReadOnlyList<PocBudgetRow> rows)
            => rows.All(row => !row.Concepto.EsAgrupador
                || row.Concepto.Nivel is >= 0 and <= 4
                    && BudgetHierarchyService.GetLevelFromType(row.Tipo) == row.Concepto.Nivel);

        private async Task EjecutarPlanReordenamiento(RowReorderPlanBuilder.Plan plan)
        {
            if (plan.Command is null || _rowReorderInFlight)
                return;
            _rowReorderExecutionCount++;
            _rowReorderInFlight = true;
            GridPresupuesto.IsEnabled = false;
            EstablecerEstado(preparando: false);
            var sessionGeneration = _sessionGeneration;
            try
            {
                if (RowReorderBeforePersistForProbe is { } beforePersist)
                    await beforePersist();
                var result = await Task.Run(() => BudgetPersistenceService.ExecuteReorderCommand(
                    new SOPRO.Data.Factories.ProjectDbContextFactory(),
                    _controller.CopyPath!, plan.Command));
                if (sessionGeneration != _sessionGeneration || !_controller.IsSessionOpen)
                    return;

                if (!result.IsCommitted)
                    Log(result.Status == BudgetOperationStatus.Conflict
                        ? "El movimiento no se guardó porque las filas cambiaron desde la carga. Se recargará el presupuesto; no se reintentó."
                        : result.Status == BudgetOperationStatus.OutcomeUnknown
                            ? "No se pudo confirmar el movimiento. Se consultará el presupuesto antes de otra operación; no se reintentó."
                            : $"El movimiento no se guardó ({result.Status}): {result.Message}");

                if (!RefrescarFilasPreservandoEstado())
                {
                    _rowOrderReconciliationRequired = true;
                    Log("No se pudo reconciliar el orden de filas; los movimientos quedan deshabilitados.");
                    return;
                }

                var actualIds = _rows.Select(row => row.ConceptId).ToArray();
                if (result.IsCommitted && !actualIds.SequenceEqual(plan.ResultingConceptIds))
                {
                    _rowOrderReconciliationRequired = true;
                    Log("El orden recargado no coincide con el confirmado. No se reintentó y los movimientos quedan deshabilitados.");
                    return;
                }
                var confirmedParents = result.Confirmed?.Order.ToDictionary(
                    row => row.ConceptId, row => row.ParentId);
                var actualParents = _rows.ToDictionary(row => row.ConceptId, row => row.Concepto.PadreId);
                if (result.IsCommitted && (confirmedParents is null
                    || actualParents.Count != confirmedParents.Count
                    || actualParents.Any(pair =>
                        confirmedParents.GetValueOrDefault(pair.Key) != pair.Value)))
                {
                    _rowOrderReconciliationRequired = true;
                    Log("Los padres persistidos recargados no coinciden con la confirmación. No se reintentó y los movimientos quedan deshabilitados.");
                    return;
                }
                if (result.IsCommitted && (confirmedParents is null
                    || confirmedParents.Count != plan.ResultingPersistedParentIds.Count
                    || plan.ResultingPersistedParentIds.Any(pair =>
                        confirmedParents.GetValueOrDefault(pair.Key) != pair.Value)))
                {
                    _rowOrderReconciliationRequired = true;
                    Log("Los padres confirmados no coinciden con la intención calculada. No se reintentó y los movimientos quedan deshabilitados.");
                    return;
                }
                var visualParents = RowReorderPlanBuilder.GetParentIds(_rows);
                if (result.IsCommitted && plan.ResultingParentIds.Any(pair =>
                        visualParents.GetValueOrDefault(pair.Key) != pair.Value))
                {
                    _rowOrderReconciliationRequired = true;
                    Log("La estructura visual recargada no coincide con el destino solicitado. No se reintentó y los movimientos quedan deshabilitados.");
                    return;
                }

                _rowOrderReconciliationRequired = false;
                Log(result.IsCommitted
                    ? "Filas reordenadas y confirmadas en una sola transacción."
                    : "Movimiento no confirmado; se restauró la presentación desde la base.");
            }
            catch (Exception ex)
            {
                Log($"Resultado incierto al mover filas: {ex.Message}. Se recargará; no se reintentará.");
                if (!RefrescarFilasPreservandoEstado())
                {
                    _rowOrderReconciliationRequired = true;
                    Log("La reconciliación falló; los movimientos quedan deshabilitados.");
                }
            }
            finally
            {
                _rowReorderInFlight = false;
                if (!_closing)
                {
                    GridPresupuesto.IsEnabled = _controller.IsSessionOpen;
                    EstablecerEstado(preparando: false);
                }
            }
        }

        private string ColumnIdentity(DataGridColumn column)
            => column.SortMemberPath ?? _columnInternalNames.GetValueOrDefault(column, string.Empty);

        internal IReadOnlyList<string> ColumnasVisibles
            => GridPresupuesto.Columns
                .Where(column => column.IsVisible
                    && column.SortMemberPath != CellSelectionBehavior.RowSelectorColumnIdentity)
                .OrderBy(column => column.DisplayIndex)
                .Select(InternalName)
                .ToArray();

        internal IReadOnlyList<string> IdentidadesVisibles
            => GridPresupuesto.Columns
                .Where(column => column.IsVisible
                    && column.SortMemberPath != CellSelectionBehavior.RowSelectorColumnIdentity)
                .OrderBy(column => column.DisplayIndex)
                .Select(ColumnIdentity)
                .ToArray();

        internal bool OrdenColumnasOcupado => _orderCommitScheduled || _orderWriteInFlight;
        internal bool ReordenamientoFilasOcupado => _rowReorderInFlight;
        internal bool RowDragIndicatorVisibleForProbe => RowDragIndicator.IsVisible;
        internal bool RowDragDestinationProjectedForProbe => _rowDragDestination?.ProjectedByAutoScroll ?? false;
        internal bool RowDragLabelVisibleForProbe => RowDragLabel.IsVisible;
        internal string? RowDragLabelTextForProbe => RowDragLabelText.Text;
        internal bool RowDragAutoScrollActiveForProbe => _rowDragAutoScrollTimer.IsEnabled;
        internal int RowDragAutoScrollTickCountForProbe => _rowDragAutoScrollTickCount;
        internal int RowDragAutoScrollTerminalIntoViewCountForProbe => _rowDragAutoScrollTerminalIntoViewCountForProbe;
        internal int RowDragAutoScrollTargetIdForProbe => _rowDragAutoScrollTargetIdForProbe;
        internal string RowDragRejectReasonForProbe => _rowDragRejectReasonForProbe;
        internal string RowIdsForProbe => string.Join(",", _rows.Select(row => row.ConceptId));
        internal int RowDragDropTargetIndexForProbe => _rowDragDestination?.TargetIndex ?? -1;
        internal int RowDragTargetConceptIdForProbe => _rowDragDestination?.TargetConceptId ?? -1;
        internal double RowDragIndicatorGridYForProbe => _rowDragDestination is { } destination
            ? RowDragOverlay.TranslatePoint(new Point(0, destination.IndicatorLineY), GridPresupuesto)?.Y ?? double.NaN
            : double.NaN;
        internal double RowDragCanvasTopForProbe => Canvas.GetTop(RowDragIndicator);
        internal Canvas RowDragOverlayForProbe => RowDragOverlay;
        internal int? RowDragBoundaryBeforeIdForProbe => _rowDragDestination?.BoundaryBeforeConceptId;
        internal int? RowDragBoundaryAfterIdForProbe => _rowDragDestination?.BoundaryAfterConceptId;
        internal IReadOnlyList<int> RowDragBlockIdsForProbe => _rowDragDestination?.BlockConceptIds ?? [];
        internal IReadOnlyList<int> RowDragRootIdsForProbe => _rowDragDestination?.RootConceptIds ?? [];
        internal bool RowDragIntoTargetForProbe => _rowDragDestination?.IntoTarget ?? false;
        internal bool RowDragInsertBeforeForProbe => _rowDragDestination?.InsertBefore ?? false;
        internal double RowDragZoneForProbe => _rowDragZoneForProbe;
        internal string RowDragAutoScrollStateForProbe
            => $"drag={_rowDragPointer is not null}/{_rowDragStarted}; viewport={ViewportFilasRealizadas()}; "
                + $"bar={BarraDesplazamientoVertical()?.Value}/{BarraDesplazamientoVertical()?.Maximum}; "
                + $"pointerY={_rowDragPointerPosition.Y}";
        internal void TickRowDragAutoScrollForProbe()
        {
            if (!_rowDragAutoScrollTimer.IsEnabled)
                throw new InvalidOperationException("El probe intentó bombear un tick de autoscroll detenido.");
            OnRowDragAutoScrollTick(this, EventArgs.Empty);
        }
        internal int RowReorderExecutionCountForProbe => _rowReorderExecutionCount;
        internal bool RowOrderReconciliationRequiredForProbe => _rowOrderReconciliationRequired;
        internal void MarkRowOrderReconciliationRequiredForProbe() => _rowOrderReconciliationRequired = true;
        internal void ClearRowOrderReconciliationRequiredForProbe() => _rowOrderReconciliationRequired = false;
        internal void LoseRowDragCaptureForProbe()
        {
            if (_rowDragPointer is { } pointer)
                pointer.Capture(null);
        }
        internal bool EdicionPresupuestoPendiente => _budgetEditDispatchPending;
        internal int SeleccionesTipoPorRaton => _typeOptionMouseSelectionCount;
        internal void ProgramarEdicionPendienteParaPrueba(Action edit)
            => _ = ProgramarEdicionPresupuesto(edit);
        internal IReadOnlyCollection<int> FilasSeleccionadas => _rowSelection.SelectedIds;
        internal string CopiarSeleccionDeCeldasParaPrueba() => _cellSelection.CopyTsv();
        internal string? LeerTextoCeldaRenderizada(int conceptId, string internalName)
        {
            var row = _rows.FirstOrDefault(item => item.ConceptId == conceptId);
            var column = _columnInternalNames.FirstOrDefault(pair => pair.Value == internalName).Key;
            if (row is null || column is null)
                return null;

            var identity = ColumnIdentity(column);
            var header = GridPresupuesto.GetVisualDescendants().OfType<DataGridColumnHeader>()
                .FirstOrDefault(item => item.Content is PocGridHeader stable && stable.ColumnIdentity == identity);
            if (header is null)
                return null;

            var headerOrigin = OffsetToGrid(header);
            var cells = GridPresupuesto.GetVisualDescendants().OfType<DataGridCell>()
                .Where(cell => ReferenceEquals(cell.DataContext, row));
            foreach (var cell in cells)
            {
                var cellOrigin = OffsetToGrid(cell);
                var centerX = cellOrigin.X + cell.Bounds.Width / 2;
                if (centerX < headerOrigin.X || centerX > headerOrigin.X + header.Bounds.Width)
                    continue;
                return cell.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;
            }

            return null;
        }

        private Avalonia.Point OffsetToGrid(Visual visual)
        {
            var offset = new Avalonia.Point();
            Visual? current = visual;
            while (current is not null && current != GridPresupuesto)
            {
                offset += current.Bounds.Position;
                current = current.GetVisualParent();
            }
            return current == GridPresupuesto ? offset : new Avalonia.Point(double.NaN, double.NaN);
        }

        private void ProgramarGuardadoOrdenColumnas()
        {
            if (_restoringColumns || _closing || _orderReconciliationRequired || !_controller.IsSessionOpen
                || _orderWriteInFlight || _orderCommitScheduled)
                return;
            _orderCommitScheduled = true;
            EstablecerEstado(preparando: false);
            Dispatcher.UIThread.Post(() =>
            {
                _orderCommitScheduled = false;
                if (_closing || !_controller.IsSessionOpen || _orderWriteInFlight)
                {
                    EstablecerEstado(preparando: false);
                    return;
                }

                if (!TryBuildCompleteColumnOrder(out var entries))
                {
                    Log("El cambio de orden no se guardó: la vista no contiene la configuración completa de columnas reales.");
                    EstablecerEstado(preparando: false);
                    return;
                }

                if (entries.Select(entry => entry.Orden)
                    .All(index => index < _orderSnapshot.Count
                        && _orderSnapshot.OrderBy(column => column.Orden).ThenBy(column => column.Id)
                            .ElementAt(index).Id == entries[index].ColumnId))
                {
                    EstablecerEstado(preparando: false);
                    return;
                }

                _ = GuardarOrdenColumnasAsync(entries, _sessionGeneration);
            }, DispatcherPriority.Background);
        }

        private bool TryBuildCompleteColumnOrder(out IReadOnlyList<BudgetColumnOrderEntry> entries)
        {
            entries = Array.Empty<BudgetColumnOrderEntry>();
            if (_orderSnapshot.Count == 0
                || _columnDefinitions.Any(definition =>
                    !definition.IsFillColumn
                    && (definition.SourceColumn is null || definition.SourceColumn.Id <= 0)))
                return false;

            var baseline = _orderSnapshot.OrderBy(column => column.Orden)
                .ThenBy(column => column.Id).ToArray();
            if (baseline.Length == 0 || _columnIds.Count != baseline.Length)
                return false;

            var visibleSlots = baseline.Select((column, index) => (column, index))
                .Where(item => item.column.Visible)
                .Select(item => item.index)
                .ToArray();
            var visibleOrder = GridPresupuesto.Columns
                .Where(column => column.IsVisible && _columnIds.ContainsKey(column))
                .OrderBy(column => column.DisplayIndex)
                .Select(column => _columnIds[column])
                .ToArray();
            if (visibleOrder.Length != visibleSlots.Length
                || visibleOrder.Distinct().Count() != visibleOrder.Length
                || visibleOrder.Any(id => baseline.All(column => column.Id != id)))
                return false;

            var completeOrder = baseline.Select(column => column.Id).ToArray();
            for (var i = 0; i < visibleSlots.Length; i++)
                completeOrder[visibleSlots[i]] = visibleOrder[i];

            entries = completeOrder
                .Select((columnId, order) => new BudgetColumnOrderEntry(columnId, order))
                .ToArray();
            return true;
        }

        private async Task GuardarOrdenColumnasAsync(
            IReadOnlyList<BudgetColumnOrderEntry> entries,
            int generation)
        {
            if (_orderWriteInFlight || _closing || !_controller.IsSessionOpen)
                return;

            _orderWriteInFlight = true;
            GridPresupuesto.CanUserReorderColumns = false;
            EstablecerEstado(preparando: false);
            try
            {
                var expected = _orderSnapshot.ToArray();
                var result = await Task.Run(() => _controller.UpdateColumnOrder(expected, entries));
                if (_closing || generation != _sessionGeneration || !_controller.IsSessionOpen)
                    return;

                if (result.IsCommitted)
                {
                    _orderSnapshot = result.ConfirmedColumns
                        .OrderBy(column => column.Orden).ThenBy(column => column.Id).ToArray();
                    Log("Orden de columnas guardado de forma atómica; las columnas ocultas conservaron sus posiciones.");
                    return;
                }

                Log(result.Status == BudgetOperationStatus.Conflict
                    ? "El orden no se guardó porque otra operación cambió la configuración de columnas. Se recargará la configuración confirmada."
                    : result.Status == BudgetOperationStatus.OutcomeUnknown
                        ? "No se pudo confirmar si el orden quedó guardado. Se consultará la configuración antes de permitir otro intento."
                        : $"El orden de columnas no se guardó ({result.Status}): {result.Message ?? "sin detalle"}");

                try
                {
                    RecargarColumnasConfirmadas();
                    if (_orderReconciliationRequired)
                        throw new InvalidOperationException("La vista recargada no coincide con la configuración confirmada.");
                }
                catch (Exception reloadException)
                {
                    _orderReconciliationRequired = true;
                    Log($"No se pudo confirmar la configuración de columnas tras el resultado {result.Status}: "
                        + reloadException.Message + ". No se reintentó.");
                }
            }
            catch (Exception ex)
            {
                if (!_closing && generation == _sessionGeneration && _controller.IsSessionOpen)
                {
                    Log($"Resultado incierto al guardar el orden de columnas: {ex.Message}. "
                        + "Se consultará la configuración; no se reintentará.");
                    try
                    {
                        RecargarColumnasConfirmadas();
                        if (_orderReconciliationRequired)
                            throw new InvalidOperationException("La vista recargada no coincide con la configuración confirmada.");
                    }
                    catch (Exception reloadException)
                    {
                        _orderReconciliationRequired = true;
                        Log($"No se pudo confirmar la configuración tras el resultado incierto: {reloadException.Message}");
                    }
                }
            }
            finally
            {
                _orderWriteInFlight = false;
                GridPresupuesto.CanUserReorderColumns = !_orderReconciliationRequired;
                if (!_closing)
                    EstablecerEstado(preparando: false);
            }
        }

        private void RecargarColumnasConfirmadas()
        {
            var selectedRowId = GridPresupuesto.SelectedItem is PocBudgetRow row ? row.ConceptId : (int?)null;
            var currentIdentity = GridPresupuesto.CurrentColumn is { } current
                ? ColumnIdentity(current)
                : null;
            var view = _controller.LoadColumnView();
            CargarColumnas(view.Definitions, view.Configuration);
            if (selectedRowId is int id)
                GridPresupuesto.SelectedItem = _rows.FirstOrDefault(item => item.ConceptId == id);
            GridPresupuesto.CurrentColumn = GridPresupuesto.Columns.FirstOrDefault(column =>
                column.IsVisible && ColumnIdentity(column) == currentIdentity)
                ?? GridPresupuesto.Columns.FirstOrDefault(column => column.IsVisible);
            _cellSelection.Reconcile();
        }

        /// <summary>
        /// Actualización selectiva a nivel VM: recarga canónica completa
        /// (BudgetLoadService recalcula hojas y totales de agrupadores) y
        /// FUSIÓN en la lista existente por ConceptId — las filas que existen
        /// se actualizan in situ con INPC y solo se añaden/eliminan las que
        /// aparecieron/desaparecieron. El ItemsSource no se reconstruye, así
        /// que la selección, la columna actual y el desplazamiento de la grilla
        /// se preservan por construcción. Se eligió este enfoque frente a
        /// restaurar offsets tras una recarga porque DataGridRowsPresenter no
        /// expone ILogicalScrollable accesible y el mecanismo de desplazamiento
        /// del control no es público; la fusión es segura porque todos los
        /// valores vienen de la carga canónica.
        /// </summary>
        internal bool RefrescarFilasPreservandoEstado()
        {
            CancelarArrastreFila();
            var indiceSeleccionado = GridPresupuesto.SelectedIndex;
            var filaSeleccionada = GridPresupuesto.SelectedItem as PocBudgetRow;

            List<BudgetGridRowDisplay> filasCargadas;
            try
            {
                filasCargadas = _controller.LoadDisplays().ToList();
            }
            catch (Exception ex)
            {
                Log($"No se pudo recargar la grilla: {ex.Message}");
                return false;
            }

            var porConceptId = new Dictionary<int, PocBudgetRow>();
            foreach (var fila in _rows)
            {
                porConceptId[fila.ConceptId] = fila;
            }

            var posiciones = new List<PocBudgetRow>();
            foreach (var display in filasCargadas)
            {
                if (porConceptId.TryGetValue(display.Concepto.Id, out var existente))
                {
                    existente.ActualizarDesde(display);
                    posiciones.Add(existente);
                }
                else
                {
                    var nueva = new PocBudgetRow(display);
                    porConceptId[nueva.ConceptId] = nueva;
                    posiciones.Add(nueva);
                }
            }

            for (var i = _rows.Count - 1; i >= 0; i--)
            {
                if (!posiciones.Contains(_rows[i]))
                {
                    _rows.RemoveAt(i);
                }
            }

            for (var i = 0; i < posiciones.Count; i++)
            {
                var objetivo = posiciones[i];
                if (i < _rows.Count && ReferenceEquals(_rows[i], objetivo))
                {
                    continue;
                }

                var indiceActual = _rows.IndexOf(objetivo);
                if (indiceActual >= 0)
                {
                    _rows.RemoveAt(indiceActual);
                    _rows.Insert(i, objetivo);
                }
                else
                {
                    _rows.Insert(i, objetivo);
                }
            }

            _cellSelection.Reconcile();
            _rowSelection.Reconcile(_rows.Select(row => row.ConceptId).ToArray());
            AplicarSeleccionVisualDeFilas();
            if (filaSeleccionada is not null)
            {
                var indice = _rows.IndexOf(_rows.FirstOrDefault(r => r.ConceptId == filaSeleccionada.ConceptId));
                if (indice >= 0 && indice != indiceSeleccionado)
                {
                    GridPresupuesto.SelectedIndex = indice;
                }
            }
            _typeReconciliationRequired = false;
            EstablecerEstado(preparando: false);
            return true;
        }
        private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
        {
            _editando = false;
            if (e.EditAction == DataGridEditAction.Cancel || e.Row.DataContext is not PocBudgetRow fila)
            {
                return;
            }

            // Enrutado por encabezado: DisplayIndex puede cambiar por reordenamiento.
            var internalName = InternalName(e.Column);
            if (internalName == "Tipo")
            {
                if (e.EditingElement is ComboBox typeEditor
                    && typeEditor.SelectedItem is string proposedType
                    && fila.Concepto.EsAgrupador)
                {
                    ProgramarEdicionPresupuesto(() => AplicarCambioTipoAgrupador(fila, proposedType));
                }
                else
                {
                    Log("El tipo solo se puede cambiar entre agrupadores; los conceptos no se convierten.");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                }
                return;
            }

            if (e.EditingElement is not TextBox editor)
                return;

            if (internalName == "Cantidad")
            {
                if (!fila.EditableCantidad)
                {
                    Log($"La fila \"{fila.Clave}\" (tipo {fila.Tipo}, id {fila.ConceptId}) es agrupador o no tiene "
                        + "matriz; la cantidad no es editable.");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                if (!PocProjectController.TryParseCantidad(editor.Text, out var cantidad))
                {
                    Log($"Cantidad rechazada en {fila.Clave}: \"{editor.Text}\". No es un número "
                        + "válido en la cultura actual (fallo cerrado: no se guardó nada).");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                // Capturar el texto del editor EN el evento: tras el commit Avalonia
                // retira/recicla el TextBox y su Text ya no es fiable. El refresco se
                // agenda con prioridad Background para que el DataGrid termine su
                // pipeline de commit antes de reconstruir el ItemsSource.
                var textoCantidad = editor.Text.Trim();
                ProgramarEdicionPresupuesto(() => AplicarEdicionCantidad(fila, cantidad, textoCantidad));
            }
            else if (internalName == "Unidad")
            {
                if (!fila.EditableCantidad)
                {
                    Log($"La fila \"{fila.Clave}\" (tipo {fila.Tipo}, id {fila.ConceptId}) es agrupador o no tiene "
                        + "matriz; la unidad no es editable (mismo criterio que la cantidad: solo conceptos).");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                if (!PocProjectController.TextoPropuestoValido(editor.Text))
                {
                    Log($"Unidad rechazada en {fila.Clave}: vacía o solo espacios (fallo cerrado: no se guardó nada).");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                var textoUnidad = editor.Text;
                ProgramarEdicionPresupuesto(
                    () => AplicarEdicionTexto(fila, BudgetTextEditField.Unidad, textoUnidad, "Unidad"));
            }
            else if (internalName == "Descripcion")
            {
                if (!PocProjectController.TextoPropuestoValido(editor.Text))
                {
                    Log($"Descripción rechazada en {fila.Clave}: vacía o solo espacios (fallo cerrado: "
                        + "no se guardó nada). Para dejarla en blanco usa la versión estable de escritorio.");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                var textoDescripcion = editor.Text;
                ProgramarEdicionPresupuesto(
                    () => AplicarEdicionTexto(fila, BudgetTextEditField.Descripcion, textoDescripcion, "Descripción"));
            }
            else if (internalName == "Clave")
            {
                var clavePropuesta = editor.Text.Trim();
                ProgramarEdicionPresupuesto(() => AplicarAsignacionClave(fila, clavePropuesta));
            }
        }

        private bool ProgramarEdicionPresupuesto(Action edit)
        {
            ArgumentNullException.ThrowIfNull(edit);
            if (_budgetEditDispatchPending || _altaConceptoEnCurso
                || _typeReconciliationRequired || !_controller.IsSessionOpen)
            {
                Log("La edición no se inició porque ya hay otra operación o falta reconciliar la grilla.");
                return false;
            }

            _budgetEditDispatchPending = true;
            var generation = _sessionGeneration;
            EstablecerEstado(preparando: true);
            Dispatcher.UIThread.Post(() =>
            {
                if (generation != _sessionGeneration || !_controller.IsSessionOpen || _closing)
                {
                    _budgetEditDispatchPending = false;
                    if (!_closing)
                        EstablecerEstado(preparando: false);
                    return;
                }

                _budgetEditDispatchPending = false;
                EstablecerEstado(preparando: false);
                try
                {
                    edit();
                }
                catch (Exception ex)
                {
                    Log($"No se pudo ejecutar la edición pendiente: {ex.Message}. Se recargará; no se reintentará.");
                    if (!RefrescarFilasPreservandoEstado())
                    {
                        _typeReconciliationRequired = true;
                        GridPresupuesto.IsEnabled = false;
                        EstablecerEstado(preparando: false);
                    }
                }
            }, DispatcherPriority.Background);
            return true;
        }

        private async void AplicarCambioTipoAgrupador(PocBudgetRow fila, string tipo)
        {
            if (_altaConceptoEnCurso || !_controller.IsSessionOpen)
                return;
            _altaConceptoEnCurso = true;
            EstablecerEstado(preparando: true);
            var generation = _sessionGeneration;
            try
            {
                var result = await Task.Run(() => _controller.EditAggregatorType(fila, tipo));
                if (generation != _sessionGeneration || !_controller.IsSessionOpen)
                    return;
                if (!ReconciliarCambioTipo(result))
                    return;
            }
            catch (Exception ex)
            {
                Log($"Resultado incierto al cambiar el tipo: {ex.Message}. Se recargará; no se reintentará.");
                if (generation == _sessionGeneration && _controller.IsSessionOpen)
                    ReconciliarCambioTipo(new PocEditResult(false, "OutcomeUnknown", ex.Message));
            }
            finally
            {
                _altaConceptoEnCurso = false;
                EstablecerEstado(preparando: false);
            }
        }

        private void OnTypeEditorSelectionChanged(PocBudgetRow row, ComboBox editor)
        {
            if (editor.SelectedItem is not string selectedType
                || selectedType == row.Tipo || !_controller.IsSessionOpen)
                return;
            ProgramarEdicionPresupuesto(() =>
            {
                GridPresupuesto.CancelEdit();
                Log($"Aplicando tipo seleccionado: {selectedType}.");
                AplicarCambioTipoAgrupador(row, selectedType);
            });
        }

        private void PrepararOpcionTipoParaRaton(ComboBox editor, ComboBoxItem item)
        {
            if (item.Tag is true)
                return;
            item.Tag = true;
            item.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left
                    && item.Content is string selectedType
                    && editor.IsDropDownOpen)
                {
                    _typeOptionMouseSelectionCount++;
                    editor.SelectedItem = selectedType;
                    editor.IsDropDownOpen = false;
                }
            };
        }

        internal bool ReconciliarCambioTipo(PocEditResult result, Func<bool>? refresh = null)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (!(refresh?.Invoke() ?? RefrescarFilasPreservandoEstado()))
            {
                _typeReconciliationRequired = true;
                GridPresupuesto.IsEnabled = false;
                Log("No se pudo reconciliar el resultado del cambio de tipo. La grilla queda bloqueada "
                    + "hasta completar una recarga; no se reintentó.");
                EstablecerEstado(preparando: false);
                return false;
            }

            Log(result.IsCommitted
                ? "Tipo de agrupador confirmado. Se recargaron jerarquía e importes."
                : $"Cambio de tipo no confirmado ({result.Status}): {result.Message}. "
                    + "Se recargó el presupuesto; no se reintentó.");
            return true;
        }

        private async void AplicarAsignacionClave(
            PocBudgetRow fila, string clavePropuesta, bool explicitApuSelection = false)
        {
            _altaConceptoEnCurso = true;
            EstablecerEstado(preparando: true);
            try
            {
                var result = await Task.Run(
                    () => _controller.ChangeConceptKey(fila, clavePropuesta, explicitApuSelection));
                if (result.Status is "DuplicateConfirmationRequired"
                    or "ApuConfirmationRequired"
                    or "SameMatrixConfirmationRequired")
                {
                    var preview = await Task.Run(() => result.Status == "DuplicateConfirmationRequired"
                        ? _controller.PrepareDuplicateConceptReplacement(fila, clavePropuesta)
                        : _controller.PrepareApuKeyConfirmation(fila, clavePropuesta));
                    var accept = await new ConceptReplacementConfirmationWindow(preview)
                        .ShowDialog<bool>(this);
                    if (accept)
                    {
                        result = await Task.Run(() => _controller.ConfirmKeyChange(preview));
                    }
                    else
                    {
                        RefrescarFilasPreservandoEstado();
                        Log("Reemplazo cancelado; no se modificó el presupuesto.");
                        return;
                    }
                }
                if (!RefrescarFilasPreservandoEstado())
                    Log("No se pudo reconciliar la grilla después del cambio de clave; revisa la copia antes de continuar.");
                else if (result.IsCommitted)
                {
                    Log($"Clave guardada: {clavePropuesta}. Datos, matriz y totales recargados desde la copia.");
                }
                else
                {
                    Log($"Clave rechazada/no confirmada ({result.Status}): {result.Message}. No se reintentó; se conservó la selección.");
                }
            }
            catch (Exception ex)
            {
                Log($"Error al resolver/asignar clave: {ex.Message}. No se reintentó.");
                RefrescarFilasPreservandoEstado();
            }
            finally
            {
                _altaConceptoEnCurso = false;
                EstablecerEstado(preparando: false);
            }
        }

        /// <summary>
        /// Un solo clic sobre la celda ya actual entra en edición por diseño del
        /// control (DataGrid: beginEdit cuando CurrentColumnIndex coincide). Se
        /// cancela ese caso para exigir doble clic, F2 o teclear; el doble clic
        /// llega con ClickCount=2 y pasa.
        /// </summary>
        private void OnBeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
        {
            if (_typeReconciliationRequired)
            {
                e.Cancel = true;
                Log("La grilla está bloqueada porque no se pudo confirmar su estado. Cierra y reabre la copia.");
                return;
            }
            if (InternalName(e.Column) == "Tipo"
                && e.Row.DataContext is PocBudgetRow row
                && !row.Concepto.EsAgrupador)
            {
                e.Cancel = true;
                Log("El tipo solo se puede cambiar entre agrupadores; los conceptos no se convierten.");
                return;
            }
            if (e.EditingEventArgs is PointerPressedEventArgs puntero &&
                puntero.ClickCount == 1)
            {
                e.Cancel = true;
                return;
            }

            _editando = true;
        }

        /// <summary>
        /// Teclear sobre la celda actual (sin edición) inicia la edición con el
        /// carácter conservado, como en la versión estable: BeginEdit y el primer
        /// carácter se escribe en el editor.
        /// </summary>
        private void OnGridKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _rowDragPointer is not null)
            {
                CancelarArrastreFila();
                e.Handled = true;
                return;
            }

            if ((e.Key is Key.C or Key.V) && e.KeyModifiers == KeyModifiers.Control)
            {
                // El editor conserva Ctrl+C/Ctrl+V nativos del TextBox.
                if (_editando || GridPresupuesto.GetVisualDescendants().OfType<TextBox>().Any(t => t.IsFocused))
                    return;
                e.Handled = true;
                _ = ProcesarAtajoPortapapelesAsync(e.Key, e.KeyModifiers, editorEnFoco: false);
                return;
            }

            if (e.Key == Key.Tab
                && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift
                && !_editando
                && _controller.IsSessionOpen
                && GridPresupuesto.SelectedIndex >= 0
                && GridPresupuesto.CurrentColumn is { } currentColumn)
            {
                var columns = GridPresupuesto.Columns
                    .Where(column => column.IsVisible && !column.IsReadOnly)
                    .OrderBy(column => column.DisplayIndex)
                    .ToArray();
                var currentIndex = Array.IndexOf(columns, currentColumn);
                var nextIndex = currentIndex + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                if (currentIndex >= 0 && nextIndex >= 0 && nextIndex < columns.Length)
                {
                    GridPresupuesto.CurrentColumn = columns[nextIndex];
                    GridPresupuesto.Focus();
                    e.Handled = true;
                }
                return;
            }

            // No dejar que una tecla de un atajo con Ctrl llegue a la ruta que
            // inicia edición por el primer carácter.
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                return;

            if (_editando || !_controller.IsSessionOpen || GridPresupuesto.CurrentColumn is null)
            {
                return;
            }

            var texto = e.KeySymbol;
            if (string.IsNullOrEmpty(texto) || texto.Length != 1 || char.IsControl(texto[0]))
            {
                return;
            }

            var internalName = InternalName(GridPresupuesto.CurrentColumn);
            if (internalName is not ("Cantidad" or "Descripcion" or "Unidad" or "Clave"))
            {
                return;
            }

            if (GridPresupuesto.SelectedItem is not PocBudgetRow fila)
            {
                return;
            }

            if ((internalName is "Cantidad" or "Unidad") && !fila.EditableCantidad)
            {
                return;
            }

            e.Handled = true;
            if (GridPresupuesto.BeginEdit(e))
            {
                var editor = GridPresupuesto.GetVisualDescendants().OfType<TextBox>().LastOrDefault();
                if (editor is not null)
                {
                    editor.Text = texto;
                    editor.CaretIndex = texto.Length;
                }
            }
        }

        internal async Task<bool> ProcesarAtajoPortapapelesAsync(
            Key key,
            KeyModifiers modifiers,
            bool editorEnFoco)
        {
            if (editorEnFoco || modifiers != KeyModifiers.Control
                || key is not (Key.C or Key.V))
                return false;

            if (GridPresupuesto.CurrentColumn is null || GridPresupuesto.SelectedIndex < 0)
                return true;

            if (key == Key.C)
            {
                var selectedTsv = _cellSelection.CopyTsv();
                if (selectedTsv.Length > 0)
                {
                    if (!_cellSelection.IsSelectionRectangular())
                        Log("Se copió una selección discontinua en TSV con celdas vacías; al pegar, esos huecos pueden borrar valores.");
                    try
                    {
                        await _writeClipboard(selectedTsv);
                    }
                    catch (Exception ex)
                    {
                        Log($"No se pudo copiar la selección: {ex.Message}");
                    }
                    return true;
                }

                if (GridPresupuesto.SelectedItem is not PocBudgetRow selectedRow)
                    return true;
                var visibleValue = selectedRow.GetValue(InternalName(GridPresupuesto.CurrentColumn));
                if (visibleValue is not null)
                {
                    try
                    {
                        await _writeClipboard(visibleValue);
                    }
                    catch (Exception ex)
                    {
                        Log($"No se pudo copiar la celda: {ex.Message}");
                    }
                }
                return true;
            }

            var internalName = InternalName(GridPresupuesto.CurrentColumn);
            var orderedColumns = GridPresupuesto.Columns
                .Where(item => item.IsVisible)
                .OrderBy(item => item.DisplayIndex)
                .Select(InternalName)
                .ToArray();
            var startIndex = Array.IndexOf(orderedColumns, internalName);
            var internalColumns = orderedColumns.Skip(startIndex)
                .Select(name =>
                {
                    var column = GridPresupuesto.Columns.First(item => InternalName(item) == name);
                    return IsEditableInternalName(name) && !column.IsReadOnly ? name : null;
                }).ToArray();
            if (startIndex < 0 || internalColumns.Length == 0 || internalColumns[0] is null)
            {
                Log("El pegado debe comenzar en una columna editable.");
                return true;
            }

            string? text;
            try
            {
                text = await _readClipboard();
            }
            catch (Exception ex)
            {
                Log($"No se pudo leer el portapapeles: {ex.Message}");
                return true;
            }
            if (string.IsNullOrEmpty(text))
            {
                Log("El portapapeles no contiene texto para pegar.");
                return true;
            }

            var width = text.Split('\n').Max(line => line.TrimEnd('\r').Split('\t').Length);
            if (width > internalColumns.Length
                || internalColumns.Take(width).Any(column => column is null))
            {
                Log("Pegado rechazado: el bloque cruza una columna no editable o sale de la grilla. No se modificó nada.");
                return true;
            }

            try
            {
                var columns = internalColumns.Take(width).Select(column => column!).ToArray();
                var result = _controller.PasteEditableBlock(_rows, GridPresupuesto.SelectedIndex, columns[0], text, columnOrder: columns);
                if (result.IsCommitted)
                {
                    if (RefrescarFilasPreservandoEstado())
                        Log($"Pegado de {columns[0]} confirmado en la base y grilla actualizada.");
                    else
                        Log($"Pegado de {columns[0]} confirmado en la base, pero no se pudo actualizar la grilla. "
                            + "Los datos permanecen guardados; vuelve a cargar la vista.");
                }
                else
                {
                    Log($"Pegado rechazado ({result.Status}): {result.Message}");
                }
            }
            catch (Exception ex)
            {
                Log($"No se pudo confirmar el pegado: {ex.Message}");
            }
            return true;
        }

        private string InternalName(DataGridColumn column)
            => _columnInternalNames.TryGetValue(column, out var name)
                ? name
                : column.SortMemberPath ?? string.Empty;

        private static string BindingPathForColumn(string internalName)
            => internalName switch
            {
                "Tipo" => nameof(PocBudgetRow.Tipo),
                "Clave" => nameof(PocBudgetRow.Clave),
                "Descripcion" => nameof(PocBudgetRow.Descripcion),
                "Unidad" => nameof(PocBudgetRow.Unidad),
                "Cantidad" => nameof(PocBudgetRow.Cantidad),
                "PrecioUnitario" => nameof(PocBudgetRow.PrecioUnitario),
                "Importe" => nameof(PocBudgetRow.Importe),
                _ => $"[{internalName}]"
            };

        private static bool IsEditableInternalName(string name)
            => name is "Descripcion" or "Unidad" or "Cantidad";

        private async Task<string?> LeerPortapapelesAsync()
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            return clipboard is null ? null : await clipboard.GetTextAsync();
        }

        private Task EscribirPortapapelesAsync(string text)
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            return clipboard is null ? Task.CompletedTask : clipboard.SetTextAsync(text);
        }

        private void AplicarEdicionCantidad(PocBudgetRow fila, decimal cantidad, string textoOriginal)
        {
            try
            {
                var result = _controller.EditQuantity(fila, cantidad);
                Log(result.IsCommitted
                    ? $"Cantidad confirmada en {fila.Clave}: {textoOriginal} → {cantidad} (recalculada por el motor único)."
                    : $"Cantidad no confirmada en {fila.Clave} ({result.Status}): {result.Message}");
            }
            catch (Exception ex)
            {
                Log($"Error al confirmar la cantidad de {fila.Clave}: {ex.Message}");
            }
            finally
            {
                RefrescarFilasPreservandoEstado();
            }
        }

        private void AplicarEdicionTexto(PocBudgetRow fila, BudgetTextEditField campo, string texto, string etiqueta)
        {
            try
            {
                var result = _controller.EditCampoTexto(fila, campo, texto);
                Log(result.IsCommitted
                    ? $"{etiqueta} confirmada en {fila.Clave}."
                    : $"{etiqueta} no confirmada en {fila.Clave} ({result.Status}): {result.Message}");
            }
            catch (Exception ex)
            {
                Log($"Error al confirmar {etiqueta.ToLowerInvariant()} de {fila.Clave}: {ex.Message}");
            }
            finally
            {
                RefrescarFilasPreservandoEstado();
            }
        }
    }
}
