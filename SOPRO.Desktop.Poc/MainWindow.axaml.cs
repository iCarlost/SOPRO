using System.Collections.ObjectModel;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SOPRO.Application.Models.Presupuesto;

namespace Sopro.DesktopPoc
{
    public partial class MainWindow : Window
    {
        private const string HeaderDescripcion = "Descripción";
        private const string HeaderCantidad = "Cantidad";
        private const string HeaderUnidad = "Unidad";
        private const string HeaderClave = "Clave";

        private readonly PocProjectController _controller = new();
        private readonly ObservableCollection<string> _log = [];
        private readonly ObservableCollection<PocBudgetRow> _rows = [];
        private readonly Func<Task<string?>> _readClipboard;
        private readonly Func<string, Task> _writeClipboard;
        private readonly CellSelectionBehavior _cellSelection;
        private bool _editando;
        private bool _altaConceptoEnCurso;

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
            _cellSelection = new CellSelectionBehavior(
                GridPresupuesto,
                row => ((PocBudgetRow)row).ConceptId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                (row, column) => GetVisibleCellValue((PocBudgetRow)row, column));
            GridPresupuesto.CellEditEnding += OnCellEditEnding;
            GridPresupuesto.BeginningEdit += OnBeginningEdit;
            GridPresupuesto.AddHandler(
                InputElement.KeyDownEvent,
                OnGridKeyDown,
                RoutingStrategies.Tunnel);

            BtnElegirOrigen.Click += OnElegirOrigen;
            BtnPreparar.Click += OnPrepararCopia;
            BtnCerrar.Click += OnCerrarSesion;
            BtnReabrir.Click += OnReabrirCopia;
            BtnVerificarBloqueo.Click += OnVerificarBloqueo;
            BtnAgregarConcepto.Click += OnAgregarConcepto;
            BtnElegirApu.Click += OnElegirApu;
            BtnConsultarApu.Click += OnConsultarApu;

            MostrarFixturePorDefecto();
            EstablecerEstado(preparando: false);
            Log("Prototipo listo. Elige un proyecto de prueba y prepara la copia.");
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            if (DebeCancelarCierre(_altaConceptoEnCurso))
            {
                e.Cancel = true;
                Log("No se puede cerrar la ventana mientras se agrega un concepto. Espera a que termine la operación.");
                return;
            }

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
            BtnCerrar.IsEnabled = !preparando && _controller.IsSessionOpen;
            BtnReabrir.IsEnabled = !preparando && !_controller.IsSessionOpen && _controller.CopyPath is not null;
            BtnVerificarBloqueo.IsEnabled = !preparando && _controller.IsSessionOpen;
            BtnAgregarConcepto.IsEnabled = !preparando && _controller.IsSessionOpen;
            BtnElegirApu.IsEnabled = !preparando && _controller.IsSessionOpen;
            BtnConsultarApu.IsEnabled = !preparando && _controller.IsSessionOpen;
            // Sin sesión abierta la grilla no admite edición: nada que guardar.
            GridPresupuesto.IsEnabled = !preparando && _controller.IsSessionOpen;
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
                Log($"Copia publicada en el workspace: {snapshot.CopyPath}");
                Log($"Proyecto abierto con el ciclo de vida existente: \"{snapshot.ProjectName}\" "
                    + $"(esquema soportado {snapshot.SchemaVersion}, IVA {snapshot.ProjectIva})");
                MostrarSnapshot(snapshot);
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
            try
            {
                _controller.CloseSession();
                Log("Sesión cerrada: contexto y candado liberados.");
                PanelInfo.IsVisible = false;
                _rows.Clear();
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
            EstablecerEstado(preparando: true);
            try
            {
                var snapshot = await Task.Run(() => _controller.ReopenCopy());
                Log($"Copia reabierta: \"{snapshot.ProjectName}\".");
                MostrarSnapshot(snapshot);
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
                AplicarAsignacionClave(destination, selected.Clave);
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
            try
            {
                var filas = _controller.LoadRows();
                _rows.Clear();
                foreach (var fila in filas)
                {
                    _rows.Add(fila);
                }
                _cellSelection.Reconcile();
                return true;
            }
            catch (Exception ex)
            {
                Log($"No se pudo recargar la grilla: {ex.Message}");
                return false;
            }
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
                    _rows.Move(indiceActual, i);
                }
                else
                {
                    _rows.Insert(i, objetivo);
                }
            }

            _cellSelection.Reconcile();
            if (filaSeleccionada is not null)
            {
                var indice = _rows.IndexOf(_rows.FirstOrDefault(r => r.ConceptId == filaSeleccionada.ConceptId));
                if (indice >= 0 && indice != indiceSeleccionado)
                {
                    GridPresupuesto.SelectedIndex = indice;
                }
            }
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
            var header = (e.Column.Header as string)?.Trim();
            if (e.EditingElement is not TextBox editor)
            {
                return;
            }

            if (header == HeaderCantidad)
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
                Dispatcher.UIThread.Post(() => AplicarEdicionCantidad(fila, cantidad, textoCantidad), DispatcherPriority.Background);
            }
            else if (header == HeaderUnidad)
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
                Dispatcher.UIThread.Post(() => AplicarEdicionTexto(fila, BudgetTextEditField.Unidad, textoUnidad, "Unidad"), DispatcherPriority.Background);
            }
            else if (header == HeaderDescripcion)
            {
                if (!PocProjectController.TextoPropuestoValido(editor.Text))
                {
                    Log($"Descripción rechazada en {fila.Clave}: vacía o solo espacios (fallo cerrado: "
                        + "no se guardó nada). Para dejarla en blanco usa la versión estable de escritorio.");
                    Dispatcher.UIThread.Post(() => RefrescarFilasPreservandoEstado(), DispatcherPriority.Background);
                    return;
                }

                var textoDescripcion = editor.Text;
                Dispatcher.UIThread.Post(() => AplicarEdicionTexto(fila, BudgetTextEditField.Descripcion, textoDescripcion, "Descripción"), DispatcherPriority.Background);
            }
            else if (header == HeaderClave)
            {
                var clavePropuesta = editor.Text.Trim();
                Dispatcher.UIThread.Post(() => AplicarAsignacionClave(fila, clavePropuesta), DispatcherPriority.Background);
            }
        }

        private async void AplicarAsignacionClave(PocBudgetRow fila, string clavePropuesta)
        {
            _altaConceptoEnCurso = true;
            EstablecerEstado(preparando: true);
            var cantidadFueInicializada = fila.Concepto.Cantidad <= 0m;
            try
            {
                var result = await Task.Run(() => _controller.AssignApuByKey(fila, clavePropuesta));
                if (!RefrescarFilasPreservandoEstado())
                    Log("No se pudo reconciliar la grilla después del cambio de clave; revisa la copia antes de continuar.");
                else if (result.IsCommitted)
                {
                    Log($"Clave APU asignada: {clavePropuesta}. Datos y costos se cargaron desde la matriz; "
                        + (cantidadFueInicializada ? "cantidad inicializada en 1." : "cantidad previa conservada.")
                        + " Totales recalculados.");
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

            var header = (GridPresupuesto.CurrentColumn.Header as string)?.Trim();
            if (header is not (HeaderCantidad or HeaderDescripcion or HeaderUnidad or HeaderClave))
            {
                return;
            }

            if (GridPresupuesto.SelectedItem is not PocBudgetRow fila)
            {
                return;
            }

            if ((header is HeaderCantidad or HeaderUnidad) && !fila.EditableCantidad)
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
                var visibleValue = GetVisibleCellValue(
                    selectedRow,
                    (GridPresupuesto.CurrentColumn.Header as string)?.Trim());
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

            var header = (GridPresupuesto.CurrentColumn.Header as string)?.Trim();
            var orderedColumns = GridPresupuesto.Columns
                .OrderBy(item => item.DisplayIndex)
                .Select(item => (item.Header?.ToString() ?? string.Empty).Trim())
                .ToArray();
            var startIndex = Array.IndexOf(orderedColumns, header);
            var internalColumns = orderedColumns.Skip(startIndex).Select(InternalColumnName).ToArray();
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
                Log(result.IsCommitted
                    ? $"Pegado de {columns[0]} confirmado de forma atómica."
                    : $"Pegado rechazado ({result.Status}): {result.Message}");
                if (result.IsCommitted)
                    RefrescarFilasPreservandoEstado();
            }
            catch (Exception ex)
            {
                Log($"No se pudo confirmar el pegado: {ex.Message}");
            }
            return true;
        }

        private static string? GetVisibleCellValue(PocBudgetRow row, string? header)
            => header switch
            {
                "Clave" => row.Clave,
                HeaderDescripcion => row.Descripcion,
                HeaderUnidad => row.Unidad,
                "Tipo" => row.Tipo,
                HeaderCantidad => row.Cantidad,
                "P.U." => row.PrecioUnitario,
                "Importe" => row.Importe,
                _ => null
            };

        private static string? InternalColumnName(string header) => header switch
        {
            HeaderDescripcion => "Descripcion",
            HeaderUnidad => "Unidad",
            HeaderCantidad => "Cantidad",
            _ => null
        };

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
