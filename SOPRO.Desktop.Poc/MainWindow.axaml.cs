using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Sopro.DesktopPoc
{
    public partial class MainWindow : Window
    {
        private const int ColumnIndexDescripcion = 1;
        private const int ColumnIndexCantidad = 4;

        private readonly PocProjectController _controller = new();
        private readonly ObservableCollection<string> _log = [];
        private readonly ObservableCollection<PocBudgetRow> _rows = [];

        public MainWindow()
        {
            InitializeComponent();
            ListLog.ItemsSource = _log;
            GridPresupuesto.ItemsSource = _rows;
            GridPresupuesto.CellEditEnding += OnCellEditEnding;

            BtnElegirOrigen.Click += OnElegirOrigen;
            BtnPreparar.Click += OnPrepararCopia;
            BtnCerrar.Click += OnCerrarSesion;
            BtnReabrir.Click += OnReabrirCopia;
            BtnVerificarBloqueo.Click += OnVerificarBloqueo;

            MostrarFixturePorDefecto();
            Log("Prototipo listo. Elige un proyecto de prueba y prepara la copia.");
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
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

            try
            {
                var snapshot = await Task.Run(() => _controller.PrepareCopyAndOpen(sourcePath, copyName));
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

        private void MostrarSnapshot(PocSessionSnapshot snapshot)
        {
            TxtCopia.Text = snapshot.CopyPath;
            PanelInfo.IsVisible = true;
            TxtInfoProyecto.Text = $"Proyecto: {snapshot.ProjectName} — Ubicación: {snapshot.ProjectLocation} "
                + $"— Inicio: {snapshot.ProjectStartDate} — IVA: {snapshot.ProjectIva}";
            TxtInfoGrilla.Text = $"Grilla cargada con BudgetLoadService: {snapshot.RowCount} filas "
                + $"({snapshot.EditableRowCount} con matriz editable).";
        }

        private void RefrescarFilas()
        {
            try
            {
                var filas = _controller.LoadRows();
                _rows.Clear();
                foreach (var fila in filas)
                {
                    _rows.Add(fila);
                }
            }
            catch (Exception ex)
            {
                Log($"No se pudo recargar la grilla: {ex.Message}");
            }
        }

        private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
        {
            if (e.EditAction == DataGridEditAction.Cancel || e.Row.DataContext is not PocBudgetRow fila)
            {
                return;
            }

            var columnIndex = GridPresupuesto.Columns.IndexOf(e.Column);
            if (e.EditingElement is not TextBox editor)
            {
                return;
            }

            if (columnIndex == ColumnIndexCantidad)
            {
                if (!fila.EditableCantidad)
                {
                    Log($"La fila {fila.Clave} es agrupador o no tiene matriz; la cantidad no es editable.");
                    Dispatcher.UIThread.Post(RefrescarFilas);
                    return;
                }

                if (!PocProjectController.TryParseCantidad(editor.Text, out var cantidad))
                {
                    Log($"Cantidad rechazada en {fila.Clave}: \"{editor.Text}\". Solo se aceptan el "
                        + "separador decimal y el signo de la cultura actual, sin separadores de grupo "
                        + "ni exponente (fallo cerrado: no se escribió nada).");
                    Dispatcher.UIThread.Post(RefrescarFilas);
                    return;
                }

                var textoPropuesto = editor.Text.Trim();
                Dispatcher.UIThread.Post(() => AplicarEdicionCantidad(fila, cantidad, textoPropuesto));
            }
            else if (columnIndex == ColumnIndexDescripcion)
            {
                Dispatcher.UIThread.Post(() => AplicarEdicionDescripcion(fila, editor.Text));
            }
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
                RefrescarFilas();
            }
        }

        private void AplicarEdicionDescripcion(PocBudgetRow fila, string texto)
        {
            try
            {
                var result = _controller.EditDescription(fila, texto);
                Log(result.IsCommitted
                    ? $"Descripción confirmada en {fila.Clave}."
                    : $"Descripción no confirmada en {fila.Clave} ({result.Status}): {result.Message}");
            }
            catch (Exception ex)
            {
                Log($"Error al confirmar la descripción de {fila.Clave}: {ex.Message}");
            }
            finally
            {
                RefrescarFilas();
            }
        }
    }
}
