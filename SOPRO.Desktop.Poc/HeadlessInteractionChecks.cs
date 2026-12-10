using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Globalization;
using SOPRO.Application.Services;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Core.Entities;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Comprobación de interacción a nivel de framework (Avalonia.Headless):
    /// crea la ventana real de la PoC, abre la sesión con el flujo de la UI sobre
    /// un workspace temporal y conduce la selección/navegación con el pipeline de
    /// entrada de Avalonia. No es una prueba de la GUI del sistema operativo ni
    /// sustituye la verificación manual.
    /// </summary>
    public static class HeadlessInteractionChecks
    {
        public static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var workspace = GetOption(args, "--workspace");
            workspace ??= Path.Combine(Path.GetTempPath(), "opencode", $"poc-hl-{DateTime.Now:yyyyMMdd-HHmmss}");
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);
            Console.WriteLine($"Workspace temporal: {workspace}");

            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .SetupWithoutStarting();

            var passed = true;
            var controller = new PocProjectController(new ProjectWorkspaceService(
                workspace,
                Path.Combine(workspace, "DatosLocales")));
            var clipboardText = string.Empty;
            var clipboardReads = 0;
            Task<string?> LeerPortapapeles()
            {
                clipboardReads++;
                return Task.FromResult<string?>(clipboardText);
            }
            Task EscribirPortapapeles(string text)
            {
                clipboardText = text;
                return Task.CompletedTask;
            }

            var window = new MainWindow(controller, LeerPortapapeles, EscribirPortapapeles);
            window.Show();
            window.Activate();
            Dispatcher.UIThread.RunJobs();

            Check(ref passed, "1. Ventana headless creada y grilla deshabilitada sin sesión", () =>
            {
                var denied = false;
                try
                {
                    _ = controller.LoadApuDetails();
                }
                catch (InvalidOperationException)
                {
                    denied = true;
                }
                return !window.GridPresupuesto.IsEnabled && denied
                    ? "Grilla deshabilitada y consulta APU rechazada sin sesión"
                    : $"FALLO: grilla habilitada={window.GridPresupuesto.IsEnabled}, consulta bloqueada={denied}";
            });

            Step(ref passed, "2. Preparar copia y abrir mediante el flujo de la UI", () =>
            {
                // El fixture rastreado nunca se duplica en sitio (el diseño vigente
                // de duplicación toma el candado del origen): se copia al workspace
                // temporal y la UI usa esa copia como origen.
                var origenTrabajo = Path.Combine(workspace, "origen-trabajo", "proyecto-sintetico-vial-demo.db");
                Directory.CreateDirectory(Path.GetDirectoryName(origenTrabajo)!);
                File.Copy(PocProjectController.FindDefaultFixturePath(), origenTrabajo, overwrite: true);
                PrepararColumnasPersonalizadasDePrueba(origenTrabajo);
                window.TxtOrigen.Text = origenTrabajo;
                window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(
                        () => controller.IsSessionOpen
                            && FilasVisibles(window) > 0
                            && window.GridPresupuesto.IsEnabled,
                        20_000))
                {
                    return "FALLO: la sesión no abrió con filas visibles y grilla habilitada en 20 s "
                    + $"(sesión={controller.IsSessionOpen}, filas={FilasVisibles(window)}, "
                    + $"grilla={window.GridPresupuesto.IsEnabled})";
                }

                return $"Sesión abierta, {FilasVisibles(window)} filas visibles y grilla habilitada";
            });

            Step(ref passed, "2b. Selección independiente de filas/celdas por entrada headless", () =>
            {
                var rows = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ToArray();
                if (rows.Length < 2)
                    return "FALLO: no hay filas para comprobar selección.";

                var firstPoint = PointForCell(window, rows[0], "Fila");
                window.MouseDown(firstPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(firstPoint, MouseButton.Left, RawInputModifiers.None);
                var secondPoint = PointForCell(window, rows[1], "Fila");
                window.MouseDown(secondPoint, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseUp(secondPoint, MouseButton.Left, RawInputModifiers.Shift);
                Dispatcher.UIThread.RunJobs();
                var selectedRows = window.FilasSeleccionadas.ToHashSet();
                if (!selectedRows.SetEquals([rows[0].ConceptId, rows[1].ConceptId]))
                    return $"FALLO: Shift en la columna Fila seleccionó {selectedRows.Count} filas.";

                var rowSelectionBeforeCellClick = selectedRows.ToHashSet();
                var cellPoint = PointForCell(window, rows[0], "Descripción");
                window.MouseDown(cellPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(cellPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                var rowSelectionPreserved = window.FilasSeleccionadas.ToHashSet().SetEquals(rowSelectionBeforeCellClick);
                var cellCopy = window.CopiarSeleccionDeCeldasParaPrueba();
                var cellSelectionPreserved = cellCopy == rows[0].Descripcion;
                return rowSelectionPreserved && cellSelectionPreserved
                    ? "Clic/Shift en columna Fila seleccionó filas completas; clic en celda conservó filas y TSV de celdas excluyó la columna de selección."
                    : $"FALLO: filas preservadas={rowSelectionPreserved}, TSV de celda independiente={cellSelectionPreserved}, TSV='{cellCopy}'.";
            });

            Step(ref passed, "2a. Navegación de teclado headless del DataGrid", () =>
            {
                var grid = window.GridPresupuesto;
                var originalIndex = grid.SelectedIndex;
                var originalColumn = grid.CurrentColumn;
                try
                {
                    grid.SelectedIndex = 0;
                    var visibleColumns = grid.Columns.Where(IsBudgetColumn)
                        .OrderBy(column => column.DisplayIndex).ToArray();
                    grid.CurrentColumn = visibleColumns[0];
                    var nextVisibleColumn = visibleColumns.Skip(1).FirstOrDefault();
                    grid.Focus();
                    window.KeyPress(Key.Right, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    var rightMoved = nextVisibleColumn is null || grid.CurrentColumn == nextVisibleColumn;

                    window.KeyPress(Key.Down, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    var downMoved = grid.SelectedIndex == 1;
                    var editableColumns = visibleColumns.Where(column => !column.IsReadOnly).ToArray();
                    if (editableColumns.Length > 1)
                        grid.CurrentColumn = editableColumns[0];
                    window.KeyPress(Key.Tab, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    var tabMoved = editableColumns.Length < 2 || grid.CurrentColumn == editableColumns[1];
                    window.KeyPress(Key.Tab, RawInputModifiers.Shift);
                    Dispatcher.UIThread.RunJobs();
                    var shiftTabMoved = editableColumns.Length < 2 || grid.CurrentColumn == editableColumns[0];

                    // Enter/Escape are delivered through Avalonia's headless input
                    // pipeline. Inline editor behavior is not asserted: Avalonia
                    // 11.3 headless cannot reliably create its editing control.
                    window.KeyPress(Key.Enter, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                    window.KeyPress(Key.Escape, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();

                    return rightMoved && downMoved && tabMoved && shiftTabMoved
                        ? "Flechas Derecha/Abajo y Tab/Mayús+Tab movieron celda/fila; Enter y Esc enviados (edición inline fuera de alcance)"
                        : $"FALLO: Derecha movió={rightMoved}, Abajo movió={downMoved}, "
                          + $"Tab movió={tabMoved}, Mayús+Tab movió={shiftTabMoved} "
                          + $"(fila={grid.SelectedIndex}, columna={grid.CurrentColumn?.DisplayIndex})";
                }
                finally
                {
                    grid.SelectedIndex = originalIndex;
                    if (originalColumn is not null)
                        grid.CurrentColumn = originalColumn;
                    Dispatcher.UIThread.RunJobs();
                }
            });

            Step(ref passed, "2b. Consulta APU: tipos e importes guardados, solo lectura", () =>
            {
                var copyPath = controller.CopyPath
                    ?? throw new InvalidOperationException("No hay copia abierta para consultar.");
                var fixturePath = PocProjectController.FindDefaultFixturePath();
                var beforeHash = PocProjectController.HashFileSha256(fixturePath);
                var capturedSession = controller.Session
                    ?? throw new InvalidOperationException("La sesión se cerró antes de consultar.");
                var details = controller.LoadApuDetails(capturedSession);
                controller.CloseSession();
                controller.ReopenCopy();
                var staleSessionRejected = false;
                try
                {
                    _ = controller.LoadApuDetails(capturedSession);
                }
                catch (InvalidOperationException)
                {
                    staleSessionRejected = true;
                }
                var afterHash = PocProjectController.HashFileSha256(fixturePath);
                using var context = new ProjectDbContextFactory().CreateReadOnly(copyPath);
                var stored = context.Matrices.AsNoTracking()
                    .Where(matrix => matrix.ProyectoId == controller.Session!.Project.Id
                        && matrix.Tipo == TipoMatriz.APU)
                    .OrderBy(matrix => matrix.Clave)
                    .Select(matrix => new
                    {
                        matrix.Id,
                        matrix.CostoDirecto,
                        Amounts = matrix.Componentes.OrderBy(component => component.Orden)
                            .Select(component => component.Importe).ToList()
                    })
                    .ToList();
                var matchesStored = details.Count == stored.Count
                    && details.All(detail =>
                    {
                        var source = stored.SingleOrDefault(matrix => matrix.Id == detail.MatrixId);
                        return source is not null
                            && detail.CostoDirecto == source.CostoDirecto
                            && detail.Componentes.Select(component => component.Importe)
                                .SequenceEqual(source.Amounts);
                    });
                var types = details.SelectMany(detail => detail.Componentes)
                    .Select(component => component.Tipo).Distinct().OrderBy(type => type).ToArray();
                var unchanged = string.Equals(beforeHash, afterHash, StringComparison.Ordinal);
                return unchanged && matchesStored && details.Count > 0 && staleSessionRejected
                    ? $"{details.Count} APU, {details.Sum(detail => detail.Componentes.Count)} componentes "
                      + $"({string.Join(", ", types)}); costos directos e importes coinciden con SQLite "
                      + "hash del fixture intacto y una sesión reabierta rechazó la identidad anterior"
                    : $"FALLO: sin cambios={unchanged}, valores almacenados coinciden={matchesStored}, "
                      + $"sesión antigua rechazada={staleSessionRejected}, APU={details.Count}, "
                      + $"componentes={details.Sum(detail => detail.Componentes.Count)}";
            });

            Step(ref passed, "2c. Orden inicial de columnas", () =>
            {
                var definitions = controller.LoadColumnDefinitions()
                    .Where(definition => !definition.IsFillColumn).ToArray();
                string[] expected = definitions
                    .Where(definition => definition.IsVisible && !definition.IsFillColumn)
                    .Select(definition => definition.SourceColumn?.NombreInterno ?? definition.NombreInterno)
                    .ToArray();
                string[] actual = window.ColumnasVisibles.ToArray();
                var actualAll = window.GridPresupuesto.Columns
                    .Where(column => !IsRowSelectorColumn(column))
                    .OrderBy(column => column.DisplayIndex)
                    .Select(column => column.SortMemberPath ?? string.Empty)
                    .ToArray();
                var expectedAll = definitions
                    .Select(IdentityForDefinition)
                    .ToArray();
                var hiddenExpected = definitions
                    .Where(definition => !definition.IsVisible)
                    .Select(definition => definition.SourceColumn?.NombreInterno ?? definition.NombreInterno)
                    .ToHashSet(StringComparer.Ordinal);
                var hiddenPreserved = hiddenExpected.All(name => definitions
                    .Where(definition => !definition.IsVisible)
                    .Any(definition => (definition.SourceColumn?.NombreInterno ?? definition.NombreInterno) == name
                        && actualAll.Contains(IdentityForDefinition(definition), StringComparer.Ordinal)));
                var customVisible = definitions.Any(definition =>
                    definition.SourceColumn?.NombreInterno == "PocCustomVisible" && definition.IsVisible);
                var customHidden = definitions.Any(definition =>
                    definition.SourceColumn?.NombreInterno == "PocCustomHidden" && !definition.IsVisible);
                return actual.SequenceEqual(expected)
                    && actualAll.SequenceEqual(expectedAll)
                    && hiddenPreserved
                    && customVisible && customHidden
                    ? $"Orden canónico y {hiddenExpected.Count} columnas ocultas preservados; "
                      + "custom visible/hidden intercaladas; "
                      + $"{actual.Length} visibles"
                    : $"FALLO: total={string.Join(" → ", actualAll)}; visibles={string.Join(" → ", actual)}";
            });

            Step(ref passed, "2d. Reordenamiento visible: copia, pegado, barreras y límites", () =>
            {
                Dispatcher.UIThread.RunJobs();
                var grid = window.GridPresupuesto;
                var rows = grid.ItemsSource!.Cast<PocBudgetRow>().ToArray();
                var originalOrder = grid.Columns.Where(column => !IsRowSelectorColumn(column))
                    .OrderBy(column => column.DisplayIndex)
                    .Select(column => column.Header?.ToString() ?? string.Empty).ToArray();
                void SetOrder(params string[] headers)
                {
                    for (var i = 0; i < headers.Length; i++)
                        Column(window, headers[i]).DisplayIndex = i;
                    Dispatcher.UIThread.RunJobs();
                }
                void Click(PocBudgetRow row, string header, RawInputModifiers modifiers)
                {
                    var point = PointForCell(window, row, header);
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                }
                try
                {
                    SetOrder("Unidad", "Descripción", "Tipo", "Clave", "Cantidad", "P.U.", "Importe");
                    Click(rows[0], "Unidad", RawInputModifiers.None);
                    Click(rows[1], "Descripción", RawInputModifiers.Shift);
                    grid.Focus();
                    window.KeyPress(Key.C, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var expectedCopy = $"{rows[0].Unidad}\t{rows[0].Descripcion}\n{rows[1].Unidad}\t{rows[1].Descripcion}";
                    if (clipboardText != expectedCopy)
                        return $"FALLO: Ctrl+C no siguió DisplayIndex; esperado \"{expectedCopy}\", recibido \"{clipboardText}\"";

                    SetOrder("Descripción", "Unidad", "Cantidad", "Tipo", "Clave", "P.U.", "Importe");
                    var start = Enumerable.Range(0, rows.Length - 1)
                        .FirstOrDefault(i => rows[i].EditableCantidad && rows[i + 1].EditableCantidad, -1);
                    if (start < 0)
                        return "FALLO: no hay dos conceptos editables contiguos para el pegado";
                    grid.SelectedIndex = start;
                    grid.CurrentColumn = Column(window, "Descripción");
                    clipboardText = "Reordenada A\tm\nReordenada B\tkg";
                    grid.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var after = controller.LoadRows();
                    if (after[start].Descripcion != "Reordenada A" || after[start].Unidad != "m"
                        || after[start + 1].Descripcion != "Reordenada B" || after[start + 1].Unidad != "kg")
                        return "FALLO: Ctrl+V no asignó Descripción/Unidad conforme al orden visible";
                    if (grid.SelectedIndex != start || grid.CurrentColumn?.Header?.ToString() != "Descripción")
                        return "FALLO: el pegado reordenado alteró fila o columna actual";

                    SetOrder("Descripción", "Tipo", "Unidad", "Cantidad", "Clave", "P.U.", "Importe");
                    grid.SelectedIndex = start;
                    grid.CurrentColumn = Column(window, "Descripción");
                    var beforeCrossing = controller.LoadRows()
                        .Select(row => (row.Descripcion, row.Unidad, row.Concepto.Cantidad)).ToArray();
                    clipboardText = "No escribir\tm\nTampoco\tkg";
                    grid.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var afterCrossing = controller.LoadRows()
                        .Select(row => (row.Descripcion, row.Unidad, row.Concepto.Cantidad)).ToArray();
                    if (!beforeCrossing.SequenceEqual(afterCrossing))
                        return "FALLO: bloque que cruzó Tipo modificó datos";
                    if (grid.SelectedIndex != start || grid.CurrentColumn?.Header?.ToString() != "Descripción")
                        return "FALLO: el rechazo por columna no editable alteró la selección";

                    SetOrder("Tipo", "Clave", "Descripción", "Unidad", "Cantidad", "P.U.", "Importe");
                    var beforeEdge = controller.LoadRows().Select(row => row.Descripcion).ToArray();
                    grid.SelectedIndex = rows.Length - 1;
                    grid.CurrentColumn = Column(window, "Descripción");
                    clipboardText = "límite\nfuera";
                    grid.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    if (!beforeEdge.SequenceEqual(controller.LoadRows().Select(row => row.Descripcion)))
                        return "FALLO: pegado fuera del límite de filas escribió parcialmente";
                    return "DisplayIndex reordenado; TSV visual correcto, asignación preservada, barrera Tipo y límite de filas rechazados sin cambios";
                }
                finally
                {
                    SetOrder(originalOrder);
                }
            });

            Step(ref passed, "2e. Copia/pegado TSV agrupado en es-MX y es-ES, cálculo y atomicidad", () =>
            {
                var grid = window.GridPresupuesto;
                var cultureBefore = Thread.CurrentThread.CurrentCulture;
                var uiCultureBefore = Thread.CurrentThread.CurrentUICulture;
                try
                {
                    var loaded = controller.LoadRows();
                    var start = Enumerable.Range(0, loaded.Count - 1)
                        .FirstOrDefault(i => loaded[i].EditableCantidad && loaded[i + 1].EditableCantidad, -1);
                    if (start < 0)
                        return "FALLO: no hay dos filas editables contiguas para el lote";
                    grid.SelectedIndex = start;
                    grid.CurrentColumn = Column(window, "Descripción");

                    foreach (var cultureName in new[] { "es-MX", "es-ES" })
                    {
                        var culture = CultureInfo.GetCultureInfo(cultureName);
                        Thread.CurrentThread.CurrentCulture = culture;
                        Thread.CurrentThread.CurrentUICulture = culture;
                        var expectedQuantity = cultureName == "es-MX" ? "1,234.5" : "1.234,5";
                        var expectedCopiedQuantity = cultureName == "es-MX" ? "1,234.5000" : "1.234,5000";
                        clipboardText = $"Prueba {cultureName}\tm\t{expectedQuantity}";
                        grid.Focus();
                        window.KeyPress(Key.V, RawInputModifiers.Control);
                        Dispatcher.UIThread.RunJobs();
                        var seeded = controller.LoadRows();
                        if (seeded[start].Concepto.Cantidad != 1234.5m)
                            return $"FALLO: {cultureName} no interpretó {expectedQuantity} como 1234.5";

                        window.RefrescarFilasPreservandoEstado();
                        grid.SelectedIndex = start;
                        ClickCell(window, start, "Descripción", RawInputModifiers.None);
                        ClickCell(window, start, "Cantidad", RawInputModifiers.Shift);
                        grid.Focus();
                        window.KeyPress(Key.C, RawInputModifiers.Control);
                        Dispatcher.UIThread.RunJobs();
                        var copied = clipboardText;
                        var copiedCells = copied.Split('\t');
                        if (copiedCells.Length != 3 || copiedCells[2] != expectedCopiedQuantity
                            || copiedCells[0] != $"Prueba {cultureName}" || copiedCells[1] != "m")
                            return $"FALLO: copia TSV {cultureName} no conservó agrupadores/orden; recibido \"{copied}\"";

                        grid.SelectedIndex = start;
                        grid.CurrentColumn = Column(window, "Descripción");
                        grid.Focus();
                        window.KeyPress(Key.V, RawInputModifiers.Control);
                        Dispatcher.UIThread.RunJobs();
                        var pasted = controller.LoadRows();
                        if (pasted[start].Descripcion != $"Prueba {cultureName}"
                            || pasted[start].Unidad != "m" || pasted[start].Concepto.Cantidad != 1234.5m)
                            return $"FALLO: pegado copiado {cultureName} no persistió las tres celdas";
                        if (pasted[start].Concepto.CostoDirectoTotal <= 0m
                            || pasted[start].Importe != seeded[start].Importe)
                            return $"FALLO: {cultureName} no conservó importe/totales recalculados";

                        var beforeInvalid = pasted.Select(row =>
                            (row.Descripcion, row.Unidad, row.Concepto.Cantidad,
                                row.Concepto.CostoDirectoTotal, row.Importe)).ToArray();
                        clipboardText = $"Cambio parcial\tm\t2\nNo válido\tkg\t{expectedQuantity}x";
                        grid.SelectedIndex = start;
                        grid.CurrentColumn = Column(window, "Descripción");
                        grid.Focus();
                        window.KeyPress(Key.V, RawInputModifiers.Control);
                        Dispatcher.UIThread.RunJobs();
                        var afterInvalid = controller.LoadRows().Select(row =>
                            (row.Descripcion, row.Unidad, row.Concepto.Cantidad,
                                row.Concepto.CostoDirectoTotal, row.Importe)).ToArray();
                        if (!beforeInvalid.SequenceEqual(afterInvalid))
                            return $"FALLO: lote inválido {cultureName} dejó cambios parciales";
                    }

                    return "es-MX/es-ES: TSV copiado con agrupadores, pegado persistido con recálculo y lote inválido atómico";
                }
                finally
                {
                    Thread.CurrentThread.CurrentCulture = cultureBefore;
                    Thread.CurrentThread.CurrentUICulture = uiCultureBefore;
                    window.RefrescarFilasPreservandoEstado();
                }

                static void ClickCell(MainWindow target, int rowIndex, string header, RawInputModifiers modifiers)
                {
                    var row = target.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ElementAt(rowIndex);
                    var point = PointForCell(target, row, header);
                    target.MouseDown(point, MouseButton.Left, modifiers);
                    target.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                }
            });

            Step(ref passed, "2f. Conflicto de configuración no sobrescribe orden", () =>
            {
                var factory = new ProjectDbContextFactory();
                var path = controller.CopyPath ?? throw new InvalidOperationException("No hay copia abierta.");
                var before = controller.LoadColumnConfiguration();
                var custom = before.Single(column => column.NombreInterno == "PocCustomVisible");
                var width = custom.AnchoColumna + 17;
                var widthResult = BudgetColumnConfigurationService.UpdateWidth(
                    factory, path, controller.Session!.Project.Id, custom.Id, width);
                if (!widthResult.IsCommitted)
                    return $"FALLO: no se pudo preparar conflicto obsoleto ({widthResult.Status})";

                var column = window.GridPresupuesto.Columns.Single(item =>
                    item.SortMemberPath == "column-id:" + custom.Id.ToString(CultureInfo.InvariantCulture));
                var lastVisibleIndex = window.GridPresupuesto.Columns
                    .Where(item => item.IsVisible && !IsRowSelectorColumn(item)).Max(item => item.DisplayIndex);
                column.DisplayIndex = lastVisibleIndex;
                Dispatcher.UIThread.RunJobs();
                var conflictLogged = EsperarHasta(
                    () => ((IEnumerable<string>)window.ListLog.ItemsSource!)
                        .Any(message => message.Contains("otra operación cambió", StringComparison.OrdinalIgnoreCase))
                        && !window.OrdenColumnasOcupado,
                    10_000);
                if (!conflictLogged)
                    return "FALLO: no se observó el conflicto stale ni su reconciliación";

                var confirmed = controller.LoadColumnConfiguration()
                    .OrderBy(item => item.Orden).ThenBy(item => item.Id).ToArray();
                var confirmedCustom = confirmed.Single(item => item.Id == custom.Id);
                var expectedVisible = confirmed.Where(item => item.Visible)
                    .Select(item => "column-id:" + item.Id.ToString(CultureInfo.InvariantCulture)).ToArray();
                var displayMatches = window.IdentidadesVisibles.SequenceEqual(expectedVisible);
                if (confirmedCustom.AnchoColumna != width || !displayMatches)
                    return "FALLO: la reconciliación no restauró el orden confirmado o cambió el ancho concurrente";
                return "Conflicto detectado; configuración confirmada recargada sin sobrescribir el cambio concurrente";
            });

            Step(ref passed, "2f-a. Pegado no cruza columna conocida de solo lectura", () =>
            {
                var descripcion = window.GridPresupuesto.Columns.Single(column =>
                    column.Header?.ToString() == "Descripción");
                var previous = descripcion.IsReadOnly;
                var before = controller.LoadRows().Select(row => row.Descripcion).ToArray();
                try
                {
                    descripcion.IsReadOnly = true;
                    window.GridPresupuesto.SelectedIndex = 0;
                    window.GridPresupuesto.CurrentColumn = descripcion;
                    clipboardText = "No debe escribirse\tm";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    return before.SequenceEqual(controller.LoadRows().Select(row => row.Descripcion))
                        ? "Pegado que cruzaría Descripción de solo lectura rechazado sin escritura"
                        : "FALLO: el pegado modificó una columna configurada de solo lectura";
                }
                finally
                {
                    descripcion.IsReadOnly = previous;
                }
            });

            Step(ref passed, "2g. Guardar orden completo y reabrir", () =>
            {
                var before = controller.LoadColumnConfiguration()
                    .OrderBy(item => item.Orden).ThenBy(item => item.Id).ToArray();
                var hiddenSlots = before.Select((column, index) => (column, index))
                    .Where(item => !item.column.Visible).Select(item => item.index).ToArray();
                var visibleColumns = window.GridPresupuesto.Columns
                    .Where(item => IsBudgetColumn(item)).OrderBy(item => item.DisplayIndex).ToArray();
                if (visibleColumns.Length < 2)
                    return "FALLO: faltan columnas visibles para reordenar";
                var requestedVisible = visibleColumns.Select(column => column.SortMemberPath ?? string.Empty).ToArray();
                (requestedVisible[0], requestedVisible[1]) = (requestedVisible[1], requestedVisible[0]);
                var savesBefore = ((IEnumerable<string>)window.ListLog.ItemsSource!)
                    .Count(message => message.Contains("Orden de columnas guardado", StringComparison.Ordinal));
                var first = visibleColumns[1];
                var second = visibleColumns[0];
                first.DisplayIndex = second.DisplayIndex;
                Dispatcher.UIThread.RunJobs();
                var saved = EsperarHasta(
                    () => !window.OrdenColumnasOcupado
                        && ((IEnumerable<string>)window.ListLog.ItemsSource!)
                            .Count(message => message.Contains("Orden de columnas guardado", StringComparison.Ordinal))
                                > savesBefore,
                    10_000);
                if (!saved)
                    return "FALLO: el reordenamiento no quedó confirmado";

                var confirmed = controller.LoadColumnConfiguration()
                    .OrderBy(item => item.Orden).ThenBy(item => item.Id).ToArray();
                var confirmedHiddenSlots = confirmed.Select((column, index) => (column, index))
                    .Where(item => !item.column.Visible).Select(item => item.index).ToArray();
                var expectedVisible = confirmed.Where(item => item.Visible)
                    .Select(item => "column-id:" + item.Id.ToString(CultureInfo.InvariantCulture)).ToArray();
                var hiddenIdsBefore = before.Where(item => !item.Visible).Select(item => item.Id).ToArray();
                var hiddenIdsAfter = confirmed.Where(item => !item.Visible).Select(item => item.Id).ToArray();
                if (!hiddenSlots.SequenceEqual(confirmedHiddenSlots)
                    || !hiddenIdsBefore.SequenceEqual(hiddenIdsAfter)
                    || !requestedVisible.SequenceEqual(expectedVisible)
                    || !window.IdentidadesVisibles.SequenceEqual(expectedVisible)
                    || !ConfigurationUnchangedExceptOrder(before, confirmed))
                    return "FALLO: la permutación no conservó los slots de ocultas y el orden visible";

                window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 10_000))
                    return "FALLO: no se pudo reabrir la copia tras guardar orden";
                var reopened = controller.LoadColumnConfiguration()
                    .OrderBy(item => item.Orden).ThenBy(item => item.Id).ToArray();
                var reopenedVisible = reopened.Where(item => item.Visible)
                    .Select(item => "column-id:" + item.Id.ToString(CultureInfo.InvariantCulture)).ToArray();
                return hiddenIdsBefore.SequenceEqual(reopened.Where(item => !item.Visible).Select(item => item.Id))
                    && hiddenSlots.SequenceEqual(reopened.Select((column, index) => (column, index))
                        .Where(item => !item.column.Visible).Select(item => item.index))
                    && window.IdentidadesVisibles.SequenceEqual(reopenedVisible)
                    && ConfigurationUnchangedExceptOrder(before, reopened)
                    ? "Orden completo confirmado tras cerrar/reabrir; ocultas intercaladas conservadas"
                    : "FALLO: el orden configurado no sobrevivió a reabrir la copia";
            });

            var visibleOrderBeforePasteRegression = window.GridPresupuesto.Columns
                .Where(IsBudgetColumn).OrderBy(column => column.DisplayIndex)
                .Select(column => column.SortMemberPath ?? string.Empty).ToArray();
            Step(ref passed, "2h. Regresión pegado Unidad→Descripción→Cantidad (claves 1–2 a 4–5)", () =>
            {
                var rows = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ToArray();
                PocBudgetRow Row(string key) => rows.Single(row => row.Clave == key && row.EditableCantidad);
                var sourceOne = Row("1");
                var sourceTwo = Row("2");
                var targetFour = Row("4");
                var targetFive = Row("5");
                var unidad = Column(window, "Unidad");
                var descripcion = Column(window, "Descripción");
                var cantidad = Column(window, "Cantidad");

                unidad.DisplayIndex = 0;
                descripcion.DisplayIndex = 1;
                cantidad.DisplayIndex = 2;
                Dispatcher.UIThread.RunJobs();
                if (!EsperarHasta(() => !window.OrdenColumnasOcupado, 10_000))
                    return "FALLO: no se confirmó el orden de columnas de la reproducción";

                void Click(PocBudgetRow row, string header, RawInputModifiers modifiers)
                {
                    var point = PointForCell(window, row, header);
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                }
                Click(sourceOne, "Unidad", RawInputModifiers.None);
                Click(sourceTwo, "Cantidad", RawInputModifiers.Shift);
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var expectedClipboard = string.Join("\n",
                    $"{sourceOne.Unidad}\t{sourceOne.Descripcion}\t{sourceOne.Cantidad}",
                    $"{sourceTwo.Unidad}\t{sourceTwo.Descripcion}\t{sourceTwo.Cantidad}");
                if (clipboardText != expectedClipboard)
                    return $"FALLO: Ctrl+C no produjo el 2×3 visual esperado. Recibido: {clipboardText}";

                var copyLines = clipboardText.Split('\n').Select(line => line.Split('\t')).ToArray();
                window.GridPresupuesto.SelectedItem = targetFour;
                window.GridPresupuesto.CurrentColumn = unidad;
                Dispatcher.UIThread.RunJobs();
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.V, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                if (!EsperarHasta(() => ((IEnumerable<string>)window.ListLog.ItemsSource!)
                        .Any(message => message.Contains("Pegado de Unidad confirmado en la base y grilla actualizada.",
                            StringComparison.Ordinal)), 10_000))
                    return "FALLO: la interfaz no registró juntas la confirmación y la actualización visual";
                if (!EsperarHasta(() => controller.LoadRows().Any(row =>
                        row.Clave == "4" && row.Unidad == copyLines[0][0]
                        && row.Descripcion == copyLines[0][1]
                        && row.Cantidad == copyLines[0][2]), 10_000))
                    return "FALLO: el pegado no quedó en la base al inspeccionar la fila clave 4";
                var persisted = controller.LoadRows();
                var firstTarget = persisted.Single(row => row.Clave == "4");
                var secondTarget = persisted.Single(row => row.Clave == "5");
                if (firstTarget.Unidad != copyLines[0][0] || firstTarget.Descripcion != copyLines[0][1]
                    || firstTarget.Cantidad != copyLines[0][2]
                    || secondTarget.Unidad != copyLines[1][0] || secondTarget.Descripcion != copyLines[1][1]
                    || secondTarget.Cantidad != copyLines[1][2])
                    return "FALLO: la base no contiene los seis valores esperados tras pegar";

                window.GridPresupuesto.ScrollIntoView(targetFour, unidad);
                window.GridPresupuesto.ScrollIntoView(targetFive, cantidad);
                Dispatcher.UIThread.RunJobs();
                var headerCenters = window.GridPresupuesto.GetVisualDescendants()
                    .OfType<DataGridColumnHeader>()
                    .Where(header => header.Content is PocGridHeader)
                    .Select(header => (Identity: ((PocGridHeader)header.Content!).ColumnIdentity,
                        Center: OffsetToTopLevel(header, window).X + header.Bounds.Width / 2))
                    .ToArray();
                var rendered = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridCell>()
                    .Where(cell => cell.DataContext is PocBudgetRow)
                    .SelectMany(cell => cell.GetVisualDescendants().OfType<TextBlock>()
                        .Select(text =>
                        {
                            var center = OffsetToTopLevel(cell, window).X + cell.Bounds.Width / 2;
                            var identity = headerCenters.OrderBy(item => Math.Abs(item.Center - center))
                                .First().Identity;
                            return (Row: (PocBudgetRow)cell.DataContext!, Identity: identity, Text: text.Text);
                        }))
                    .ToArray();
                bool IsRendered(PocBudgetRow row, DataGridColumn column, string value)
                    => rendered.Any(item => ReferenceEquals(item.Row, row)
                        && item.Identity == column.SortMemberPath && item.Text == value);
                if (!IsRendered(targetFour, unidad, copyLines[0][0])
                    || !IsRendered(targetFour, descripcion, copyLines[0][1])
                    || !IsRendered(targetFour, cantidad, copyLines[0][2])
                    || !IsRendered(targetFive, unidad, copyLines[1][0])
                    || !IsRendered(targetFive, descripcion, copyLines[1][1])
                    || !IsRendered(targetFive, cantidad, copyLines[1][2]))
                {
                    var visibleDump = string.Join(" | ", rendered
                        .Where(item => ReferenceEquals(item.Row, targetFour) || ReferenceEquals(item.Row, targetFive))
                        .Select(item => $"{item.Row.Clave}/{item.Identity}=\"{item.Text}\""));
                    return "FALLO: base y VM contienen valores, pero TextBlocks renderizados no coinciden. "
                        + $"VM4={targetFour.Unidad}|{targetFour.Descripcion}|{targetFour.Cantidad}; "
                        + $"VM5={targetFive.Unidad}|{targetFive.Descripcion}|{targetFive.Cantidad}; "
                        + $"UI={visibleDump}";
                }

                window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 10_000))
                    return "FALLO: no se pudo reabrir tras la reproducción";
                var reopened = controller.LoadRows();
                return reopened.Single(row => row.Clave == "4").Unidad == copyLines[0][0]
                    && reopened.Single(row => row.Clave == "5").Cantidad == copyLines[1][2]
                    ? "El TSV 2×3 se leyó, confirmó seis celdas en SQLite, repintó TextBlocks y sobrevivió a reabrir"
                    : "FALLO: los datos no sobrevivieron a cerrar/reabrir";
            });
            var columnsAfterPasteRegression = window.GridPresupuesto.Columns.Where(column => !IsRowSelectorColumn(column)).ToArray()
                .Where(column => column.IsVisible).ToDictionary(column => column.SortMemberPath ?? string.Empty);
            for (var i = 0; i < visibleOrderBeforePasteRegression.Length; i++)
                columnsAfterPasteRegression[visibleOrderBeforePasteRegression[i]].DisplayIndex = i;
            Dispatcher.UIThread.RunJobs();
            EsperarHasta(() => !window.OrdenColumnasOcupado, 10_000);

            Step(ref passed, "3. Selección y navegación por teclado (flechas)", () =>
            {
                window.GridPresupuesto.Focus();
                window.GridPresupuesto.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                window.KeyPress(Key.Down, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                return window.GridPresupuesto.SelectedIndex == 1
                    ? "Flecha Abajo movió la selección de 0 a 1"
                    : $"FALLO: SelectedIndex={window.GridPresupuesto.SelectedIndex} tras Flecha Abajo";
            });

            Step(ref passed, "3b. Clic/Shift/Ctrl en celdas realizadas + Ctrl+C TSV", () =>
            {
                Dispatcher.UIThread.RunJobs();
                var rows = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().Take(2).ToArray();
                if (rows.Length < 2)
                    return "FALLO: se requieren dos filas para probar el rango";

                void Click(PocBudgetRow row, string header, RawInputModifiers modifiers)
                {
                    var point = PointForCell(window, row, header);
                    window.MouseDown(point, MouseButton.Left, modifiers);
                    window.MouseUp(point, MouseButton.Left, modifiers);
                    Dispatcher.UIThread.RunJobs();
                }

                Click(rows[0], "Descripción", RawInputModifiers.None);
                var oneCellHighlighted = window.GridPresupuesto.GetVisualDescendants()
                    .OfType<DataGridCell>().Count(cell => cell.Classes.Contains("poc-cell-selected"));
                if (oneCellHighlighted != 1)
                    return $"FALLO: el clic debía marcar una celda visible, marcó {oneCellHighlighted}";
                Click(rows[1], "Unidad", RawInputModifiers.Shift);
                var rangeHighlighted = window.GridPresupuesto.GetVisualDescendants()
                    .OfType<DataGridCell>().Count(cell => cell.Classes.Contains("poc-cell-selected"));
                if (rangeHighlighted != 4)
                    return $"FALLO: el rango 2×2 debía pintar cuatro celdas realizadas, pintó {rangeHighlighted}";
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var expectedRange = string.Join("\n",
                    $"{rows[0].Descripcion}\t{rows[0].Unidad}",
                    $"{rows[1].Descripcion}\t{rows[1].Unidad}");
                if (clipboardText != expectedRange)
                    return $"FALLO: Shift/copy TSV; esperado \"{expectedRange}\", recibido \"{clipboardText}\"";

                Click(rows[0], "Descripción", RawInputModifiers.None);
                Click(rows[1], "Unidad", RawInputModifiers.Control);
                var discontinuousHighlighted = window.GridPresupuesto.GetVisualDescendants()
                    .OfType<DataGridCell>().Count(cell => cell.Classes.Contains("poc-cell-selected"));
                if (discontinuousHighlighted != 2)
                    return $"FALLO: Ctrl debía pintar dos celdas discontinuas, pintó {discontinuousHighlighted}";
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var expectedDiscontinuous = $"{rows[0].Descripcion}\t\n\t{rows[1].Unidad}";
                if (clipboardText != expectedDiscontinuous)
                    return $"FALLO: Ctrl/C copia discontinua; esperado \"{expectedDiscontinuous}\", recibido \"{clipboardText}\"";

                var dragStart = PointForCell(window, rows[0], "Descripción");
                var dragEnd = PointForCell(window, rows[1], "Unidad");
                window.MouseDown(dragStart, MouseButton.Left, RawInputModifiers.None);
                window.MouseMove(dragEnd, RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                var draggedRange = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridCell>()
                    .Count(cell => cell.Classes.Contains("poc-cell-selected"));
                window.MouseUp(dragEnd, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                var afterRelease = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridCell>()
                    .Count(cell => cell.Classes.Contains("poc-cell-selected"));
                if (draggedRange != 4 || afterRelease != 4)
                    return $"FALLO: arrastre marcó {draggedRange} celdas y tras liberar quedaron {afterRelease}";

                var customId = controller.LoadColumnConfiguration()
                    .Single(column => column.NombreInterno == "PocCustomVisible").Id;
                var customIdentity = "column-id:" + customId.ToString(CultureInfo.InvariantCulture);
                var customColumn = window.GridPresupuesto.Columns.Single(column =>
                    column.SortMemberPath == customIdentity);
                customColumn.DisplayIndex = window.GridPresupuesto.Columns
                    .Where(IsBudgetColumn).Min(column => column.DisplayIndex);
                Dispatcher.UIThread.RunJobs();
                if (!EsperarHasta(() => !window.OrdenColumnasOcupado, 10_000))
                    return "FALLO: el reordenamiento con encabezado duplicado no terminó";

                customColumn.Header = new PocGridHeader("Descripción", customIdentity);
                rows[0].Display.ValuesByInternalName["PocCustomVisible"] = "celda personalizada A";
                rows[1].Display.ValuesByInternalName["PocCustomVisible"] = "celda personalizada B";
                var customStart = PointForColumnIdentity(window, rows[0], customIdentity);
                var customEnd = PointForColumnIdentity(window, rows[1], customIdentity);
                window.MouseDown(customStart, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(customStart, MouseButton.Left, RawInputModifiers.None);
                window.MouseDown(customEnd, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseUp(customEnd, MouseButton.Left, RawInputModifiers.Shift);
                Dispatcher.UIThread.RunJobs();
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                if (clipboardText != "celda personalizada A\ncelda personalizada B")
                    return $"FALLO: selección/copia con encabezado duplicado resolvió otra columna ({clipboardText})";

                var customPoint = PointForColumnIdentity(window, rows[0], customIdentity);
                var builtinDescription = window.GridPresupuesto.Columns.Single(column =>
                    column.Header?.ToString() == "Descripción"
                    && column.SortMemberPath != customIdentity);
                var builtinPoint = PointForColumnIdentity(window, rows[1], builtinDescription.SortMemberPath!);
                window.MouseDown(customPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(customPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseDown(builtinPoint, MouseButton.Left, RawInputModifiers.Control);
                window.MouseUp(builtinPoint, MouseButton.Left, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var expectedDuplicateHeaders = $"celda personalizada A\t\n\t{rows[1].Descripcion}";
                if (clipboardText != expectedDuplicateHeaders)
                    return $"FALLO: copia discontinua con encabezados duplicados; esperado \"{expectedDuplicateHeaders}\", recibido \"{clipboardText}\"";
                customColumn.Header = new PocGridHeader("Descripción personalizada", customIdentity);
                return "Clic/Shift/Ctrl, copia TSV discontinua con huecos y encabezados duplicados conserva "
                    + "las identidades de columna y actualiza el portapapeles";
            });

            Step(ref passed, "4. Pegado de texto/cantidad: validación cultural, lote, vacíos y atomicidad", () =>
            {
                var rows = controller.LoadRows();
                var start = Enumerable.Range(0, rows.Count - 1)
                    .FirstOrDefault(i => rows[i].EditableCantidad && rows[i + 1].EditableCantidad, -1);
                if (start < 0)
                    return "FALLO: el fixture no contiene dos conceptos editables contiguos";

                var beforeBlock = controller.LoadRows();
                var rectangular = controller.PasteEditableBlock(
                    beforeBlock, start, "Descripcion", "Bloque A\tm\t1\nBloque B\tkg\t2");
                if (!rectangular.IsCommitted)
                    return $"FALLO: bloque rectangular Descripción–Unidad no confirmado ({rectangular.Message})";
                var afterBlock = controller.LoadRows();
                if (afterBlock[start].Descripcion != "Bloque A" || afterBlock[start].Unidad != "m"
                    || afterBlock[start].Concepto.Cantidad != 1m
                    || afterBlock[start + 1].Descripcion != "Bloque B" || afterBlock[start + 1].Unidad != "kg"
                    || afterBlock[start + 1].Concepto.Cantidad != 2m)
                    return "FALLO: pegado 2×3 no asignó descripción, unidad y cantidad a sus columnas";

                window.RefrescarFilasPreservandoEstado();
                window.GridPresupuesto.SelectedIndex = start;
                window.GridPresupuesto.CurrentColumn = Column(window, "Descripción");
                clipboardText = "Grid A\tg\t3\nGrid B\tm\t4";
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.V, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var afterGridPaste = controller.LoadRows();
                if (afterGridPaste[start].Descripcion != "Grid A" || afterGridPaste[start].Unidad != "g"
                    || afterGridPaste[start].Concepto.Cantidad != 3m
                    || afterGridPaste[start + 1].Descripcion != "Grid B" || afterGridPaste[start + 1].Unidad != "m"
                    || afterGridPaste[start + 1].Concepto.Cantidad != 4m)
                    return "FALLO: Ctrl+V no pegó el bloque 2×3 contiguo Descripción–Unidad–Cantidad";

                var unidadStart = controller.PasteEditableBlock(
                    afterGridPaste, start, "Unidad", "u\t8\nu2\t9");
                if (!unidadStart.IsCommitted)
                    return $"FALLO: pegado contiguo Unidad→Cantidad no confirmado ({unidadStart.Message})";
                var afterUnitStart = controller.LoadRows();
                if (afterUnitStart[start].Unidad != "u" || afterUnitStart[start].Concepto.Cantidad != 8m
                    || afterUnitStart[start + 1].Unidad != "u2" || afterUnitStart[start + 1].Concepto.Cantidad != 9m)
                    return "FALLO: pegado desde Unidad no mapeó las columnas visibles Unidad→Cantidad";

                var beforeCrossing = afterUnitStart.Select(r => (r.Descripcion, r.Unidad, r.Concepto.Cantidad)).ToArray();
                var crossing = controller.PasteEditableBlock(
                    afterUnitStart, start, "Descripcion", "No\tm\t5\tPU\nTampoco\tkg\t6\tPU");
                var afterCrossing = controller.LoadRows();
                if (crossing.IsCommitted
                    || !beforeCrossing.SequenceEqual(afterCrossing.Select(r => (r.Descripcion, r.Unidad, r.Concepto.Cantidad))))
                    return "FALLO: bloque que excede Descripción–Unidad–Cantidad no se rechazó sin cambios";

                var beforeInvalidQuantity = afterCrossing.Select(r => (r.Descripcion, r.Unidad, r.Concepto.Cantidad)).ToArray();
                var invalidQuantity = controller.PasteEditableBlock(
                    afterCrossing, start, "Descripcion", "No escribir\tcambio\t7\nTampoco\tcambio\tno-numérico");
                var afterInvalidQuantity = controller.LoadRows();
                if (invalidQuantity.IsCommitted
                    || !beforeInvalidQuantity.SequenceEqual(afterInvalidQuantity.Select(r => (r.Descripcion, r.Unidad, r.Concepto.Cantidad))))
                    return "FALLO: cantidad inválida permitió una escritura parcial del bloque 2×3";

                rows = controller.LoadRows();
                var rejected = controller.PasteEditableBlock(rows, start, "Descripcion", "texto  \nsegundo");
                var afterRejected = controller.LoadRows();
                if (!rejected.IsCommitted
                    || afterRejected[start].Descripcion != "texto  "
                    || afterRejected[start + 1].Descripcion != "segundo")
                    return $"FALLO: el pegado de Descripción no preservó el texto literal (status={rejected.Status}, filas={afterRejected[start].Descripcion}|{afterRejected[start + 1].Descripcion})";

                rows = controller.LoadRows();
                var beforeIncompatible = rows.Select(r => r.Descripcion).ToArray();
                var incompatible = controller.PasteEditableBlock(rows, rows.Count - 1, "Descripcion", "primero\nsegundo");
                var afterIncompatible = controller.LoadRows();
                if (incompatible.IsCommitted || !afterIncompatible.Select(r => r.Descripcion).SequenceEqual(beforeIncompatible))
                    return "FALLO: destino incompatible no rechazó íntegramente el lote";

                rows = controller.LoadRows();
                var emptyValue = controller.PasteEditableBlock(rows, start, "Descripcion", "\tU-vacía\nsegunda\tU-segunda");
                if (!emptyValue.IsCommitted)
                    return $"FALLO: descripción vacía permitida no se confirmó ({emptyValue.Message})";

                rows = controller.LoadRows();
                var unitEmpty = controller.PasteEditableBlock(rows, start, "Unidad", "\nsegunda");
                if (unitEmpty.IsCommitted)
                    return "FALLO: se permitió vaciar Unidad";

                rows = controller.LoadRows();
                var batch = controller.PasteEditableBlock(rows, start, "Unidad", "U-test\nU-test-2");
                if (!batch.IsCommitted)
                    return $"FALLO: lote de Unidad no confirmado ({batch.Message})";

                rows = controller.LoadRows();
                window.RefrescarFilasPreservandoEstado();
                window.GridPresupuesto.SelectedIndex = start + 1;
                window.GridPresupuesto.CurrentColumn = Column(window, "Descripción");
                Dispatcher.UIThread.RunJobs();
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.C, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var copied = clipboardText.Length > 0;
                if (!copied || clipboardText != rows[start + 1].Descripcion || clipboardText.Length == 0)
                    return $"FALLO: Ctrl+C no copió el valor visible exacto (\"{clipboardText}\", columna={window.GridPresupuesto.CurrentColumn?.Header}, fila={window.GridPresupuesto.SelectedIndex}, esperada=\"{rows[start + 1].Descripcion}\", clave=\"{rows[start].Clave}\")";
                var copiedValue = clipboardText;

                var editorShortcutTested = false;
                window.GridPresupuesto.SelectedIndex = start + 1;
                window.GridPresupuesto.CurrentColumn = Column(window, "Descripción");
                window.GridPresupuesto.Focus();
                _ = window.GridPresupuesto.BeginEdit();
                Dispatcher.UIThread.RunJobs();
                var editor = window.GridPresupuesto.GetVisualDescendants()
                    .OfType<TextBox>()
                    .FirstOrDefault(textBox => textBox.IsFocused);
                if (editor is not null)
                {
                    clipboardText = "headless-sentinel";
                    var readsBeforeEditorKeys = clipboardReads;
                    window.KeyPress(Key.C, RawInputModifiers.Control);
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    if (clipboardText != "headless-sentinel" || clipboardReads != readsBeforeEditorKeys)
                        return "FALLO: Ctrl+C/V del editor llegó a los delegados del portapapeles de la grilla";
                    editorShortcutTested = true;
                    window.KeyPress(Key.Escape, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                }

                clipboardText = copiedValue;
                window.GridPresupuesto.SelectedIndex = start;
                window.GridPresupuesto.CurrentColumn = Column(window, "Descripción");
                Dispatcher.UIThread.RunJobs();
                window.GridPresupuesto.Focus();
                window.KeyPress(Key.V, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                var pasted = controller.LoadRows()[start].Descripcion == clipboardText;
                if (!pasted || controller.LoadRows()[start].Descripcion != clipboardText)
                    return $"FALLO: Ctrl+V no pegó la celda copiada (columna={window.GridPresupuesto.CurrentColumn?.Header}, clipboard=\"{clipboardText}\", actual=\"{controller.LoadRows()[start].Descripcion}\", último log={((IEnumerable<string>)window.ListLog.ItemsSource!).LastOrDefault()})";

                var cantidadAntes = controller.LoadRows();
                var cantidadAnterior1 = cantidadAntes[start].Concepto.Cantidad;
                var cantidadAnterior2 = cantidadAntes[start + 1].Concepto.Cantidad;
                var costoAnterior1 = cantidadAntes[start].Concepto.CostoDirectoTotal;
                var costoAnterior2 = cantidadAntes[start + 1].Concepto.CostoDirectoTotal;
                var culturaAnterior = CultureInfo.CurrentCulture;
                var culturaUiAnterior = CultureInfo.CurrentUICulture;
                try
                {
                    var esMx = CultureInfo.GetCultureInfo("es-MX");
                    Thread.CurrentThread.CurrentCulture = esMx;
                    Thread.CurrentThread.CurrentUICulture = esMx;
                    window.GridPresupuesto.SelectedIndex = start;
                    window.GridPresupuesto.CurrentColumn = Column(window, "Cantidad");
                    clipboardText = "1,5\n2";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var mxTrasInvalido = controller.LoadRows();
                    if (mxTrasInvalido[start].Concepto.Cantidad != cantidadAnterior1
                        || mxTrasInvalido[start + 1].Concepto.Cantidad != cantidadAnterior2)
                        return "FALLO: es-MX interpretó el separador de miles/decimal ambiguo o escribió parcialmente";

                    clipboardText = "1.5\n2.5";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var mxValido = controller.LoadRows();
                    if (mxValido[start].Concepto.Cantidad != 1.5m
                        || mxValido[start + 1].Concepto.Cantidad != 2.5m)
                        return "FALLO: pegado numérico es-MX no conservó los decimales estrictos";
                    if (window.GridPresupuesto.SelectedIndex != start
                        || window.GridPresupuesto.CurrentColumn?.Header?.ToString() != "Cantidad")
                        return "FALLO: el pegado cambió la posición de la selección";
                    if (mxValido[start].Concepto.CostoDirectoTotal == costoAnterior1
                        && mxValido[start + 1].Concepto.CostoDirectoTotal == costoAnterior2)
                        return "FALLO: el pegado de cantidad no actualizó los costos derivados";

                    var esEs = CultureInfo.GetCultureInfo("es-ES");
                    Thread.CurrentThread.CurrentCulture = esEs;
                    Thread.CurrentThread.CurrentUICulture = esEs;
                    clipboardText = "3,5\n4,5";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var esValido = controller.LoadRows();
                    if (esValido[start].Concepto.Cantidad != 3.5m
                        || esValido[start + 1].Concepto.Cantidad != 4.5m)
                        return "FALLO: pegado numérico es-ES no conservó la coma decimal";

                    clipboardText = "1.5\n2,5";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var esTrasInvalido = controller.LoadRows();
                    if (esTrasInvalido[start].Concepto.Cantidad != 3.5m
                        || esTrasInvalido[start + 1].Concepto.Cantidad != 4.5m)
                        return "FALLO: es-ES aceptó agrupación mal formada o dejó escritura parcial";

                    clipboardText = "6,5\nmal";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var malformado = controller.LoadRows();
                    if (malformado[start].Concepto.Cantidad != 3.5m
                        || malformado[start + 1].Concepto.Cantidad != 4.5m)
                        return "FALLO: un bloque malformado modificó filas parcialmente";

                    clipboardText = "7,5\t8,5";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var conTabs = controller.LoadRows();
                    if (conTabs[start].Concepto.Cantidad != 3.5m
                        || conTabs[start + 1].Concepto.Cantidad != 4.5m)
                        return "FALLO: se aceptaron tabs en el pegado de Cantidad";

                    clipboardText = "1,5\n\n2,5";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var conVacio = controller.LoadRows();
                    if (conVacio[start].Concepto.Cantidad != 3.5m
                        || conVacio[start + 1].Concepto.Cantidad != 4.5m)
                        return "FALLO: se aceptó una celda vacía o hubo escritura parcial";

                    var filasActuales = controller.LoadRows();
                    var indiceNoEditable = Enumerable.Range(0, filasActuales.Count)
                        .FirstOrDefault(i => !filasActuales[i].EditableCantidad, -1);
                    if (indiceNoEditable < 0)
                        return "FALLO: fixture sin fila agrupadora/no editable para la prueba";
                    var cantidadesAntesDeDestinoIncompatible = filasActuales
                        .Select(r => r.Concepto.Cantidad).ToArray();
                    window.GridPresupuesto.SelectedIndex = indiceNoEditable;
                    window.GridPresupuesto.CurrentColumn = Column(window, "Cantidad");
                    clipboardText = "1";
                    window.GridPresupuesto.Focus();
                    window.KeyPress(Key.V, RawInputModifiers.Control);
                    Dispatcher.UIThread.RunJobs();
                    var trasDestinoIncompatible = controller.LoadRows();
                    if (!trasDestinoIncompatible.Select(r => r.Concepto.Cantidad)
                        .SequenceEqual(cantidadesAntesDeDestinoIncompatible))
                        return "FALLO: se modificó una fila agrupadora/no editable";
                }
                finally
                {
                    Thread.CurrentThread.CurrentCulture = culturaAnterior;
                    Thread.CurrentThread.CurrentUICulture = culturaUiAnterior;
                }

                return "Texto y cantidades validados atómicamente; es-MX/es-ES conservan sus decimales; malformados, vacíos, tabs y agrupadores no escriben; totales y selección verificados; Ctrl+C/V headless comprobado"
                    + (editorShortcutTested
                        ? "; editor inline también probado"
                        : "; API headless no creó editor inline para comprobar su ruta nativa");
            });

            Step(ref passed, "4a. Mover selección desde botones y reconciliar en la misma sesión", () =>
            {
                var rows = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                    .OrderBy(row => row.Concepto.Orden).ToArray();
                var hierarchy = rows.Select((row, index) => new BudgetHierarchyRow
                {
                    RowIndex = index,
                    Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
                    HasContent = row.ConceptId > 0,
                    IsConcept = !row.Concepto.EsAgrupador
                }).ToArray();
                var origin = Enumerable.Range(0, rows.Length - 1).FirstOrDefault(index =>
                    !rows[index].Concepto.EsAgrupador
                    && !rows[index + 1].Concepto.EsAgrupador
                    && BudgetHierarchyService.FindParentIndex(hierarchy, index)
                        == BudgetHierarchyService.FindParentIndex(hierarchy, index + 1), -1);
                if (origin < 0)
                    return "FALLO: fixture sin dos conceptos hermanos para la acción de movimiento.";

                var plan = RowReorderPlanBuilder.Build(rows, [origin], origin, origin + 1,
                    controller.Session!.Project.Id);
                if (plan.Command is null)
                    return "FALLO: no se generó el comando completo para Mover abajo.";

                window.SeleccionarFilaCompleta(rows[origin].ConceptId, extender: false, alternar: false);
                if (!window.BtnMoverFilaAbajo.IsEnabled)
                    return "FALLO: Mover abajo quedó deshabilitado con una fila completa seleccionada.";
                window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => !window.ReordenamientoFilasOcupado, 15_000))
                    return "FALLO: la escritura del movimiento no terminó.";

                var after = controller.LoadRows().OrderBy(row => row.Concepto.Orden)
                    .Select(row => row.ConceptId).ToArray();
                if (!after.SequenceEqual(plan.ResultingConceptIds))
                    return "FALLO: el botón no persistió el orden completo del plan.";

                var movedRows = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
                var movedIndex = Array.IndexOf(after, rows[origin].ConceptId);
                var upPlan = RowReorderPlanBuilder.Build(movedRows, [movedIndex], movedIndex,
                    movedIndex - 1, controller.Session!.Project.Id);
                if (upPlan.Command is null)
                    return "FALLO: no se generó el comando completo para Mover arriba.";
                window.SeleccionarFilaCompleta(rows[origin].ConceptId, extender: false, alternar: false);
                window.BtnMoverFilaArriba.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => !window.ReordenamientoFilasOcupado, 15_000))
                    return "FALLO: la escritura de Mover arriba no terminó.";
                var restored = controller.LoadRows().OrderBy(row => row.Concepto.Orden)
                    .Select(row => row.ConceptId).ToArray();
                return restored.SequenceEqual(upPlan.ResultingConceptIds)
                    ? "Mover arriba/abajo usó planes canónicos; los dos órdenes recargados coinciden con sus comandos."
                    : "FALLO: Mover arriba no restauró el orden esperado.";
            });

            Step(ref passed, "4b. Tipo de agrupador: lista cerrada, stale conflict, recarga y totales", () =>
            {
                var rows = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ToArray();
                var aggregator = rows.FirstOrDefault(row => row.Concepto.EsAgrupador);
                var concept = rows.FirstOrDefault(row => !row.Concepto.EsAgrupador);
                if (aggregator is null || concept is null)
                    return "FALLO: fixture sin agrupador y concepto para validar conversión.";
                window.GridPresupuesto.SelectedItem = aggregator;
                var selectedId = aggregator.ConceptId;
                var options = new[] { "Capitulo", "Subcapitulo", "Nivel 1", "Nivel 2", "Nivel 3" };
                foreach (var type in options)
                {
                    var changed = controller.EditAggregatorType(aggregator, type);
                    if (!changed.IsCommitted)
                        return $"FALLO: no se confirmó {type}: {changed.Status} {changed.Message}";
                    if (!window.RefrescarFilasPreservandoEstado())
                        return "FALLO: no se pudo recargar un cambio de tipo confirmado.";
                    aggregator = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                        .Single(row => row.ConceptId == aggregator.ConceptId);
                    if (aggregator.Tipo != type)
                        return $"FALLO: SQLite recargó {aggregator.Tipo}, se esperaba {type}.";
                }

                var noOp = controller.EditAggregatorType(aggregator, aggregator.Tipo);
                if (!noOp.IsCommitted)
                    return $"FALLO: el no-op no se confirmó: {noOp.Status}.";
                var rejectedConversion = controller.EditAggregatorType(concept, "Nivel 1");
                if (rejectedConversion.IsCommitted || rejectedConversion.Status != "Rejected")
                    return "FALLO: se permitió convertir un concepto en agrupador.";

                var projectId = controller.Session!.Project.Id;
                var concurrentType = options.First(type => type != aggregator.Tipo);
                var concurrent = BudgetPersistenceService.ExecuteTypeChangeCommand(
                    new ProjectDbContextFactory(), controller.CopyPath!,
                    new BudgetTypeChangeCommand(projectId, aggregator.ConceptId,
                        BudgetConceptTypeBase.FromConcepto(aggregator.Concepto), concurrentType,
                        string.Empty, string.Empty, string.Empty));
                if (!concurrent.IsCommitted)
                    return $"FALLO: cambio concurrente no confirmado: {concurrent.Status}.";
                var stale = controller.EditAggregatorType(aggregator, options.First(type => type != concurrentType));
                if (stale.IsCommitted || stale.Status != "Conflict")
                    return $"FALLO: se esperaba conflicto stale, recibido {stale.Status}.";
                if (!window.RefrescarFilasPreservandoEstado())
                    return "FALLO: no se pudo recargar tras el conflicto.";
                var visible = window.LeerTextoCeldaRenderizada(aggregator.ConceptId, "Tipo");
                return visible == concurrentType && window.GridPresupuesto.SelectedItem is PocBudgetRow selected
                    && selected.ConceptId == selectedId
                    ? $"Cinco niveles, no-op, conversión rechazada y stale conflict verificados; UI/SQLite recargados ({visible}), selección preservada."
                    : $"FALLO: celda renderizada={visible ?? "(sin render)"}; tipo persistido={concurrentType}.";
            });

            Step(ref passed, "4b-a. Combo Tipo: apertura y elección con clic izquierdo", () =>
            {
                var target = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                    .First(row => row.Concepto.EsAgrupador);
                window.GridPresupuesto.SelectedItem = target;
                window.GridPresupuesto.CurrentColumn = Column(window, "Tipo");
                window.GridPresupuesto.Focus();
                var editPoint = PointForCell(window, target, "Tipo");
                window.MouseDown(editPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(editPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseDown(editPoint, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(editPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                var combo = window.GridPresupuesto.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault();
                if (combo is null)
                    return "FALLO: el doble clic izquierdo no inició la edición de Tipo.";

                var comboOrigin = OffsetToTopLevel(combo, window);
                var arrowPoint = new Avalonia.Point(
                    comboOrigin.X + combo.Bounds.Width - 8,
                    comboOrigin.Y + combo.Bounds.Height / 2);
                window.MouseDown(arrowPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                window.MouseUp(arrowPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                if (!combo.IsDropDownOpen)
                    return $"FALLO: clic izquierdo en el editor no abrió el desplegable (focused={combo.IsFocused}).";

                var targetIndex = combo.Items.Cast<string>().ToList().IndexOf("Nivel 1");
                if (targetIndex < 0)
                    return "FALLO: Nivel 1 no está en la lista cerrada.";
                var item = combo.ItemContainerGenerator.ContainerFromIndex(targetIndex) as ComboBoxItem;
                if (item is null)
                    return "FALLO: popup no generó el contenedor de Nivel 1.";
                var popupTopLevel = TopLevel.GetTopLevel(item);
                if (popupTopLevel is null)
                    return "FALLO: no se encontró TopLevel del popup.";
                var itemPoint = item.TranslatePoint(
                    new Avalonia.Point(item.Bounds.Width / 2, item.Bounds.Height / 2),
                    popupTopLevel);
                if (itemPoint is null)
                    return "FALLO: popup no pudo traducir posición del item al TopLevel.";
                var popupPoint = itemPoint.Value;
                var mouseSelectionsBefore = window.SeleccionesTipoPorRaton;
                popupTopLevel.MouseDown(popupPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                popupTopLevel.MouseUp(popupPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                if (combo.IsDropDownOpen || !Equals(combo.SelectedItem, "Nivel 1"))
                    return $"FALLO: clic izquierdo en popup no seleccionó/cerró (abierto={combo.IsDropDownOpen}, "
                        + $"selección={combo.SelectedItem ?? "(null)"}, item={item.Content}, "
                        + $"bounds={item.Bounds}, point={popupPoint}, "
                        + $"topLevel={popupTopLevel.GetType().Name}, enabled={item.IsEnabled}, visible={item.IsVisible}).";
                if (window.SeleccionesTipoPorRaton != mouseSelectionsBefore + 1)
                    return "FALLO: el evento de liberación izquierda no llegó al elemento del popup.";

                var commitTarget = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                    .First(row => !row.Concepto.EsAgrupador);
                var commitPoint = PointForCell(window, commitTarget, "Descripción");
                window.MouseDown(commitPoint, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                window.MouseUp(commitPoint, MouseButton.Left, RawInputModifiers.None);
                if (!EsperarHasta(() => !window.EdicionPresupuestoPendiente
                        && controller.LoadRows().Any(row => row.ConceptId == target.ConceptId && row.Tipo == "Nivel 1")
                        && window.LeerTextoCeldaRenderizada(target.ConceptId, "Tipo") == "Nivel 1",
                    10_000))
                    return "FALLO: la selección por ratón no se confirmó en SQLite y en la grilla.";
                var rendered = window.LeerTextoCeldaRenderizada(target.ConceptId, "Tipo");
                if (rendered != "Nivel 1")
                    return $"FALLO: texto renderizado tras el commit: {rendered ?? "(sin render)"}";
                window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => !controller.IsSessionOpen, 10_000))
                    return "FALLO: no se cerró sesión antes de reabrir Tipo.";
                window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => controller.IsSessionOpen
                        && controller.LoadRows().Any(row => row.ConceptId == target.ConceptId && row.Tipo == "Nivel 1")
                        && window.LeerTextoCeldaRenderizada(target.ConceptId, "Tipo") == "Nivel 1",
                    10_000))
                    return "FALLO: Tipo no sobrevivió la reapertura de la copia.";
                var reopenedRender = window.LeerTextoCeldaRenderizada(target.ConceptId, "Tipo");
                return reopenedRender == "Nivel 1"
                    ? "Doble clic, flecha y opción se operaron con clic izquierdo; popup cerró, "
                        + "SQLite, render y reapertura conservan Nivel 1."
                    : $"FALLO: texto renderizado tras reabrir: {reopenedRender ?? "(sin render)"}";
            });

            Step(ref passed, "4c. Escritura diferida bloquea cierre y operaciones concurrentes", () =>
            {
                var first = 0;
                var second = 0;
                window.ProgramarEdicionPendienteParaPrueba(() => first++);
                if (!window.EdicionPresupuestoPendiente || !controller.IsSessionOpen
                    || window.GridPresupuesto.IsEnabled || window.BtnCerrar.IsEnabled)
                    return "FALLO: la edición encolada no bloqueó grilla/cierre.";
                window.Close();
                window.ProgramarEdicionPendienteParaPrueba(() => second++);
                if (!controller.IsSessionOpen || second != 0)
                    return "FALLO: se cerró sesión o se permitió una operación concurrente mientras esperaba el dispatcher.";
                Dispatcher.UIThread.RunJobs();
                return first == 1 && second == 0 && !window.EdicionPresupuestoPendiente
                    && controller.IsSessionOpen && window.GridPresupuesto.IsEnabled
                    ? "La escritura pendiente retuvo la sesión, rechazó una segunda acción y se ejecutó una vez al drenar el dispatcher."
                    : $"FALLO: primera={first}, segunda={second}, pendiente={window.EdicionPresupuestoPendiente}, sesión={controller.IsSessionOpen}.";
            });

            Step(ref passed, "4d. Resultado incierto y recarga fallida bloquean nuevas ediciones", () =>
            {
                var actions = 0;
                var reconciled = window.ReconciliarCambioTipo(
                    new PocEditResult(false, "OutcomeUnknown", "simulado para validar contención"),
                    () => false);
                if (reconciled || window.GridPresupuesto.IsEnabled || window.BtnAgregarConcepto.IsEnabled
                    || !window.BtnCerrar.IsEnabled)
                    return "FALLO: una recarga fallida no dejó la UI en modo seguro.";
                window.ProgramarEdicionPendienteParaPrueba(() => actions++);
                Dispatcher.UIThread.RunJobs();
                if (actions != 0 || window.EdicionPresupuestoPendiente)
                    return "FALLO: se aceptó una escritura posterior sin reconciliar.";
                if (!window.RefrescarFilasPreservandoEstado() || !window.GridPresupuesto.IsEnabled)
                    return "FALLO: la recarga de recuperación no rehabilitó la grilla.";
                return "Resultado incierto + recarga fallida bloqueó acciones de escritura; recarga exitosa rehabilitó la UI.";
            });

            Step(ref passed, "5. Cerrar sesión por la UI y limpiar la copia", () =>
            {
                window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!EsperarHasta(() => !controller.IsSessionOpen, 15_000))
                {
                    return "FALLO: la sesión no se cerró con el botón";
                }

                return window.GridPresupuesto.IsEnabled
                    ? "FALLO: la grilla sigue habilitada tras cerrar la sesión"
                    : "Sesión cerrada y grilla deshabilitada";
            });

            Console.WriteLine("Nota: Ctrl+C/V dentro de un editor creado por BeginEdit se probó con entrada "
                + "headless; el gesto de doble clic y la integración con el portapapeles real del sistema "
                + "no se verificaron (ver README).");

            try
            {
                controller.DeleteCopy();
            }
            catch
            {
                // Best-effort: la carpeta temporal completa se elimina al final.
            }

            try
            {
                Directory.Delete(workspace, recursive: true);
            }
            catch
            {
                Console.WriteLine($"Aviso: no se pudo eliminar el workspace temporal {workspace}");
            }

            Console.WriteLine(passed
                ? "RESULTADO: OK — navegación y atajos de portapapeles headless correctos."
                : "RESULTADO: FAIL — hay interacciones fallidas arriba.");
            return passed ? 0 : 1;
        }

        private static string IdentityForDefinition(BudgetGridColumnDefinition definition)
            => definition.SourceColumn is { Id: > 0 } source
                ? "column-id:" + source.Id.ToString(CultureInfo.InvariantCulture)
                : "column-name:" + (definition.SourceColumn?.NombreInterno ?? definition.NombreInterno);

        private static bool ConfigurationUnchangedExceptOrder(
            IReadOnlyList<BudgetColumnSnapshot> expected,
            IReadOnlyList<BudgetColumnSnapshot> actual)
        {
            var byId = actual.ToDictionary(column => column.Id);
            return expected.Count == actual.Count && expected.All(column =>
                byId.TryGetValue(column.Id, out var confirmed)
                && column.ProyectoId == confirmed.ProyectoId
                && column.Nombre == confirmed.Nombre
                && column.NombreInterno == confirmed.NombreInterno
                && column.TipoColumna == confirmed.TipoColumna
                && column.TipoDato == confirmed.TipoDato
                && column.Formula == confirmed.Formula
                && column.Visible == confirmed.Visible
                && column.Imprimible == confirmed.Imprimible
                && column.AnchoColumna == confirmed.AnchoColumna
                && column.Totalizar == confirmed.Totalizar
                && column.CondicionTotalizacion == confirmed.CondicionTotalizacion
                && column.FormatoNumerico == confirmed.FormatoNumerico
                && column.FormatoFecha == confirmed.FormatoFecha
                && column.Alineacion == confirmed.Alineacion
                && column.NombreFuente == confirmed.NombreFuente
                && column.TamanoFuente == confirmed.TamanoFuente
                && column.ColorFuente == confirmed.ColorFuente
                && column.ColorFondo == confirmed.ColorFondo
                && column.Negrita == confirmed.Negrita
                && column.Cursiva == confirmed.Cursiva
                && column.WrapTexto == confirmed.WrapTexto
                && column.AlineacionVertical == confirmed.AlineacionVertical
                && column.FechaModificacion == confirmed.FechaModificacion);
        }

        private static int FilasVisibles(MainWindow window)
            => window.GridPresupuesto.ItemsSource is System.Collections.IEnumerable items
                ? items.Cast<object>().Count()
                : 0;

        private static DataGridColumn Column(MainWindow window, string header)
            => window.GridPresupuesto.Columns.Single(column =>
                string.Equals(column.Header?.ToString(), header, StringComparison.Ordinal));

        private static bool IsRowSelectorColumn(DataGridColumn column)
            => column.SortMemberPath == CellSelectionBehavior.RowSelectorColumnIdentity;

        private static bool IsBudgetColumn(DataGridColumn column)
            => column.IsVisible && !IsRowSelectorColumn(column);

        private static Avalonia.Point PointForCell(MainWindow window, PocBudgetRow row, string header)
        {
            var grid = window.GridPresupuesto;
            var headerControl = grid.GetVisualDescendants().OfType<DataGridColumnHeader>()
                .First(control => control.Content?.ToString() == header);
            var headerOrigin = OffsetToTopLevel(headerControl, window);
            var x = headerOrigin.X + headerControl.Bounds.Width / 2;
            var cell = grid.GetVisualDescendants().OfType<DataGridCell>()
                .First(control => ReferenceEquals(control.DataContext, row)
                    && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2 >= headerOrigin.X
                    && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2
                        <= headerOrigin.X + headerControl.Bounds.Width);
            var origin = OffsetToTopLevel(cell, window);
            return new(x, origin.Y + cell.Bounds.Height / 2);
        }

        private static Avalonia.Point PointForColumnIdentity(
            MainWindow window,
            PocBudgetRow row,
            string columnIdentity)
        {
            var grid = window.GridPresupuesto;
            var headerControl = grid.GetVisualDescendants().OfType<DataGridColumnHeader>()
                .Single(control => control.Content is PocGridHeader header
                    && header.ColumnIdentity == columnIdentity);
            var headerOrigin = OffsetToTopLevel(headerControl, window);
            var x = headerOrigin.X + headerControl.Bounds.Width / 2;
            var cell = grid.GetVisualDescendants().OfType<DataGridCell>()
                .First(control => ReferenceEquals(control.DataContext, row)
                    && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2 >= headerOrigin.X
                    && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2
                        <= headerOrigin.X + headerControl.Bounds.Width);
            var origin = OffsetToTopLevel(cell, window);
            return new(x, origin.Y + cell.Bounds.Height / 2);
        }

        private static Avalonia.Point OffsetToTopLevel(Control control, MainWindow window)
        {
            var offset = new Avalonia.Point();
            Visual? current = control;
            while (current is not null && current != window)
            {
                offset += current.Bounds.Position;
                current = current.GetVisualParent();
            }
            return offset;
        }

        private static Avalonia.Point OffsetToTopLevel(Control control, TopLevel topLevel)
        {
            var offset = new Avalonia.Point();
            Visual? current = control;
            while (current is not null && current != topLevel)
            {
                offset += current.Bounds.Position;
                current = current.GetVisualParent();
            }
            return current == topLevel ? offset : new Avalonia.Point(double.NaN, double.NaN);
        }

        private static bool EsperarHasta(Func<bool> condicion, int timeoutMilisegundos)
        {
            var inicio = Environment.TickCount64;
            while (Environment.TickCount64 - inicio < timeoutMilisegundos)
            {
                Dispatcher.UIThread.RunJobs();
                if (condicion())
                {
                    return true;
                }

                Thread.Sleep(25);
            }

            Dispatcher.UIThread.RunJobs();
            return condicion();
        }

        private static void Check(ref bool passed, string title, Func<string> action)
        {
            try
            {
                var detail = action();
                var failed = detail.Contains("FALLO", StringComparison.Ordinal);
                Console.WriteLine($"{(failed ? "[FAIL]" : "[ OK ]")} {title}: {detail}");
                if (failed)
                {
                    passed = false;
                }
            }
            catch (Exception ex)
            {
                passed = false;
                Console.WriteLine($"[FAIL] {title}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static void Step(ref bool passed, string title, Func<string> action)
            => Check(ref passed, title, action);

        private static void PrepararColumnasPersonalizadasDePrueba(string databasePath)
        {
            var factory = new ProjectDbContextFactory();
            int projectId;
            using (var context = factory.CreateReadOnly(databasePath))
                projectId = context.Proyectos.Select(project => project.Id).First();

            var visible = BudgetColumnConfigurationService.AddColumn(
                factory, databasePath, projectId, new BudgetColumnDefinitionDto
                {
                    Nombre = "Descripción personalizada",
                    NombreInterno = "PocCustomVisible",
                    TipoColumna = TipoColumnaPersonalizada.Personal,
                    TipoDato = TipoDatoColumna.Texto,
                    Visible = true,
                    AnchoColumna = 120
                });
            if (!visible.IsCommitted)
                throw new InvalidOperationException("No se pudo sembrar la columna personalizada visible del fixture temporal: "
                    + visible.Message);

            var hidden = BudgetColumnConfigurationService.AddColumn(
                factory, databasePath, projectId, new BudgetColumnDefinitionDto
                {
                    Nombre = "Columna oculta PoC",
                    NombreInterno = "PocCustomHidden",
                    TipoColumna = TipoColumnaPersonalizada.Personal,
                    TipoDato = TipoDatoColumna.Texto,
                    Visible = false,
                    AnchoColumna = 120
                });
            if (!hidden.IsCommitted)
                throw new InvalidOperationException("No se pudo sembrar la columna personalizada oculta del fixture temporal: "
                    + hidden.Message);

            var configuration = BudgetColumnConfigurationService.LoadColumns(factory, databasePath, projectId)
                .OrderBy(column => column.Orden).ThenBy(column => column.Id).ToArray();
            var visibleId = configuration.Single(column => column.NombreInterno == "PocCustomVisible").Id;
            var hiddenId = configuration.Single(column => column.NombreInterno == "PocCustomHidden").Id;
            var ids = configuration.Select(column => column.Id).ToList();
            ids.Remove(hiddenId);
            ids.Insert(1, hiddenId);
            ids.Remove(visibleId);
            ids.Insert(Math.Min(3, ids.Count), visibleId);
            var entries = ids.Select((id, order) => new BudgetColumnOrderEntry(id, order)).ToArray();
            var reordered = BudgetColumnConfigurationService.UpdateOrderIfUnchanged(
                factory, databasePath, projectId, configuration, entries);
            if (!reordered.IsCommitted)
                throw new InvalidOperationException("No se pudo sembrar el orden intercalado del fixture temporal: "
                    + reordered.Message);
            SqliteConnection.ClearAllPools();
        }

        private static string? GetOption(string[] args, string optionName)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(optionName, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
