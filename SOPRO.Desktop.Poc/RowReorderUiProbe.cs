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
            MoveContiguousAggregatorBlockAndReopen(window, controller);
            CheckBoundaries(window, controller);
            CheckDiscontinuousSelectionDegradesToOrigin(window, controller);
            CheckDiscontinuousAggregatorSelection(window, controller);
            CheckStaleConflictRefreshesWindow(window, controller);
            TypeChangeScenarioProbe.RunCase(workspace);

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
        AssertOrder(CurrentRows(window), originalOrder, "movimiento inverso");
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
        window.SeleccionarFilaCompleta(staleRows[staleOrigin].ConceptId, extender: false, alternar: false);
        window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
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

    private static Dictionary<int, int> ParentMap(IReadOnlyList<PocBudgetRow> rows)
    {
        var hierarchy = BuildHierarchy(rows);
        return rows.Select((row, index) =>
        {
            var parent = BudgetHierarchyService.FindParentIndex(hierarchy, index);
            return new KeyValuePair<int, int>(row.ConceptId,
                parent >= 0 ? rows[parent].ConceptId : 0);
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
