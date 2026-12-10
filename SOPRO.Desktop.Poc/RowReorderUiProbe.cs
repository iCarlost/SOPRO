using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc;

/// <summary>Prueba headless del flujo de selección y botones en la ventana real de la PoC.</summary>
public static class RowReorderUiProbe
{
    public static int Run(string[] args)
    {
        string? workspace = null;
        PocProjectController? controller = null;
        MainWindow? window = null;
        try
        {
            workspace = GetOption(args, "--workspace")
                ?? Path.Combine(Path.GetTempPath(), "SOPRO-PoC-reorder-ui-" + Guid.NewGuid().ToString("N"));
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);
            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions())
                .SetupWithoutStarting();

            var fixture = PocProjectController.FindDefaultFixturePath();
            var fixtureHash = PocProjectController.HashFileSha256(fixture);
            var sourceCopy = Path.Combine(workspace, Path.GetFileName(fixture));
            File.Copy(fixture, sourceCopy, overwrite: true);
            var projectWorkspace = Path.Combine(workspace, "workspace");
            controller = new PocProjectController(new ProjectWorkspaceService(
                projectWorkspace, Path.Combine(projectWorkspace, "DatosLocales")));
            window = new MainWindow(controller);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.TxtOrigen.Text = sourceCopy;
            window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!WaitUntil(() => controller.IsSessionOpen
                    && window.GridPresupuesto.IsEnabled
                    && window.GridPresupuesto.ItemsSource?.Cast<object>().Any() == true, 30_000))
                throw new InvalidOperationException("La ventana no abrió la copia temporal en modo headless.");

            ReproduceConceptOneRepeatedMoves(window, controller);
            CheckRowSelectorClickAndDragCancellation(window);
            DragConceptBetweenRows(window, controller);
            DragConceptIntoAnotherAggregatorAndBack(window, controller);
            DragAggregatorAroundSiblingAndReopen(window, controller);
            CheckDragSelectionShapes(window, controller);
            DragBlockAfterLastVisibleBudgetRow(window, controller);
            MoveContiguousAggregatorBlockAndReopen(window, controller);
            CheckBoundaries(window, controller);
            CheckDiscontinuousSelectionDegradesToOrigin(window, controller);
            CheckDiscontinuousAggregatorSelection(window, controller);
            CheckStaleConflictRefreshesWindow(window, controller);
            TypeChangeScenarioProbe.RunCase(workspace);
            DragConceptIntoEmptyAggregatorAndBack(window, controller);

            if (PocProjectController.HashFileSha256(fixture) != fixtureHash)
                throw new InvalidOperationException("El fixture original cambió.");
            Console.WriteLine("[ OK ] Fixture original intacto.");
            Console.WriteLine("RESULTADO: OK — UI headless, agrupadores, selección y reconciliación stale.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"RESULTADO: FAIL — {exception.GetType().Name}: {exception.Message}");
            return 1;
        }
        finally
        {
            if (controller?.IsSessionOpen == true)
            {
                try { controller.CloseSession(); } catch { }
            }
            if (window is not null)
            {
                try { window.Close(); } catch { }
            }
            if (workspace is not null && GetOption(args, "--workspace") is null)
            {
                try { Directory.Delete(workspace, recursive: true); } catch { }
            }
        }
    }

    private static void CheckRowSelectorClickAndDragCancellation(MainWindow window)
    {
        var rows = CurrentRows(window);
        var before = rows.Select(row => row.ConceptId).ToArray();
        var writes = window.RowReorderExecutionCountForProbe;

        ClickSelector(window, rows[0], RawInputModifiers.None);
        if (!window.FilasSeleccionadas.ToHashSet().SetEquals([rows[0].ConceptId]))
            throw new InvalidOperationException("El clic simple en Fila no seleccionó solo el origen.");
        ClickSelector(window, rows[Math.Min(1, rows.Length - 1)], RawInputModifiers.Shift);
        if (window.FilasSeleccionadas.Count < 2)
            throw new InvalidOperationException("Shift+clic en Fila no amplió la selección.");
        ClickSelector(window, rows[Math.Min(3, rows.Length - 1)], RawInputModifiers.Control);
        if (!window.FilasSeleccionadas.Contains(rows[Math.Min(3, rows.Length - 1)].ConceptId))
            throw new InvalidOperationException("Ctrl+clic en Fila no alternó el elemento.");
        if (window.RowReorderExecutionCountForProbe != writes)
            throw new InvalidOperationException("Un clic/modificador sin arrastre escribió el orden.");

        var source = rows[2];
        var target = rows[3];
        var start = PointForCell(window, source, "Fila");
        var targetPoint = PointForCell(window, target, "Fila");
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(targetPoint.X, targetPoint.Y + 8), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        window.GridPresupuesto.Focus();
        window.KeyPress(Key.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(targetPoint.X, targetPoint.Y + 8), MouseButton.Left, RawInputModifiers.None);
        if (!CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before)
            || window.RowReorderExecutionCountForProbe != writes
            || window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("Escape no canceló el arrastre sin escribir.");

        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(targetPoint.X, targetPoint.Y + 8), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        window.LoseRowDragCaptureForProbe();
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(targetPoint.X, targetPoint.Y + 8), MouseButton.Left, RawInputModifiers.None);
        if (!CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before)
            || window.RowReorderExecutionCountForProbe != writes
            || window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException($"La pérdida de captura no canceló el arrastre sin escribir "
                + $"(orden={CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before)}, "
                + $"escrituras={window.RowReorderExecutionCountForProbe - writes}, "
                + $"indicador={window.RowDragIndicatorVisibleForProbe}).");

        window.MarkRowOrderReconciliationRequiredForProbe();
        start = PointForCell(window, rows[0], "Fila");
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(start.X, start.Y + 8), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(start.X, start.Y + 8), MouseButton.Left, RawInputModifiers.None);
        if (window.RowReorderExecutionCountForProbe != writes
            || !((IEnumerable<string>)window.ListLog.ItemsSource!).Any(message =>
                message.Contains("requiere reconciliación", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("El gesto no se bloqueó ni explicó la reconciliación requerida.");
        window.ClearRowOrderReconciliationRequiredForProbe();
        Console.WriteLine("[ OK ] Clic, Shift/Ctrl, Escape, pérdida de captura y reconciliación no iniciaron escrituras.");
    }

    private static void ClickSelector(MainWindow window, PocBudgetRow row, RawInputModifiers modifiers)
    {
        var point = PointForCell(window, row, "Fila");
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void DragConceptBetweenRows(MainWindow window, PocProjectController controller)
    {
        window.GridPresupuesto.RowHeight = 48;
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var rows = CurrentRows(window);
        var originIndex = Enumerable.Range(0, rows.Length - 1)
            .First(index => !rows[index].Concepto.EsAgrupador
                && !rows[index + 1].Concepto.EsAgrupador);
        var origin = rows[originIndex];
        var target = rows[originIndex + 1];
        var visualOrigin = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .Single(row => row.DataContext is PocBudgetRow item && item.ConceptId == origin.ConceptId);
        if (Math.Abs(visualOrigin.Bounds.Height - 49) > 0.5)
            throw new InvalidOperationException($"La prueba no consiguió una altura visual variable equivalente a 48 px (real={visualOrigin.Bounds.Height}).");
        var before = rows.Select(row => row.ConceptId).ToArray();
        var plan = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex,
            originIndex + 1, controller.Session!.Project.Id);
        if (plan.Command is null)
            throw new InvalidOperationException("No se pudo preparar el movimiento de prueba.");

        var start = PointForCell(window, origin, "Fila");
        var targetCenter = PointForCell(window, target, "Fila");
        var end = new Avalonia.Point(targetCenter.X, targetCenter.Y + 8);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe || !window.RowDragLabelVisibleForProbe)
            throw new InvalidOperationException("El arrastre no mostró un indicador visible antes/después.");
        var writeGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.RowReorderBeforePersistForProbe = () => writeGate.Task;
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
        if (!window.ReordenamientoFilasOcupado || window.GridPresupuesto.IsEnabled
            || !MainWindow.DebeCancelarCierre(window.ReordenamientoFilasOcupado))
            throw new InvalidOperationException($"El guardado del arrastre no bloqueó la grilla/cierre "
                + $"(busy={window.ReordenamientoFilasOcupado}, enabled={window.GridPresupuesto.IsEnabled}, "
                + $"writes={window.RowReorderExecutionCountForProbe}, gate={window.RowReorderBeforePersistForProbe is not null}).");
        window.Close();
        if (!controller.IsSessionOpen)
            throw new InvalidOperationException("Se cerró la sesión durante la escritura de reordenamiento.");
        writeGate.SetResult();
        window.RowReorderBeforePersistForProbe = null;
        WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), plan.ResultingConceptIds, "arrastre de concepto");
        if (CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before))
            throw new InvalidOperationException("El arrastre no cambió el orden.");
        CheckTotals(controller);

        var reversed = CurrentRows(window);
        var movedIndex = Array.FindIndex(reversed, row => row.ConceptId == origin.ConceptId);
        var restorePlan = RowReorderPlanBuilder.Build(reversed, [movedIndex], movedIndex,
            movedIndex - 1, controller.Session!.Project.Id);
        if (restorePlan.Command is not null)
        {
            window.SeleccionarFilaCompleta(origin.ConceptId, extender: false, alternar: false);
            var moveStart = PointForCell(window, origin, "Fila");
            var previous = reversed[movedIndex - 1];
            var moveEnd = PointForCell(window, previous, "Fila");
            window.MouseDown(moveStart, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(new Avalonia.Point(moveEnd.X, moveEnd.Y - 8), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Avalonia.Point(moveEnd.X, moveEnd.Y - 8), MouseButton.Left, RawInputModifiers.None);
            WaitForRowWrite(window);
            AssertOrder(CurrentRows(window), before, "restauración tras arrastre");
        }
        Console.WriteLine("[ OK ] Arrastre real desde Fila: destino indicado antes/después, orden confirmado y totales conservados.");
        window.GridPresupuesto.RowHeight = 32;
        window.UpdateLayout();
    }

    private static void DragConceptIntoAnotherAggregatorAndBack(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var originIndex = Array.FindIndex(rows,
            row => row.Clave == "1" && !row.Concepto.EsAgrupador);
        if (originIndex < 0)
            throw new InvalidOperationException("No se encontró el concepto clave 1 para probar el cambio de agrupador.");
        var origin = rows[originIndex];
        var structuralParentsBefore = RowReorderPlanBuilder.GetParentIds(rows);
        var oldParentId = structuralParentsBefore.GetValueOrDefault(origin.ConceptId)
            ?? throw new InvalidOperationException("El concepto 1 no tiene agrupador estructural padre inicial.");
        var oldParentIndex = Array.FindIndex(rows, row => row.ConceptId == oldParentId);
        if (oldParentIndex < 0)
            throw new InvalidOperationException("El agrupador padre original no está cargado.");

        var realizedIds = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .Where(row => row.DataContext is PocBudgetRow)
            .Select(row => ((PocBudgetRow)row.DataContext!).ConceptId)
            .ToHashSet();
        var hierarchy = BuildHierarchy(rows);
        var targetIndex = -1;
        RowReorderPlanBuilder.Plan? movePlan = null;
        var beforeParents = structuralParentsBefore;
        foreach (var index in Enumerable.Range(0, rows.Length))
        {
            if (!rows[index].Concepto.EsAgrupador || rows[index].ConceptId == oldParentId
                || !realizedIds.Contains(rows[index].ConceptId)
                || BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, index).Count <= 1)
                continue;
            var candidate = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex, index,
                controller.Session!.Project.Id);
            if (candidate.Command is null
                || candidate.ResultingParentIds.GetValueOrDefault(origin.ConceptId) != rows[index].ConceptId
                || candidate.ResultingParentIds.Any(pair =>
                    pair.Key != origin.ConceptId && beforeParents.GetValueOrDefault(pair.Key) != pair.Value))
                continue;
            targetIndex = index;
            movePlan = candidate;
            break;
        }
        if (targetIndex < 0 || movePlan?.Command is null)
            throw new InvalidOperationException("No hay agrupador no vacío visible y seguro para recibir el concepto 1.");

        var targetId = rows[targetIndex].ConceptId;
        var levelsBefore = rows.ToDictionary(row => row.ConceptId, row => row.Concepto.Nivel);
        var totalsBefore = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        var movedAmount = origin.Concepto.ImporteTotal;
        DragConceptAsFirstChild(window, origin, rows[targetIndex]);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, movePlan.ResultingConceptIds,
            movePlan.ResultingPersistedParentIds, "concepto 1 como primer hijo");
        var movedRows = CurrentRows(window);
        var movedConcept = movedRows.Single(row => row.ConceptId == origin.ConceptId);
        if (movedConcept.Concepto.PadreId != targetId
            || movedConcept.Concepto.Nivel != levelsBefore[origin.ConceptId]
            || movedConcept.Tipo != rows[originIndex].Tipo)
            throw new InvalidOperationException("El concepto cambió de padre, nivel o tipo de forma inesperada.");

        var currentTotals = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        var oldParentAmount = totalsBefore[oldParentId];
        var targetAmount = totalsBefore[targetId];
        if (currentTotals[oldParentId] != oldParentAmount - movedAmount
            || currentTotals[targetId] != targetAmount + movedAmount)
            throw new InvalidOperationException("SQLite no recalculó los totales del agrupador de origen y destino.");

        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("No cerró la sesión antes de verificar el concepto reagrupado.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000))
            throw new InvalidOperationException("No reabrió la copia con el concepto reagrupado.");
        if (CurrentRows(window).Single(row => row.ConceptId == origin.ConceptId).Concepto.PadreId != targetId
            || !DictionaryEqual(currentTotals, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("Padre o totales no se conservaron tras reabrir.");

        rows = CurrentRows(window);
        var sourceNow = Array.FindIndex(rows, row => row.ConceptId == origin.ConceptId);
        var oldParentNow = Array.FindIndex(rows, row => row.ConceptId == oldParentId);
        var firstOriginalChildNow = oldParentNow + 1;
        if (firstOriginalChildNow >= rows.Length)
            throw new InvalidOperationException("El agrupador original no tiene fila límite para insertar el concepto de regreso.");
        var reversePlan = RowReorderPlanBuilder.Build(rows, [sourceNow], sourceNow, firstOriginalChildNow,
            controller.Session!.Project.Id);
        if (reversePlan.Command is null
            || reversePlan.ResultingParentIds.GetValueOrDefault(origin.ConceptId) != oldParentId)
            throw new InvalidOperationException("No se pudo planear el retorno al agrupador original "
                + $"(command={reversePlan.Command is not null}, parent={reversePlan.ResultingParentIds.GetValueOrDefault(origin.ConceptId)}, expected={oldParentId}, drop={oldParentNow}).");
        DragRowToPosition(window, rows[sourceNow], rows[firstOriginalChildNow], insertBefore: true);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, reversePlan.ResultingConceptIds,
            reversePlan.ResultingPersistedParentIds, "retorno del concepto 1 al agrupador original");
        if (!DictionaryEqual(totalsBefore, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("El retorno no restauró los totales de SQLite.");
        Console.WriteLine("[ OK ] Concepto 1 insertado como primer hijo de otro agrupador no vacío, con padre y totales SQLite recalculados; "
            + "reapertura e ida/vuelta sin cambiar nivel/tipo.");
    }

    private static void DragConceptIntoEmptyAggregatorAndBack(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var originIndex = Array.FindIndex(rows,
            row => row.Clave == "1" && !row.Concepto.EsAgrupador);
        if (originIndex < 0)
            throw new InvalidOperationException("No se encontró el concepto 1 para probar un agrupador vacío.");
        var origin = rows[originIndex];
        var parentId = RowReorderPlanBuilder.GetParentIds(rows).GetValueOrDefault(origin.ConceptId)
            ?? throw new InvalidOperationException("El concepto 1 no tiene padre estructural original.");
        using (var context = new ProjectDbContextFactory().Create(controller.CopyPath!))
        {
            var concept = context.ConceptosPresupuesto.Single(row => row.Id == origin.ConceptId);
            concept.PadreId = parentId;
            context.SaveChanges();
        }
        if (!window.RefrescarFilas())
            throw new InvalidOperationException("No se pudo recargar la relación explícita sembrada en la copia.");
        rows = CurrentRows(window);
        originIndex = Array.FindIndex(rows, row => row.ConceptId == origin.ConceptId);
        origin = rows[originIndex];

        var emptyGroup = rows.Where((row, index) =>
            row.Concepto.EsAgrupador && row.ConceptId != parentId
            && BudgetHierarchyService.CollectHierarchicalBlock(BuildHierarchy(rows), index).Count == 1)
            .FirstOrDefault();
        if (emptyGroup is null)
        {
            var emptyGroupId = SeedEmptySiblingGroup(controller, origin);
            if (!window.RefrescarFilas())
                throw new InvalidOperationException("No se pudo recargar la fila agrupadora vacía sembrada en la copia.");
            rows = CurrentRows(window);
            originIndex = Array.FindIndex(rows, row => row.ConceptId == origin.ConceptId);
            origin = rows[originIndex];
            emptyGroup = rows.Single(row => row.ConceptId == emptyGroupId);
        }

        var realizedIds = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .Where(row => row.DataContext is PocBudgetRow)
            .Select(row => ((PocBudgetRow)row.DataContext!).ConceptId)
            .ToHashSet();
        if (!realizedIds.Contains(origin.ConceptId) || !realizedIds.Contains(emptyGroup.ConceptId))
        {
            Console.WriteLine("[ SKIP ] El agrupador vacío y el concepto 1 no caben simultáneamente en el viewport headless; "
                + "no se envió un gesto de ratón parcial.");
            return;
        }

        var targetIndex = Array.FindIndex(rows, row => row.ConceptId == emptyGroup.ConceptId);
        var plan = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex, targetIndex + 1,
            controller.Session!.Project.Id);
        if (plan.Command is null || plan.ResultingParentIds.GetValueOrDefault(origin.ConceptId) != emptyGroup.ConceptId)
            throw new InvalidOperationException("La inserción inmediatamente después del encabezado vacío no quedó como primer hijo: "
                + $"plan={plan.Command is not null}, padre={plan.ResultingParentIds.GetValueOrDefault(origin.ConceptId)}, "
                + $"target={emptyGroup.ConceptId}, destino={targetIndex}, origin={originIndex}, "
                + $"grupoTipo={emptyGroup.Tipo}, nivel={emptyGroup.Concepto.Nivel}.");
        var beforeParents = PersistedParentMap(rows);
        var otherParentChanges = plan.ResultingPersistedParentIds.Any(pair =>
            pair.Key != origin.ConceptId && beforeParents.GetValueOrDefault(pair.Key) != pair.Value);
        if (otherParentChanges)
            throw new InvalidOperationException("Insertar en el agrupador vacío reparentaría otras filas.");

        var totalsBefore = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        var amount = origin.Concepto.ImporteTotal;
        DragConceptAsFirstChild(window, origin, emptyGroup);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, plan.ResultingConceptIds,
            plan.ResultingPersistedParentIds, "concepto como primer hijo de agrupador vacío");
        var totalsAfter = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        if (totalsAfter[emptyGroup.ConceptId] != amount
            || totalsAfter[parentId] != totalsBefore[parentId] - amount)
            throw new InvalidOperationException("El agrupador vacío no recibió el concepto ni recalculó los importes.");

        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("No cerró para comprobar el agrupador vacío tras reabrir.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000)
            || CurrentRows(window).Single(row => row.ConceptId == origin.ConceptId).Concepto.PadreId
                != emptyGroup.ConceptId)
            throw new InvalidOperationException("El padre del primer hijo no sobrevivió a la reapertura.");

        rows = CurrentRows(window);
        var currentOriginIndex = Array.FindIndex(rows, row => row.ConceptId == origin.ConceptId);
        var oldParentIndex = Array.FindIndex(rows, row => row.ConceptId == parentId);
        var oldParentBoundary = oldParentIndex + 1;
        if (oldParentIndex < 0 || oldParentBoundary >= rows.Length)
            throw new InvalidOperationException("No existe fila límite para retornar al agrupador original.");
        var reverse = RowReorderPlanBuilder.Build(rows, [currentOriginIndex], currentOriginIndex,
            oldParentBoundary, controller.Session!.Project.Id);
        if (reverse.Command is null || reverse.ResultingParentIds.GetValueOrDefault(origin.ConceptId) != parentId)
            throw new InvalidOperationException("No se pudo planear el retorno al agrupador original.");
        DragRowToPosition(window, rows[currentOriginIndex], rows[oldParentBoundary], insertBefore: true);
        WaitForRowWrite(window);
        var returnedRows = CurrentRows(window);
        if (returnedRows.Single(row => row.ConceptId == origin.ConceptId).Concepto.PadreId != parentId
            || PersistedParentMap(controller.LoadRows()).GetValueOrDefault(origin.ConceptId) != parentId)
            throw new InvalidOperationException("El retorno no restauró el padre original en SQLite.");
        if (!DictionaryEqual(totalsBefore, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("El retorno desde el agrupador vacío no restauró los totales.");
        Console.WriteLine("[ OK ] Agrupador vacío recibió inmediatamente el concepto como primer hijo; padres/totales SQLite, "
            + "reapertura e ida/vuelta verificados.");
    }

    private static int SeedEmptySiblingGroup(PocProjectController controller, PocBudgetRow child)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var concepts = context.ConceptosPresupuesto
            .Where(concept => concept.ProyectoId == controller.Session!.Project.Id)
            .OrderBy(concept => concept.Orden)
            .ToList();
        var source = concepts.Single(concept => concept.Id == child.ConceptId);
        var parent = concepts.Single(concept => concept.Id == source.PadreId);
        var parentIndex = concepts.FindIndex(concept => concept.Id == parent.Id);
        var insertOrder = concepts.Where((concept, index) => index > parentIndex
                && concept.Nivel <= parent.Nivel)
            .Select(concept => (int?)concept.Orden)
            .FirstOrDefault() ?? concepts.Max(concept => concept.Orden) + 1;
        foreach (var concept in concepts.Where(concept => concept.Orden >= insertOrder))
            concept.Orden++;

        var now = DateTime.Now;
        var group = new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = parent.ProyectoId,
            Clave = "POC-EMPTY-" + Guid.NewGuid().ToString("N")[..8],
            Descripcion = "Agrupador vacío de prueba",
            Unidad = string.Empty,
            Nivel = parent.Nivel,
            EsAgrupador = true,
            PadreId = parent.PadreId,
            Orden = insertOrder,
            Cantidad = 0m,
            FechaCreacion = now,
            FechaModificacion = now,
            ColumnasPersonalizadasJSON = "{}",
            Notas = string.Empty
        };
        context.ConceptosPresupuesto.Add(group);
        context.SaveChanges();
        return group.Id;
    }

    private static void DragConceptAsFirstChild(MainWindow window, PocBudgetRow origin, PocBudgetRow targetGroup)
    {
        var start = PointForCell(window, origin, "Fila");
        var target = PointForCell(window, targetGroup, "Fila");
        var end = new Point(target.X, target.Y + 8);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != "Insertar como primer hijo")
            throw new InvalidOperationException("El indicador no identificó la inserción inmediata como primer hijo.");
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
    }

    private static void DragAggregatorAroundSiblingAndReopen(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var parentMap = ParentMap(rows);
        int sourceIndex = -1;
        int targetIndex = -1;
        IReadOnlyList<int> sourceBlock = [];
        IReadOnlyList<int> targetBlock = [];

        for (var i = 0; i < rows.Length && sourceIndex < 0; i++)
        {
            if (!rows[i].Concepto.EsAgrupador)
                continue;
            var candidateSource = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, i);
            if (candidateSource.Count < 2)
                continue;
            var sourceParent = BudgetHierarchyService.FindParentIndex(hierarchy, i);
            for (var j = candidateSource[^1] + 1; j < rows.Length; j++)
            {
                if (!rows[j].Concepto.EsAgrupador
                    || BudgetHierarchyService.FindParentIndex(hierarchy, j) != sourceParent)
                    continue;
                var candidateTarget = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, j);
                if (candidateTarget.Count == 0)
                    continue;
                sourceIndex = i;
                targetIndex = j;
                sourceBlock = candidateSource;
                targetBlock = candidateTarget;
                break;
            }
        }

        if (sourceIndex < 0)
            throw new InvalidOperationException("Fixture sin dos agrupadores hermanos ordenados con bloque movible; no se pudo probar el destino antes/después.");

        var totalsBefore = AggregatorAmountsById(rows);
        var sourceId = rows[sourceIndex].ConceptId;
        var targetId = rows[targetIndex].ConceptId;
        var afterPlan = RowReorderPlanBuilder.Build(rows, [sourceIndex], sourceIndex,
            targetBlock[^1], controller.Session!.Project.Id);
        if (afterPlan.Command is null || !SameParents(parentMap, ParentMap(
                afterPlan.ResultingConceptIds.Select(id => rows.Single(row => row.ConceptId == id)).ToArray())))
            throw new InvalidOperationException("El plan posterior al agrupador hermano cambió padres o no fue válido.");

        DragRowToPosition(window, rows[sourceIndex], rows[targetBlock[^1]], insertBefore: false);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, afterPlan.ResultingConceptIds, afterPlan.ResultingPersistedParentIds,
            "arrastre después del agrupador hermano");
        AssertBlockConsecutive(CurrentRows(window), sourceBlock.Select(index => rows[index].ConceptId).ToArray());
        AssertBlockConsecutive(CurrentRows(window), targetBlock.Select(index => rows[index].ConceptId).ToArray());
        if (!DictionaryEqual(totalsBefore, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("El arrastre posterior cambió los importes persistidos de agrupadores.");
        CheckTotals(controller);

        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("No cerró la sesión después del arrastre de agrupador.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000))
            throw new InvalidOperationException("No reabrió la copia tras el arrastre de agrupador.");
        AssertCommittedVisualAndParents(window, controller, afterPlan.ResultingConceptIds, afterPlan.ResultingPersistedParentIds,
            "reapertura del arrastre de agrupador");
        if (!DictionaryEqual(totalsBefore, AggregatorAmountsById(CurrentRows(window))))
            throw new InvalidOperationException("La reapertura no conservó los importes de los agrupadores.");
        CheckTotals(controller);

        var reopenedRows = CurrentRows(window);
        var targetIndexNow = Array.FindIndex(reopenedRows, row => row.ConceptId == targetId);
        var sourceIndexNow = Array.FindIndex(reopenedRows, row => row.ConceptId == sourceId);
        var beforePlan = RowReorderPlanBuilder.Build(reopenedRows, [sourceIndexNow], sourceIndexNow,
            targetIndexNow, controller.Session!.Project.Id);
        if (beforePlan.Command is null
            || !SameParents(parentMap, ParentMap(beforePlan.ResultingConceptIds
                .Select(id => reopenedRows.Single(row => row.ConceptId == id)).ToArray())))
            throw new InvalidOperationException("El plan anterior al agrupador hermano cambió padres o no fue válido.");

        DragRowToPosition(window, reopenedRows[sourceIndexNow], reopenedRows[targetIndexNow],
            insertBefore: true);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, beforePlan.ResultingConceptIds, beforePlan.ResultingPersistedParentIds,
            "arrastre antes del agrupador hermano");
        AssertBlockConsecutive(CurrentRows(window), sourceBlock.Select(index => rows[index].ConceptId).ToArray());
        AssertBlockConsecutive(CurrentRows(window), targetBlock.Select(index => rows[index].ConceptId).ToArray());
        if (!DictionaryEqual(totalsBefore, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("El arrastre anterior cambió los importes persistidos de agrupadores.");
        CheckTotals(controller);
        if (!ReadOrder(controller.CopyPath!).SequenceEqual(beforePlan.ResultingConceptIds))
            throw new InvalidOperationException("SQLite no conservó el movimiento antes del agrupador destino.");
        Console.WriteLine($"[ OK ] Arrastre de agrupador {sourceBlock.Count} filas antes/después de hermano {targetBlock.Count}: "
            + "orden visual/SQLite, padres, bloque íntegro, totales y reapertura verificados.");
    }

    private static bool SameParents(
        IReadOnlyDictionary<int, int?> expected, IReadOnlyDictionary<int, int?> actual)
        => expected.Count == actual.Count
            && expected.All(pair => actual.TryGetValue(pair.Key, out var parent) && parent == pair.Value);

    private static void AssertCommittedVisualAndParents(
        MainWindow window, PocProjectController controller, IReadOnlyList<int> expectedOrder,
        IReadOnlyDictionary<int, int?> expectedParents, string stage)
    {
        var rows = CurrentRows(window);
        AssertOrder(rows, expectedOrder, stage);
        if (!ReadOrder(controller.CopyPath!).SequenceEqual(expectedOrder)
            || !SameParents(expectedParents, PersistedParentMap(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException($"{stage}: orden/padres de SQLite no coinciden.");
        AssertRenderedRowOrder(window, controller.CopyPath!, stage);
    }

    private static Dictionary<int, int?> PersistedParentMap(IReadOnlyList<PocBudgetRow> rows)
        => rows.ToDictionary(row => row.ConceptId, row => row.Concepto.PadreId);

    private static void DragRowToPosition(
        MainWindow window, PocBudgetRow origin, PocBudgetRow target, bool insertBefore,
        Action? afterRelease = null)
    {
        var start = PointForCell(window, origin, "Fila");
        var targetCenter = PointForCell(window, target, "Fila");
        var end = new Point(targetCenter.X, targetCenter.Y + (insertBefore ? -8 : 8));
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        var expectedLabel = insertBefore
            ? "Insertar antes"
            : !origin.Concepto.EsAgrupador && target.Concepto.EsAgrupador
                ? "Insertar como primer hijo"
                : origin.Concepto.EsAgrupador && target.Concepto.EsAgrupador
                    ? "Después del bloque"
                    : "Insertar después";
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != expectedLabel)
            throw new InvalidOperationException($"El indicador de destino no mostró «{expectedLabel}».");
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
        afterRelease?.Invoke();
    }

    private static void CheckDragSelectionShapes(MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var origin = -1;
        var target = -1;
        RowReorderPlanBuilder.Plan? plan = null;
        int[] selected = [];
        var insertBefore = false;
        for (var i = 0; i + 1 < rows.Length && plan?.Command is null; i++)
        {
            var block = BudgetGridInteractionService.BuildRowDragBlock(i, [i, i + 1], hierarchy);
            if (!block.IsValid || !block.IsMultiSelection)
                continue;
            for (var j = 0; j < rows.Length; j++)
            {
                var before = j < block.FirstRow;
                var after = j > block.LastRow;
                if (!before && !after)
                    continue;
                var candidate = RowReorderPlanBuilder.Build(rows, [i, i + 1], i, j,
                    controller.Session!.Project.Id);
                if (candidate.Command is null
                    || !SameParents(ParentMap(rows), ParentMap(candidate.ResultingConceptIds
                        .Select(id => rows.Single(row => row.ConceptId == id)).ToArray())))
                    continue;
                origin = i;
                target = j;
                insertBefore = before;
                plan = candidate;
                selected = [i, i + 1];
                break;
            }
        }

        if (plan?.Command is null)
            throw new InvalidOperationException("El fixture no ofrece una selección completa contigua y un destino jerárquicamente seguro para arrastrarla.");
        window.SeleccionarFilaCompleta(rows[selected[0]].ConceptId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(rows[selected[1]].ConceptId, extender: true, alternar: false);
        var sourceBlockIds = plan.Block.Rows.Select(index => rows[index].ConceptId).ToArray();
        var expectedParents = plan.ResultingPersistedParentIds;
        DragRowToPosition(window, rows[origin], rows[target], insertBefore);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, plan.ResultingConceptIds, expectedParents,
            "multi-selección contigua por arrastre");
        AssertBlockConsecutive(CurrentRows(window), sourceBlockIds);

        rows = CurrentRows(window);
        hierarchy = BuildHierarchy(rows);
        var originIndex = -1;
        var otherIndex = -1;
        for (var i = 1; i + 1 < rows.Length && originIndex < 0; i++)
        {
            if (rows[i].Concepto.EsAgrupador || rows[i + 1].Concepto.EsAgrupador)
                continue;
            for (var other = 0; other < rows.Length; other++)
            {
                if (Math.Abs(other - i) <= 1)
                    continue;
                var block = BudgetGridInteractionService.BuildRowDragBlock(i, [other, i], hierarchy);
                var candidate = RowReorderPlanBuilder.Build(rows, [other, i], i, i + 1,
                    controller.Session!.Project.Id);
                if (block.OriginRow == i && !block.IsMultiSelection
                    && candidate.Command is not null
                    && SameParents(ParentMap(rows), ParentMap(candidate.ResultingConceptIds
                        .Select(id => rows.Single(row => row.ConceptId == id)).ToArray())))
                {
                    originIndex = i;
                    otherIndex = other;
                    plan = candidate;
                    break;
                }
            }
        }
        if (originIndex < 0 || plan?.Command is null)
            throw new InvalidOperationException("El fixture no ofrece origen interior para selección discontinua por arrastre.");

        var untouchedId = rows[otherIndex].ConceptId;
        var beforeIds = rows.Select(row => row.ConceptId).ToArray();
        expectedParents = plan.ResultingPersistedParentIds;
        window.SeleccionarFilaCompleta(untouchedId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(rows[originIndex].ConceptId, extender: false, alternar: true);
        DragRowToPosition(window, rows[originIndex], rows[originIndex + 1], insertBefore: false);
        WaitForRowWrite(window);
        var final = CurrentRows(window);
        AssertCommittedVisualAndParents(window, controller, plan.ResultingConceptIds, expectedParents,
            "selección discontinua por arrastre");
        if (final.Single(row => row.ConceptId == untouchedId).Concepto.Orden
            != beforeIds.ToList().IndexOf(untouchedId))
            throw new InvalidOperationException("La selección discontinua arrastró la fila ajena al origen.");
        Console.WriteLine("[ OK ] Arrastre multi-contiguo completo y selección discontinua degradada al origen; orden visual/SQLite y padres verificados.");
    }

    private static void DragBlockAfterLastVisibleBudgetRow(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        IReadOnlyDictionary<int, int?> parents = RowReorderPlanBuilder.GetParentIds(rows);
        RowReorderPlanBuilder.Plan? plan = null;
        var originIndex = -1;
        for (var i = rows.Length - 2; i >= 0; i--)
        {
            var block = BudgetGridInteractionService.BuildRowDragBlock(i, [i], hierarchy);
            if (!block.IsValid || block.LastRow >= rows.Length - 1)
                continue;
            var candidate = RowReorderPlanBuilder.Build(rows, [i], i, rows.Length - 1,
                controller.Session!.Project.Id);
            if (candidate.Command is null
                || !SameParents(parents, ParentMap(candidate.ResultingConceptIds
                    .Select(id => rows.Single(row => row.ConceptId == id)).ToArray())))
                continue;
            plan = candidate;
            originIndex = i;
            break;
        }

        if (plan?.Command is null)
        {
            Console.WriteLine("[ SKIP ] El fixture no permite poner un bloque después de la última fila sin cambiar padres.");
            return;
        }

        window.GridPresupuesto.ScrollIntoView(rows[^1], window.GridPresupuesto.Columns.FirstOrDefault());
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        DragRowToPosition(window, rows[originIndex], rows[^1], insertBefore: false);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, plan.ResultingConceptIds, plan.ResultingPersistedParentIds,
            "destino después de la última fila visible");
        var ids = CurrentRows(window).Select(row => row.ConceptId).ToArray();
        var sourceBlock = plan.Block.Rows.Select(index => rows[index].ConceptId).ToArray();
        if (!ids.TakeLast(sourceBlock.Length).SequenceEqual(sourceBlock)
            || !ReadOrder(controller.CopyPath!).TakeLast(sourceBlock.Length).SequenceEqual(sourceBlock))
            throw new InvalidOperationException("Soltar bajo la última fila no dejó el bloque al final de SQLite/VM.");
        Console.WriteLine("[ OK ] Destino final dentro del viewport: indicador después y bloque íntegro al final.");
    }

    private static void ReproduceConceptOneRepeatedMoves(
        MainWindow window, PocProjectController controller)
    {
        var startRows = CurrentRows(window);
        var conceptOne = startRows.SingleOrDefault(row => row.Clave == "1" && !row.Concepto.EsAgrupador)
            ?? throw new InvalidOperationException("El fixture no contiene el concepto clave 1.");
        var index = Array.IndexOf(startRows, conceptOne);
        if (index < 0 || index + 1 >= startRows.Length || startRows[index + 1].Clave != "2"
            || BudgetHierarchyService.FindParentIndex(BuildHierarchy(startRows), index)
                != BudgetHierarchyService.FindParentIndex(BuildHierarchy(startRows), index + 1))
            throw new InvalidOperationException("Los conceptos 1 y 2 no son hermanos adyacentes; no se puede reproducir el caso aislando la jerarquía.");

        var parent = BudgetHierarchyService.FindParentIndex(BuildHierarchy(startRows), index);
        var parentId = parent >= 0 ? startRows[parent].ConceptId : -1;
        var totalsBefore = AggregatorTotalsById(startRows);
        var expectedDatabase = ReadOrder(controller.CopyPath!);
        var originalIdOrder = startRows.Select(row => row.ConceptId).ToArray();
        var visualOrderFailures = new List<string>();
        window.GridPresupuesto.SelectedItem = conceptOne;
        window.GridPresupuesto.CurrentColumn = window.GridPresupuesto.Columns
            .First(column => column.Header?.ToString() == "Clave");

        for (var repetition = 1; repetition <= 3; repetition++)
        {
            var currentRows = CurrentRows(window);
            var currentIndex = Array.FindIndex(currentRows, row => row.ConceptId == conceptOne.ConceptId);
            window.SeleccionarFilaCompleta(conceptOne.ConceptId, extender: false, alternar: false);
            var point = PointForCell(window, conceptOne, "Fila");
            window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
            window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitForRowWrite(window);

            var persisted = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
            var databaseOrder = ReadOrder(controller.CopyPath!);
            expectedDatabase = expectedDatabase.Where(id => id != conceptOne.ConceptId)
                .Take(currentIndex + 1)
                .Concat([conceptOne.ConceptId])
                .Concat(expectedDatabase.Where(id => id != conceptOne.ConceptId).Skip(currentIndex + 1))
                .ToArray();
            if (!persisted.Select(row => row.ConceptId).SequenceEqual(expectedDatabase)
                || !databaseOrder.SequenceEqual(expectedDatabase))
                throw new InvalidOperationException($"Movimiento {repetition}: orden de VM/SQLite no coincide con el desplazamiento esperado.");
            CaptureRenderedRowOrderFailure(window, controller.CopyPath!,
                $"movimiento {repetition} abajo", visualOrderFailures);

            var renderedOne = window.LeerTextoCeldaRenderizada(conceptOne.ConceptId, "Clave");
            var renderedTwo = window.LeerTextoCeldaRenderizada(startRows.Single(row => row.Clave == "2").ConceptId, "Clave");
            if (renderedOne != "1" || renderedTwo != "2")
                throw new InvalidOperationException($"Movimiento {repetition}: texto renderizado incorrecto para conceptos 1/2 ({renderedOne}/{renderedTwo}).");
            var totalsAfter = AggregatorTotalsById(persisted);
            if (!DictionaryEqual(totalsBefore, totalsAfter))
                throw new InvalidOperationException($"Movimiento {repetition}: mover 1 dentro de sus hermanos alteró importes de agrupadores.");

            window.BtnMoverFilaArriba.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitForRowWrite(window);
            expectedDatabase = originalIdOrder.ToArray();
            var restored = CurrentRows(window);
            if (!restored.Select(row => row.ConceptId).SequenceEqual(expectedDatabase)
                || !ReadOrder(controller.CopyPath!).SequenceEqual(expectedDatabase))
                throw new InvalidOperationException($"Movimiento {repetition}: Mover arriba no restauró orden/SQLite.");
            CaptureRenderedRowOrderFailure(window, controller.CopyPath!,
                $"movimiento {repetition} arriba", visualOrderFailures);
            if (!DictionaryEqual(totalsBefore, AggregatorTotalsById(restored)))
                throw new InvalidOperationException($"Movimiento {repetition}: restaurar 1 alteró importes de agrupadores.");
        }

        if (visualOrderFailures.Count > 0)
            throw new InvalidOperationException("Fallo de orden visual DataGridRow:\n"
                + string.Join("\n", visualOrderFailures));
        Console.WriteLine($"[ OK ] Reproducción concepto 1↓/↑ ×3: VM, IDs de orden, SQLite y textos renderizados coinciden; "
            + $"agrupador {parentId} y sus importes permanecen iguales. Las celdas no activan la selección de fila.");
    }

    private static void MoveContiguousAggregatorBlockAndReopen(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var candidate = -1;
        var moveUp = false;
        IReadOnlyList<int> expectedBlock = [];
        var selectedIndexes = Array.Empty<int>();
        for (var i = 0; i + 1 < rows.Length; i++)
        {
            if (!rows[i].Concepto.EsAgrupador || i + 1 >= rows.Length - 1)
                continue;
            var block = BudgetGridInteractionService.BuildRowDragBlock(i, [i, i + 1], hierarchy);
            var descendants = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, i);
            var hasNestedAggregator = descendants.Skip(1).Any(index => rows[index].Concepto.EsAgrupador);
            if (!block.IsValid || block.Rows.Count < 2)
                continue;
            if (hasNestedAggregator)
            {
                if (block.LastRow < rows.Length - 1)
                {
                    candidate = i;
                    moveUp = false;
                }
                else if (block.FirstRow > 0)
                {
                    candidate = i;
                    moveUp = true;
                }
                if (candidate >= 0)
                {
                    expectedBlock = block.Rows;
                    selectedIndexes = [i, i + 1];
                    break;
                }
            }
            else if (candidate < 0 && block.LastRow < rows.Length - 1)
            {
                candidate = i;
                moveUp = false;
                expectedBlock = block.Rows;
                selectedIndexes = [i, i + 1];
            }
        }
        if (candidate < 0)
            throw new InvalidOperationException("El fixture no ofrece agrupador con descendencia movible y un destino posterior.");

        var selectedIds = selectedIndexes.Select(index => rows[index].ConceptId).ToArray();
        var originalOrder = rows.Select(row => row.ConceptId).ToArray();
        var originalParents = ParentMap(rows);
        window.SeleccionarFilaCompleta(selectedIds[0], extender: false, alternar: false);
        window.SeleccionarFilaCompleta(selectedIds[1], extender: true, alternar: false);
        if (!window.FilasSeleccionadas.ToHashSet().SetEquals(selectedIds))
            throw new InvalidOperationException("La UI no conservó la selección contigua agrupador/hijo.");

        var plan = RowReorderPlanBuilder.BuildAdjacentMove(rows, selectedIndexes, candidate,
            moveUp, controller.Session!.Project.Id);
        if (plan?.Command is null || !plan.Block.Rows.SequenceEqual(expectedBlock)
            || plan.Block.Rows.Distinct().Count() != plan.Block.Rows.Count)
            throw new InvalidOperationException("El comando UI no coincide con el bloque jerárquico canónico.");

        (moveUp ? window.BtnMoverFilaArriba : window.BtnMoverFilaAbajo)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        var persisted = CurrentRows(window);
        AssertOrder(persisted, plan.ResultingConceptIds, "movimiento del agrupador");
        AssertBlockConsecutive(persisted, expectedBlock.Select(index => rows[index].ConceptId).ToArray());
        if (!ParentMap(persisted).OrderBy(pair => pair.Key).SequenceEqual(
                originalParents.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("El movimiento del agrupador alteró padres persistidos.");
        CheckTotals(controller);
        Console.WriteLine($"[ OK ] Botón Mover abajo reordenó bloque contiguo de {expectedBlock.Count} filas"
            .Replace("Mover abajo", moveUp ? "Mover arriba" : "Mover abajo")
            + (expectedBlock.Any(index => rows[index].Concepto.EsAgrupador && index != candidate)
                ? " con agrupador anidado." : " con descendencia."));

        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("La sesión no cerró antes de comprobar la reapertura.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000))
            throw new InvalidOperationException("La ventana no reabrió la copia.");
        AssertOrder(CurrentRows(window), plan.ResultingConceptIds, "orden tras reapertura UI");
        CheckTotals(controller);
        Console.WriteLine("[ OK ] IDs/Orden y totales de agrupadores confirmados de nuevo tras reabrir.");

        var movedRows = CurrentRows(window);
        var movedRoot = movedRows.Single(row => row.ConceptId == rows[candidate].ConceptId);
        window.SeleccionarFilaCompleta(movedRoot.ConceptId, extender: false, alternar: false);
        (moveUp ? window.BtnMoverFilaAbajo : window.BtnMoverFilaArriba)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        var reversedOrder = CurrentRows(window).Select(row => row.ConceptId).ToArray();
        if (!reversedOrder.SequenceEqual(originalOrder))
            throw new InvalidOperationException("Orden incorrecto en movimiento inverso: "
                + $"esperado=[{string.Join(",", originalOrder)}], actual=[{string.Join(",", reversedOrder)}].");
        if (!ParentMap(CurrentRows(window)).OrderBy(pair => pair.Key).SequenceEqual(
                originalParents.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("El movimiento inverso no restauró los padres originales.");
        CheckTotals(controller);
        Console.WriteLine("[ OK ] Botón inverso restauró orden, padres y totales SQLite.");
    }

    private static void CheckBoundaries(MainWindow window, PocProjectController controller)
    {
        var before = CurrentRows(window).Select(row => row.ConceptId).ToArray();
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var firstBlock = BudgetGridInteractionService.BuildRowDragBlock(0, [0], hierarchy);
        var nestedInFirstBlock = firstBlock.Rows.Skip(1)
            .Any(index => rows[index].Concepto.EsAgrupador);
        if (nestedInFirstBlock && firstBlock.Rows.Count != rows.Length)
            throw new InvalidOperationException("El agrupador raíz no incluyó toda la jerarquía anidada.");

        window.SeleccionarFilaCompleta(rows[0].ConceptId, extender: false, alternar: false);
        window.BtnMoverFilaArriba.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.ReordenamientoFilasOcupado)
            WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), before, "límite superior");
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.ReordenamientoFilasOcupado)
            WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), before, "bloque jerárquico que ocupa todo el presupuesto");

        rows = CurrentRows(window);
        var last = rows[^1];
        window.SeleccionarFilaCompleta(last.ConceptId, extender: false, alternar: false);
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (window.ReordenamientoFilasOcupado)
            WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), before, "límite inferior");

        rows = CurrentRows(window);
        var contentHierarchy = BuildHierarchy(rows);
        var adjacentOrigin = -1;
        RowReorderPlanBuilder.Plan? adjacentPlan = null;
        for (var index = 0; index < rows.Length - 1; index++)
        {
            var block = BudgetGridInteractionService.BuildRowDragBlock(index, [index], contentHierarchy);
            if (block.LastRow != rows.Length - 2)
                continue;
            var plan = RowReorderPlanBuilder.Build(rows, [index], index,
                rows.Length - 1, controller.Session!.Project.Id);
            if (plan.Command is not null)
            {
                adjacentOrigin = index;
                adjacentPlan = plan;
                break;
            }
        }
        if (adjacentOrigin < 0)
        {
            var added = controller.AddConceptAtEnd();
            if (!added.IsCommitted || !window.RefrescarFilas())
                throw new InvalidOperationException("No se pudo sembrar una fila temporal para probar el destino final adyacente.");
            rows = CurrentRows(window);
            contentHierarchy = BuildHierarchy(rows);
            for (var index = 0; index < rows.Length - 1; index++)
            {
                var block = BudgetGridInteractionService.BuildRowDragBlock(index, [index], contentHierarchy);
                if (block.LastRow != rows.Length - 2)
                    continue;
                var plan = RowReorderPlanBuilder.Build(rows, [index], index,
                    rows.Length - 1, controller.Session!.Project.Id);
                if (plan.Command is not null)
                {
                    adjacentOrigin = index;
                    adjacentPlan = plan;
                    break;
                }
            }
        }
        if (adjacentOrigin < 0 || adjacentPlan?.Command is null)
            throw new InvalidOperationException("No se encontró un bloque inmediatamente anterior al final.");
        window.SeleccionarFilaCompleta(rows[adjacentOrigin].ConceptId, extender: false, alternar: false);
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        var movedToEnd = CurrentRows(window);
        AssertOrder(movedToEnd, adjacentPlan.ResultingConceptIds, "movimiento hasta el final");
        AssertBlockConsecutive(movedToEnd,
            adjacentPlan.Block.Rows.Select(index => rows[index].ConceptId).ToArray());
        if (!adjacentPlan.Block.Rows.Select(index => rows[index].ConceptId)
            .SequenceEqual(movedToEnd.TakeLast(adjacentPlan.Block.Rows.Count).Select(row => row.ConceptId)))
            throw new InvalidOperationException("El bloque adyacente no llegó al final completo.");
        Console.WriteLine(nestedInFirstBlock
            ? "[ OK ] La raíz anidada ocupa todo el presupuesto (no-op); bloque adyacente llegó al final completo y el último bloque no se dividió."
            : "[ OK ] Límites no-op y bloque adyacente al final completo verificados.");
    }

    private static void CheckDiscontinuousSelectionDegradesToOrigin(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var origin = Enumerable.Range(2, Math.Max(0, rows.Length - 3))
            .FirstOrDefault(index => !rows[index].Concepto.EsAgrupador, -1);
        if (origin < 0)
            throw new InvalidOperationException("No hay fila origen interior para selección discontinua.");
        var other = origin - 2;
        var hierarchy = BuildHierarchy(rows);
        var expectedBlock = BudgetGridInteractionService.BuildRowDragBlock(origin, [other, origin], hierarchy);
        if (expectedBlock.IsMultiSelection || expectedBlock.OriginRow != origin)
            throw new InvalidOperationException("La selección discontinua no degradó al origen no primero.");

        window.SeleccionarFilaCompleta(rows[other].ConceptId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(rows[origin].ConceptId, extender: false, alternar: true);
        if (window.FilasSeleccionadas.Count != 2)
            throw new InvalidOperationException("La UI no mantuvo la selección discontinua antes del movimiento.");
        var plan = RowReorderPlanBuilder.Build(rows, [other, origin], origin,
            Math.Min(rows.Length - 1, expectedBlock.LastRow + 1), controller.Session!.Project.Id);
        if (plan.Command is null || !plan.Block.Rows.SequenceEqual(expectedBlock.Rows))
            throw new InvalidOperationException("Plan discontinuo no degradó al origen seleccionado más reciente.");
        var before = rows.Select(row => row.ConceptId).ToArray();
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), plan.ResultingConceptIds, "selección discontinua");
        var moved = plan.Block.Rows.Select(index => before[index]).ToHashSet();
        if (moved.Contains(rows[other].ConceptId) || !moved.Contains(rows[origin].ConceptId))
            throw new InvalidOperationException("El movimiento discontinuo no conservó la fila origen correcta.");
        Console.WriteLine("[ OK ] Selección discontinua con origen no primero movió solo el bloque del origen.");
    }

    private static void CheckDiscontinuousAggregatorSelection(
        MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var origin = -1;
        RowReorderPlanBuilder.Plan? expected = null;
        for (var i = 0; i < rows.Length; i++)
        {
            if (!rows[i].Concepto.EsAgrupador)
                continue;
            var other = Enumerable.Range(0, rows.Length)
                .FirstOrDefault(index => Math.Abs(index - i) > 1
                    && !BudgetHierarchyService.CollectHierarchicalBlock(BuildHierarchy(rows), i).Contains(index),
                    -1);
            if (other < 0)
                continue;
            var candidate = RowReorderPlanBuilder.BuildAdjacentMove(rows, [i, other], i,
                up: false, controller.Session!.Project.Id);
            if (candidate?.Command is not null)
            {
                origin = i;
                expected = candidate;
                break;
            }
        }
        if (origin < 0 || expected?.Command is null)
            throw new InvalidOperationException("No hay agrupador con movimiento abajo para probar selección dispersa.");

        var otherIndex = Enumerable.Range(0, rows.Length)
            .First(index => Math.Abs(index - origin) > 1
                && !expected.Block.Rows.Contains(index));
        var before = rows.Select(row => row.ConceptId).ToArray();
        window.SeleccionarFilaCompleta(rows[otherIndex].ConceptId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(rows[origin].ConceptId, extender: false, alternar: true);
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        var moved = CurrentRows(window);
        AssertOrder(moved, expected.ResultingConceptIds, "selección dispersa con origen agrupador");
        AssertBlockConsecutive(moved, expected.Block.Rows.Select(index => rows[index].ConceptId).ToArray());
        window.SeleccionarFilaCompleta(rows[origin].ConceptId, extender: false, alternar: false);
        window.BtnMoverFilaArriba.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), before, "restauración de agrupador tras selección dispersa");
        Console.WriteLine("[ OK ] Selección dispersa degradó al agrupador origen y movió/restauró su bloque completo.");
    }

    private static void CheckStaleConflictRefreshesWindow(MainWindow window, PocProjectController controller)
    {
        var staleRows = CurrentRows(window);
        var hierarchy = BuildHierarchy(staleRows);
        var index = Enumerable.Range(0, staleRows.Length - 1)
            .FirstOrDefault(i => !staleRows[i].Concepto.EsAgrupador
                && !staleRows[i + 1].Concepto.EsAgrupador, -1);
        if (index < 0)
            throw new InvalidOperationException("No hay conceptos para preparar conflicto stale.");

        var concurrentPlan = RowReorderPlanBuilder.Build(staleRows, [index], index,
            index + 1, controller.Session!.Project.Id);
        if (concurrentPlan.Command is null)
            throw new InvalidOperationException("No se pudo preparar movimiento concurrente para stale.");
        var concurrent = BudgetPersistenceService.ExecuteReorderCommand(
            new ProjectDbContextFactory(), controller.CopyPath!, concurrentPlan.Command);
        if (!concurrent.IsCommitted)
            throw new InvalidOperationException($"La preparación concurrente no confirmó: {concurrent.Status}.");
        var externalOrder = controller.LoadRows().OrderBy(row => row.Concepto.Orden)
            .Select(row => row.ConceptId).ToArray();

        var staleOrigin = -1;
        for (var candidate = 0; candidate < staleRows.Length; candidate++)
        {
            var block = BudgetGridInteractionService.BuildRowDragBlock(candidate, [candidate], hierarchy);
            var drop = Math.Min(staleRows.Length - 1, block.LastRow + 1);
            var candidatePlan = RowReorderPlanBuilder.Build(staleRows, [candidate], candidate, drop,
                controller.Session!.Project.Id);
            if (candidatePlan.Command is not null)
            {
                staleOrigin = candidate;
                break;
            }
        }
        if (staleOrigin < 0)
            throw new InvalidOperationException("No hay una fila con un movimiento abajo disponible para simular stale.");
        var staleBlock = BudgetGridInteractionService.BuildRowDragBlock(staleOrigin, [staleOrigin], hierarchy);
        var staleTargetIndex = staleBlock.LastRow + 1;
        if (staleTargetIndex >= staleRows.Length)
            throw new InvalidOperationException("No quedó una fila visible para simular el destino stale por arrastre.");
        DragRowToPosition(window, staleRows[staleOrigin], staleRows[staleTargetIndex], insertBefore: false);
        WaitForRowWrite(window);
        AssertOrder(CurrentRows(window), externalOrder, "reconciliación después de stale");
        var loggedConflict = ((IEnumerable<string>)window.ListLog.ItemsSource!)
            .Any(message => message.Contains("no se guardó porque las filas cambiaron", StringComparison.OrdinalIgnoreCase));
        if (!loggedConflict)
            throw new InvalidOperationException("La UI no informó el conflicto stale ni la recarga.");
        Console.WriteLine("[ OK ] Conflicto stale recargó el orden externo confirmado, sin reintentar.");
    }

    private static BudgetHierarchyRow[] BuildHierarchy(IReadOnlyList<PocBudgetRow> rows)
        => rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
            IsConcept = !row.Concepto.EsAgrupador,
            HasContent = row.ConceptId > 0,
            Importe = row.Concepto.ImporteTotal
        }).ToArray();

    private static Dictionary<int, int?> ParentMap(IReadOnlyList<PocBudgetRow> rows)
    {
        var hierarchy = BuildHierarchy(rows);
        return rows.Select((row, index) =>
        {
            var parent = BudgetHierarchyService.FindParentIndex(hierarchy, index);
            return new KeyValuePair<int, int?>(row.ConceptId,
                parent >= 0 ? rows[parent].ConceptId : null);
        }).ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    private static PocBudgetRow[] CurrentRows(MainWindow window)
        => window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
            .OrderBy(row => row.Concepto.Orden).ToArray();

    private static void AssertOrder(
        IReadOnlyList<PocBudgetRow> rows, IReadOnlyList<int> expected, string stage)
    {
        var actual = rows.OrderBy(row => row.Concepto.Orden).Select(row => row.ConceptId);
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"Orden incorrecto en {stage}.");
    }

    private static void AssertBlockConsecutive(IReadOnlyList<PocBudgetRow> rows, IReadOnlyList<int> blockIds)
    {
        var ids = rows.OrderBy(row => row.Concepto.Orden).Select(row => row.ConceptId).ToArray();
        var indexes = blockIds.Select(id => Array.IndexOf(ids, id)).Order().ToArray();
        if (indexes.Any(index => index < 0)
            || indexes[^1] - indexes[0] + 1 != indexes.Length)
            throw new InvalidOperationException("El bloque del agrupador quedó dividido en el orden persistido.");
    }

    private static void CheckTotals(PocProjectController controller)
    {
        var displays = controller.LoadDisplays();
        var hierarchy = displays.Select((display, index) =>
        {
            var concept = !display.Concepto.EsAgrupador;
            var tipo = concept ? "Concepto" : display.Concepto.Nivel switch
            {
                0 => "Capitulo",
                1 => "Subcapitulo",
                2 => "Nivel 1",
                3 => "Nivel 2",
                _ => "Nivel 3"
            };
            var amount = display.ValuesByInternalName.TryGetValue("Importe", out var value)
                && decimal.TryParse(value?.ToString(), System.Globalization.NumberStyles.Currency,
                    System.Globalization.CultureInfo.CurrentCulture, out var parsed)
                ? parsed : display.Concepto.ImporteTotal;
            return new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = tipo,
                IsConcept = concept,
                HasContent = display.Concepto.Id > 0,
                Importe = amount
            };
        }).ToArray();
        var totals = BudgetHierarchyService.CalculateAggregatorTotals(hierarchy);
        foreach (var pair in totals)
        {
            var value = displays[pair.Key].ValuesByInternalName["Importe"];
            if (!decimal.TryParse(value?.ToString(), System.Globalization.NumberStyles.Currency,
                    System.Globalization.CultureInfo.CurrentCulture, out var actual)
                || actual != pair.Value)
                throw new InvalidOperationException($"Total del agrupador {displays[pair.Key].Concepto.Id} no coincide.");
        }
    }

    private static Dictionary<int, (int Order, decimal Amount, string DisplayAmount)> AggregatorTotalsById(
        IReadOnlyList<PocBudgetRow> rows)
        => rows.Where(row => row.Concepto.EsAgrupador)
            .ToDictionary(row => row.ConceptId,
                row => (row.Concepto.Orden, row.Concepto.ImporteTotal, row.Importe));

    private static Dictionary<int, decimal> AggregatorAmountsById(IReadOnlyList<PocBudgetRow> rows)
        => rows.Where(row => row.Concepto.EsAgrupador)
            .ToDictionary(row => row.ConceptId, row => row.Concepto.ImporteTotal);

    private static bool DictionaryEqual<TKey, TValue>(
        IReadOnlyDictionary<TKey, TValue> left, IReadOnlyDictionary<TKey, TValue> right)
        where TKey : notnull
        => left.Count == right.Count && left.All(pair =>
            right.TryGetValue(pair.Key, out var value)
            && EqualityComparer<TValue>.Default.Equals(pair.Value, value));

    private static int[] ReadOrder(string path)
    {
        using var context = new ProjectDbContextFactory().CreateReadOnly(path);
        return context.ConceptosPresupuesto.OrderBy(row => row.Orden).ThenBy(row => row.Id)
            .Select(row => row.Id).ToArray();
    }

    private static void AssertRenderedRowOrder(MainWindow window, string databasePath, string stage)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        var itemIds = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
            .Select(row => row.ConceptId).ToArray();
        var rendered = window.GridPresupuesto.GetVisualDescendants()
            .OfType<DataGridRow>()
            .Where(row => row.DataContext is PocBudgetRow)
            .Select(row => new
            {
                Id = ((PocBudgetRow)row.DataContext!).ConceptId,
                Y = OffsetToTopLevel(row, window).Y + row.Bounds.Height / 2
            })
            .Where(row => double.IsFinite(row.Y))
            .OrderBy(row => row.Y)
            .ToArray();
        if (rendered.Length < 2)
            throw new InvalidOperationException($"{stage}: la grilla no tiene dos DataGridRow renderizadas para medir.");

        var renderedIds = rendered.Select(row => row.Id).ToArray();
        var renderedSet = renderedIds.ToHashSet();
        var itemVisibleOrder = itemIds.Where(renderedSet.Contains).ToArray();
        var databaseVisibleOrder = ReadOrder(databasePath).Where(renderedSet.Contains).ToArray();
        if (renderedIds.Distinct().Count() != renderedIds.Length
            || !renderedIds.SequenceEqual(itemVisibleOrder)
            || !renderedIds.SequenceEqual(databaseVisibleOrder))
        {
            var positions = string.Join(", ", rendered.Select(row => $"{row.Id}@Y={row.Y:0.##}"));
            throw new InvalidOperationException(
                $"{stage}: orden visual DataGridRow no coincide con ItemsSource/SQLite. " +
                $"Visual=[{string.Join(",", renderedIds)}], ItemsSource=[{string.Join(",", itemVisibleOrder)}], " +
                $"SQLite=[{string.Join(",", databaseVisibleOrder)}], posiciones=[{positions}].");
        }
    }

    private static void CaptureRenderedRowOrderFailure(
        MainWindow window, string databasePath, string stage, ICollection<string> failures)
    {
        try
        {
            AssertRenderedRowOrder(window, databasePath, stage);
        }
        catch (InvalidOperationException exception)
        {
            failures.Add(exception.Message);
            Console.WriteLine($"[ FAIL ] {exception.Message}");
        }
    }

    private static Avalonia.Point PointForCell(MainWindow window, PocBudgetRow row, string headerName)
    {
        var grid = window.GridPresupuesto;
        var header = grid.GetVisualDescendants().OfType<DataGridColumnHeader>()
            .First(control => control.Content?.ToString() == headerName);
        var headerOrigin = OffsetToTopLevel(header, window);
        var cell = grid.GetVisualDescendants().OfType<DataGridCell>()
            .First(control => ReferenceEquals(control.DataContext, row)
                && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2 >= headerOrigin.X
                && OffsetToTopLevel(control, window).X + control.Bounds.Width / 2
                    <= headerOrigin.X + header.Bounds.Width);
        var origin = OffsetToTopLevel(cell, window);
        return new(headerOrigin.X + header.Bounds.Width / 2,
            origin.Y + cell.Bounds.Height / 2);
    }

    private static Avalonia.Point OffsetToTopLevel(Visual visual, Visual topLevel)
    {
        var offset = new Avalonia.Point();
        Visual? current = visual;
        while (current is not null && current != topLevel)
        {
            offset += current.Bounds.Position;
            current = current.GetVisualParent();
        }
        return current == topLevel ? offset : new Avalonia.Point(double.NaN, double.NaN);
    }

    private static void WaitForRowWrite(MainWindow window)
    {
        if (!WaitUntil(() => !window.ReordenamientoFilasOcupado, 15_000))
            throw new InvalidOperationException("La operación del botón no terminó.");
        Dispatcher.UIThread.RunJobs();
    }

    private static bool WaitUntil(Func<bool> condition, int timeoutMilliseconds)
    {
        var start = Environment.TickCount64;
        while (Environment.TickCount64 - start < timeoutMilliseconds)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
                return true;
            Thread.Sleep(15);
        }
        Dispatcher.UIThread.RunJobs();
        return condition();
    }

    private static string? GetOption(string[] args, string option)
    {
        for (var i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals(option, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }
}
