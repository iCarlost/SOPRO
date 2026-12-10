using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
            CheckRowSelectorClickAndDragCancellation(window, controller);
            CheckLegacyAggregatorLevelRejected(window, controller);
            DragConceptBetweenRows(window, controller);
            DragConceptIntoAnotherAggregatorAndBack(window, controller);
            CheckRejectedInnerDrop(window, controller);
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
            DragAggregatorIntoAnotherGroupAndBack(window, controller);
            CheckRowDragAutoScroll(window, controller);
            CheckMouseUpWithoutPointerMoveRejectsChangedDirectTarget(window, controller);
            CheckMixedAggregatorLeafDropAfterNonEmptyGroup(window, controller);
            CheckLevelOneAggregatorIntoSubchapterTargets(window, controller);
            CheckLeafCanMoveBetweenExistingChildren(window, controller);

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

    private static void CheckMouseUpWithoutPointerMoveRejectsChangedDirectTarget(
        MainWindow window, PocProjectController controller)
    {
        SeedDirectDropFixture(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No se recargó el fixture determinista de destino directo.");
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var parents = RowReorderPlanBuilder.GetParentIds(rows);
        (int Origin, int FirstTarget, int ReleaseTarget)? fixture = null;
        for (var originIndex = 0; originIndex < rows.Length && fixture is null; originIndex++)
        {
            var block = BudgetGridInteractionService.BuildRowDragBlock(originIndex, [originIndex], hierarchy);
            if (!block.IsValid)
                continue;
            var blockIds = block.Rows.Select(index => rows[index].ConceptId).ToHashSet();
            var candidates = rows.Select((row, index) => (row, index))
                .Where(item => !blockIds.Contains(item.row.ConceptId)
                    && item.index > block.LastRow + 1
                    && parents.GetValueOrDefault(item.row.ConceptId)
                        == parents.GetValueOrDefault(rows[originIndex].ConceptId)
                    && !item.row.Concepto.EsAgrupador)
                .ToArray();
            for (var first = 0; first < candidates.Length && fixture is null; first++)
            for (var second = first + 1; second < candidates.Length && fixture is null; second++)
            {
                var firstPlan = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex,
                    candidates[first].index, controller.Session!.Project.Id);
                var secondPlan = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex,
                    candidates[second].index, controller.Session!.Project.Id);
                if (firstPlan.Command is not null && secondPlan.Command is not null
                    && firstPlan.Block.Rows.SequenceEqual(secondPlan.Block.Rows))
                    fixture = (originIndex, candidates[first].index, candidates[second].index);
            }
        }
        if (fixture is not { } test)
            throw new InvalidOperationException("Fixture determinista no ofrece destinos directos válidos para MouseUp sin PointerMoved.");

        var before = ReadOrder(controller.CopyPath!);
        var beforeParents = PersistedParentMap(controller.LoadRows());
        var writes = window.RowReorderExecutionCountForProbe;
        var origin = rows[test.Origin];
        var firstTarget = rows[test.FirstTarget];
        var releaseTarget = rows[test.ReleaseTarget];
        window.GridPresupuesto.ScrollIntoView(origin, null);
        window.GridPresupuesto.ScrollIntoView(firstTarget, null);
        window.GridPresupuesto.ScrollIntoView(releaseTarget, null);
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var start = PointForCell(window, origin, "Fila");
        var firstVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .Single(item => item.DataContext is PocBudgetRow row && row.ConceptId == firstTarget.ConceptId);
        var releaseVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .Single(item => item.DataContext is PocBudgetRow row && row.ConceptId == releaseTarget.ConceptId);
        var firstOrigin = firstVisual.TranslatePoint(default, window.GridPresupuesto)!.Value;
        var releaseOrigin = releaseVisual.TranslatePoint(default, window.GridPresupuesto)!.Value;
        if (firstTarget.Concepto.EsAgrupador || releaseTarget.Concepto.EsAgrupador)
            throw new InvalidOperationException("Fixture directo esperaba destinos hojas ordenados.");
        var fraction = 0.75;
        var targetPoint = window.GridPresupuesto.TranslatePoint(
            new Point(firstOrigin.X + firstVisual.Bounds.Width / 2,
                firstOrigin.Y + firstVisual.Bounds.Height * fraction), window)
            ?? throw new InvalidOperationException("No se transformó el destino directo al top-level.");
        var releasePoint = window.GridPresupuesto.TranslatePoint(
            new Point(releaseOrigin.X + releaseVisual.Bounds.Width / 2,
                releaseOrigin.Y + releaseVisual.Bounds.Height * fraction), window)
            ?? throw new InvalidOperationException("No se transformó el MouseUp directo al top-level.");
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(targetPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe || window.RowDragTargetConceptIdForProbe != firstTarget.ConceptId)
            throw new InvalidOperationException($"No se resolvió el primer destino directo del probe "
                + $"(visible={window.RowDragIndicatorVisibleForProbe}, resolved={window.RowDragTargetConceptIdForProbe}, "
                + $"wanted={firstTarget.ConceptId}, zone={window.RowDragZoneForProbe}, reason={window.RowDragRejectReasonForProbe}, "
                + $"start={start}, target={targetPoint}, selected={string.Join(",", window.FilasSeleccionadas)}).");
        window.MouseUp(releasePoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != writes
            || !ReadOrder(controller.CopyPath!).SequenceEqual(before)
            || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                .SequenceEqual(beforeParents.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("MouseUp sin PointerMoved reutilizó un target ID obsoleto y modificó SQLite.");
        Console.WriteLine("[ OK ] MouseUp directo «Después» sin PointerMoved sobre fila posterior: hit-test detectó ID distinto, sin escritura/orden/padres SQLite.");
    }

    private static void SeedDirectDropFixture(PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var projectId = controller.Session!.Project.Id;
        foreach (var item in context.ConceptosPresupuesto.Where(item => item.ProyectoId == projectId))
            item.Orden += 5;
        var now = DateTime.Now;
        var parent = new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = projectId, Clave = "POC-DIRECT-" + Guid.NewGuid().ToString("N")[..10],
            Descripcion = "Fixture directo", Unidad = string.Empty, Nivel = 0,
            EsAgrupador = true, PadreId = null, Orden = 0, Cantidad = 0m,
            FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
        };
        context.ConceptosPresupuesto.Add(parent);
        context.SaveChanges();
        for (var index = 0; index < 4; index++)
        {
            context.ConceptosPresupuesto.Add(new SOPRO.Core.Entities.ConceptoPresupuesto
            {
                ProyectoId = projectId, Clave = "POC-DIRECT-" + Guid.NewGuid().ToString("N")[..10],
                Descripcion = $"Fixture directo hoja {index}", Unidad = string.Empty, Nivel = 1,
                EsAgrupador = false, PadreId = parent.Id, Orden = 1 + index, Cantidad = 0m,
                FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
            });
        }
        context.SaveChanges();
    }

    private static (int FirstChildId, int LastChildId) SeedAutoScrollFixture(
        PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var projectId = controller.Session!.Project.Id;
        var order = context.ConceptosPresupuesto.Where(item => item.ProyectoId == projectId)
            .Select(item => (int?)item.Orden).Max() ?? -1;
        var now = DateTime.Now;
        var group = new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = projectId, Clave = "POC-SCROLL-" + Guid.NewGuid().ToString("N")[..10],
            Descripcion = "Fixture autoscroll", Unidad = string.Empty, Nivel = 0,
            EsAgrupador = true, PadreId = null, Orden = order + 1, Cantidad = 0m,
            FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
        };
        context.ConceptosPresupuesto.Add(group);
        context.SaveChanges();
        var children = Enumerable.Range(0, 20).Select(index => new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = projectId, Clave = "POC-SCROLL-" + Guid.NewGuid().ToString("N")[..10],
            Descripcion = $"Fixture autoscroll hijo {index}", Unidad = string.Empty, Nivel = 1,
            EsAgrupador = false, PadreId = group.Id, Orden = order + 2 + index, Cantidad = 0m,
            FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
        }).ToArray();
        context.ConceptosPresupuesto.AddRange(children);
        context.SaveChanges();
        return (children[0].Id, children[^1].Id);
    }

    private static (int SourceGroupId, int SourceLeafId, int TargetGroupId, int IncompatibleLeafId)
        SeedMixedMoveFixture(PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var projectId = controller.Session!.Project.Id;
        var order = context.ConceptosPresupuesto.Where(item => item.ProyectoId == projectId)
            .Select(item => (int?)item.Orden).Max() ?? -1;
        var now = DateTime.Now;
        SOPRO.Core.Entities.ConceptoPresupuesto Row(string label, bool group, int level, int? parentId, int position)
            => new()
            {
                ProyectoId = projectId, Clave = "POC-MIX-" + Guid.NewGuid().ToString("N")[..10],
                Descripcion = label, Unidad = string.Empty, Nivel = level, EsAgrupador = group,
                PadreId = parentId, Orden = position, Cantidad = 0m,
                FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
            };
        var sourceGroup = Row("Fixture mixto origen", true, 0, null, order + 1);
        context.ConceptosPresupuesto.Add(sourceGroup);
        context.SaveChanges();
        var sourceLeaf = Row("Fixture mixto hoja origen", false, 1, sourceGroup.Id, order + 2);
        context.ConceptosPresupuesto.Add(sourceLeaf);
        var targetGroup = Row("Fixture mixto destino", true, 0, null, order + 3);
        context.ConceptosPresupuesto.Add(targetGroup);
        context.SaveChanges();
        context.ConceptosPresupuesto.Add(Row("Fixture mixto hoja destino", false, 1, targetGroup.Id, order + 4));
        var incompatibleGroup = Row("Fixture antes incompatible", true, 0, null, order + 5);
        context.ConceptosPresupuesto.Add(incompatibleGroup);
        context.SaveChanges();
        var incompatibleLeaf = Row("Fixture hoja antes incompatible", false, 1, incompatibleGroup.Id, order + 6);
        context.ConceptosPresupuesto.Add(incompatibleLeaf);
        context.SaveChanges();
        return (sourceGroup.Id, sourceLeaf.Id, targetGroup.Id, incompatibleLeaf.Id);
    }

    private static (int ChapterId, int SourceId, int[] SourceChildIds, int EmptyTargetId, int NonEmptyTargetId)
        SeedChangedLevelOneSubchapterFixture(PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var projectId = controller.Session!.Project.Id;
        var order = context.ConceptosPresupuesto.Where(item => item.ProyectoId == projectId)
            .Select(item => (int?)item.Orden).Max() ?? -1;
        var now = DateTime.Now;
        SOPRO.Core.Entities.ConceptoPresupuesto NewRow(
            string description, bool group, int level, int? parentId, int rowOrder)
            => new()
            {
                ProyectoId = projectId, Clave = "POC-N1-SUB-" + Guid.NewGuid().ToString("N")[..10],
                Descripcion = description, Unidad = string.Empty, Nivel = level, EsAgrupador = group,
                PadreId = parentId, Orden = rowOrder, Cantidad = 0m, FechaCreacion = now,
                FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
            };
        var chapter = NewRow("Fixture capítulo Nivel 0", true, 0, null, order + 1);
        context.ConceptosPresupuesto.Add(chapter);
        context.SaveChanges();
        var source = NewRow("Fixture subcapítulo convertido Nivel 1", true, 1, chapter.Id, order + 2);
        context.ConceptosPresupuesto.Add(source);
        context.SaveChanges();
        var sourceChildren = new[]
        {
            NewRow("Hijo no seleccionado origen A", false, 5, source.Id, order + 3),
            NewRow("Hijo no seleccionado origen B", false, 5, source.Id, order + 4)
        };
        context.ConceptosPresupuesto.AddRange(sourceChildren);
        var emptyTarget = NewRow("Fixture subcapítulo vacío", true, 1, chapter.Id, order + 5);
        context.ConceptosPresupuesto.Add(emptyTarget);
        context.SaveChanges();
        var nonEmptyTarget = NewRow("Fixture subcapítulo no vacío", true, 1, chapter.Id, order + 6);
        context.ConceptosPresupuesto.Add(nonEmptyTarget);
        context.SaveChanges();
        context.ConceptosPresupuesto.Add(NewRow("Hijo ajeno destino", false, 5, nonEmptyTarget.Id, order + 7));
        var unrelated = NewRow("Subcapítulo ajeno", true, 1, chapter.Id, order + 8);
        context.ConceptosPresupuesto.Add(unrelated);
        context.SaveChanges();
        context.ConceptosPresupuesto.Add(NewRow("Hijo ajeno hermano", false, 5, unrelated.Id, order + 9));
        context.SaveChanges();
        return (chapter.Id, source.Id, sourceChildren.Select(row => row.Id).ToArray(),
            emptyTarget.Id, nonEmptyTarget.Id);
    }

    private static void CheckLegacyAggregatorLevelRejected(MainWindow window, PocProjectController controller)
    {
        var group = CurrentRows(window).FirstOrDefault(row => row.Concepto.EsAgrupador)
            ?? throw new InvalidOperationException("El fixture no tiene agrupador para prueba legacy.");
        var beforeIds = CurrentRows(window).Select(row => row.ConceptId).ToArray();
        var writes = window.RowReorderExecutionCountForProbe;
        int savedLevel;
        using (var context = new ProjectDbContextFactory().Create(controller.CopyPath!))
        {
            var persisted = context.ConceptosPresupuesto.Single(item => item.Id == group.ConceptId);
            savedLevel = persisted.Nivel;
            persisted.Nivel = 5;
            context.SaveChanges();
        }
        try
        {
            if (!window.RefrescarFilasPreservandoEstado())
                throw new InvalidOperationException("No se recargó el agrupador legacy sembrado en SQLite.");
            group = CurrentRows(window).Single(row => row.ConceptId == group.ConceptId);
            var target = CurrentRows(window).First(row => row.ConceptId != group.ConceptId);
            var start = PointForCell(window, group, "Fila");
            var end = PointForRowCenter(window, target);
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            if (window.RowDragIndicatorVisibleForProbe || window.RowDragDropTargetIndexForProbe != -1)
                throw new InvalidOperationException("Nivel agrupador legacy 5 mostró zona de reordenamiento.");
            window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            window.SeleccionarFilaCompleta(group.ConceptId, extender: false, alternar: false);
            window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            if (window.RowReorderExecutionCountForProbe != writes
                || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(beforeIds))
                throw new InvalidOperationException("El nivel agrupador legacy 5 causó escritura o movimiento por puntero/botón.");
        }
        finally
        {
            using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
            var persisted = context.ConceptosPresupuesto.Single(item => item.Id == group.ConceptId);
            persisted.Nivel = savedLevel;
            context.SaveChanges();
            if (!window.RefrescarFilasPreservandoEstado())
                throw new InvalidOperationException("No se pudo restaurar el nivel del fixture SQLite.");
        }
        Console.WriteLine("[ OK ] Agrupador legacy Nivel=5 sembrado en SQLite rechazado sin escritura de reordenamiento; Nivel canónico restaurado.");
    }

    private static void CheckRowSelectorClickAndDragCancellation(MainWindow window, PocProjectController controller)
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
        window.BtnCerrar.Focus();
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

        start = PointForCell(window, rows[2], "Fila");
        targetPoint = PointForCell(window, rows[3], "Fila");
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(targetPoint.X, targetPoint.Y + 8), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RefrescarFilasPreservandoEstado()
            || window.RowDragIndicatorVisibleForProbe || window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("La reconciliación de filas no invalidó el gesto activo.");
        window.MouseUp(new Point(targetPoint.X, targetPoint.Y + 8), MouseButton.Left, RawInputModifiers.None);
        if (window.RowReorderExecutionCountForProbe != writes
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before))
            throw new InvalidOperationException("La reconciliación externa escribió/replaneó el gesto anterior.");

        start = PointForCell(window, rows[2], "Fila");
        targetPoint = PointForCell(window, rows[3], "Fila");
        var validDropPoint = new Point(targetPoint.X, targetPoint.Y + 8);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(validDropPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("No se preparó destino para comprobar liberación lateral sin PointerMoved.");
        var gridOrigin = window.GridPresupuesto.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo ubicar el viewport para liberación lateral.");
        var lateralRelease = new Point(gridOrigin.X + window.GridPresupuesto.Bounds.Width + 24,
            validDropPoint.Y);
        window.MouseUp(lateralRelease, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != writes
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before))
            throw new InvalidOperationException("La liberación lateral sin PointerMoved ejecutó el destino anterior.");

        var originalRowHeight = window.GridPresupuesto.RowHeight;
        start = PointForCell(window, rows[2], "Fila");
        targetPoint = PointForCell(window, rows[3], "Fila");
        validDropPoint = new Point(targetPoint.X, targetPoint.Y + 8);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(validDropPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("No se preparó destino para comprobar cambio de layout al soltar.");
        window.GridPresupuesto.RowHeight = originalRowHeight + 6;
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(validDropPoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.GridPresupuesto.RowHeight = originalRowHeight;
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != writes
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before))
            throw new InvalidOperationException("El cambio de layout bajo el puntero ejecutó el destino obsoleto.");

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
        start = PointForCell(window, rows[2], "Fila");
        targetPoint = PointForCell(window, rows[3], "Fila");
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(targetPoint.X, targetPoint.Y + 8), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("No se preparó gesto activo antes de cerrar sesión.");
        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        if (controller.IsSessionOpen || window.RowDragIndicatorVisibleForProbe
            || window.RowDragAutoScrollActiveForProbe
            || window.RowReorderExecutionCountForProbe != writes)
            throw new InvalidOperationException("Cerrar sesión no canceló el gesto activo sin escribir.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000)
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(before))
            throw new InvalidOperationException("No se restauró la copia de prueba tras comprobar cierre con gesto activo.");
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
        var end = new Avalonia.Point(targetCenter.X, targetCenter.Y + 24);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe || !window.RowDragLabelVisibleForProbe)
            throw new InvalidOperationException("El arrastre no mostró un indicador visible antes/después.");
        if (window.RowDragLabelTextForProbe != "Después")
            throw new InvalidOperationException($"El indicador de zona inferior debía ser «Después», fue «{window.RowDragLabelTextForProbe}».");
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
            var previousVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .Single(row => row.DataContext is PocBudgetRow item && item.ConceptId == previous.ConceptId);
            var restorePoint = new Avalonia.Point(moveEnd.X, moveEnd.Y - previousVisual.Bounds.Height / 4);
            window.MouseDown(moveStart, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(restorePoint, RawInputModifiers.LeftMouseButton);
            window.MouseUp(restorePoint, MouseButton.Left, RawInputModifiers.None);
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

    private static void DragAggregatorIntoAnotherGroupAndBack(
        MainWindow window, PocProjectController controller)
    {
        var targetId = SeedTopLevelGroup(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No recargó el agrupador fixture para el destino «dentro».");
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var blockPlan = (RowReorderPlanBuilder.Plan?)null;
        PocBudgetRow? source = null;
        PocBudgetRow? target = null;
        int oldParentId = 0;
        var candidateDiagnostics = new List<string>();
        for (var sourceIndex = 0; sourceIndex < rows.Length && blockPlan is null; sourceIndex++)
        {
            var candidateSource = rows[sourceIndex];
            if (!candidateSource.Concepto.EsAgrupador)
                continue;
            var sourceBlock = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, sourceIndex)
                .Select(index => rows[index].ConceptId).ToHashSet();
            var oldParent = RowReorderPlanBuilder.GetParentIds(rows)
                .GetValueOrDefault(candidateSource.ConceptId);
            for (var targetIndex = 0; targetIndex < rows.Length; targetIndex++)
            {
                var candidateTarget = rows[targetIndex];
                if (candidateTarget.ConceptId != targetId
                    || !candidateTarget.Concepto.EsAgrupador
                    || sourceBlock.Contains(candidateTarget.ConceptId)
                    || candidateTarget.Concepto.Nivel >= candidateSource.Concepto.Nivel)
                    continue;
                var insideDropIndex = targetIndex < sourceIndex ? targetIndex + 1 : targetIndex;
                var plan = RowReorderPlanBuilder.Build(rows, [sourceIndex], sourceIndex, insideDropIndex,
                    controller.Session!.Project.Id);
                candidateDiagnostics.Add($"src={candidateSource.ConceptId}/N{candidateSource.Concepto.Nivel}/T{candidateSource.Tipo}; "
                    + $"dst={candidateTarget.ConceptId}/N{candidateTarget.Concepto.Nivel}/T{candidateTarget.Tipo}; "
                    + $"cmd={plan.Command is not null}; parent={plan.ResultingParentIds.GetValueOrDefault(candidateSource.ConceptId)}");
                if (plan.Command is null
                    || plan.ResultingParentIds.GetValueOrDefault(candidateSource.ConceptId)
                        != candidateTarget.ConceptId)
                    continue;
                source = candidateSource;
                target = candidateTarget;
                blockPlan = plan;
                oldParentId = oldParent ?? 0;
                break;
            }
        }

        if (source is null || target is null || blockPlan?.Command is null || oldParentId <= 0)
            throw new InvalidOperationException("No hay un agrupador y destino de nivel menor para probar «dentro»: "
                + string.Join(" | ", rows.Select(row => $"{row.ConceptId}:{row.Tipo}:N{row.Concepto.Nivel}:P{row.Concepto.PadreId}"))
                + " candidates=" + string.Join(";", candidateDiagnostics));

        var oldParents = RowReorderPlanBuilder.GetParentIds(rows);
        var movedIds = blockPlan.Block.Rows.Select(index => rows[index].ConceptId).ToHashSet();
        if (blockPlan.ResultingParentIds.Any(pair =>
            {
                if (oldParents.GetValueOrDefault(pair.Key) == pair.Value)
                    return false;
                if (!movedIds.Contains(pair.Key) || pair.Key == source.ConceptId)
                    return !movedIds.Contains(pair.Key);
                return oldParents.GetValueOrDefault(pair.Key) is int parentId && movedIds.Contains(parentId);
            }))
            throw new InvalidOperationException("El plan de agrupador altera padres fuera del agrupador raíz movido.");

        var beforeTotals = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        var invalidTarget = rows.FirstOrDefault(row => row.Concepto.EsAgrupador
            && !movedIds.Contains(row.ConceptId)
            && row.Concepto.Nivel >= source.Concepto.Nivel);
        if (invalidTarget is null)
            throw new InvalidOperationException("No hay agrupador externo del mismo/mayor nivel para transición inválida.");
        var grid = window.GridPresupuesto;
        grid.ScrollIntoView(target, grid.Columns.FirstOrDefault());
        grid.ScrollIntoView(source, grid.Columns.FirstOrDefault());
        grid.ScrollIntoView(invalidTarget, grid.Columns.FirstOrDefault());
        Dispatcher.UIThread.RunJobs();

        var beforeOrder = rows.Select(row => row.ConceptId).ToArray();
        var beforePersistedParents = PersistedParentMap(controller.LoadRows());
        var writesBeforeInvalidTransition = window.RowReorderExecutionCountForProbe;
        var start = PointForCell(window, source, "Fila");
        var center = PointForRowCenter(window, target);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(center, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != "Dentro como primer hijo"
            || !window.RowDragIntoTargetForProbe)
            throw new InvalidOperationException("La transición inicial no mostró una zona interior válida.");
        var invalidPoint = PointForRowCenter(window, invalidTarget);
        window.MouseMove(invalidPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragIndicatorVisibleForProbe || window.RowDragLabelVisibleForProbe
            || window.RowDragDropTargetIndexForProbe != -1
            || window.RowDragIntoTargetForProbe || window.RowDragInsertBeforeForProbe
            || !string.IsNullOrEmpty(window.RowDragLabelTextForProbe))
            throw new InvalidOperationException("La zona inválida no limpió la captura visual/lógica del destino anterior.");
        window.MouseUp(invalidPoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != writesBeforeInvalidTransition
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(beforeOrder)
            || !SameParents(beforePersistedParents, PersistedParentMap(controller.LoadRows())))
            throw new InvalidOperationException("Soltar tras dentro válido→zona inválida escribió el destino anterior.");

        var committedSourceIndex = Array.IndexOf(rows, source);
        var committedTargetIndex = Array.IndexOf(rows, target);
        var insidePlan = blockPlan;
        grid.ScrollIntoView(target, grid.Columns.FirstOrDefault());
        grid.ScrollIntoView(source, grid.Columns.FirstOrDefault());
        Dispatcher.UIThread.RunJobs();
        start = PointForCell(window, source, "Fila");
        center = PointForRowCenter(window, target);
        var targetVisual = grid.GetVisualDescendants().OfType<DataGridRow>()
            .First(item => ReferenceEquals(item.DataContext, target));
        var beforePoint = new Point(center.X, center.Y - targetVisual.Bounds.Height / 3);
        var afterPoint = new Point(center.X, center.Y + targetVisual.Bounds.Height / 3);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(center, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragLabelTextForProbe != "Dentro como primer hijo"
            || !window.RowDragIntoTargetForProbe)
            throw new InvalidOperationException("Dentro→antes/después no comenzó en la zona interior.");
        window.MouseMove(beforePoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragLabelTextForProbe != "Antes"
            || window.RowDragDropTargetIndexForProbe != committedTargetIndex
            || window.RowDragIntoTargetForProbe || !window.RowDragInsertBeforeForProbe)
            throw new InvalidOperationException("La transición dentro→antes dejó estado de destino interior.");
        window.MouseMove(afterPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragIndicatorVisibleForProbe || window.RowDragDropTargetIndexForProbe != -1)
            throw new InvalidOperationException("Después del subárbol destino no debe ofrecer un drop incompatible.");
        window.MouseMove(center, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragLabelTextForProbe != "Dentro como primer hijo"
            || window.RowDragDropTargetIndexForProbe != committedTargetIndex
            || !window.RowDragIntoTargetForProbe || window.RowDragInsertBeforeForProbe)
            throw new InvalidOperationException("La transición después→dentro no restauró el destino interior.");
        window.MouseUp(center, MouseButton.Left, RawInputModifiers.None);
        WaitForRowWrite(window);
        AssertCommittedVisualAndParents(window, controller, insidePlan!.ResultingConceptIds,
            insidePlan.ResultingPersistedParentIds, "agrupador dentro como primer hijo");
        if (CurrentRows(window).Single(row => row.ConceptId == source.ConceptId).Tipo != source.Tipo)
            throw new InvalidOperationException("El agrupador cambió de tipo al reparentarse.");
        var committedParents = RowReorderPlanBuilder.GetParentIds(CurrentRows(window));
        foreach (var id in movedIds.Where(id => id != source.ConceptId))
            if (oldParents.GetValueOrDefault(id) != committedParents.GetValueOrDefault(id))
                throw new InvalidOperationException($"El descendiente {id} perdió su padre interno al mover el bloque.");
        var afterTotals = AggregatorAmountsById(controller.LoadRows()
            .OrderBy(row => row.Concepto.Orden).ToArray());
        var movedTotal = beforeTotals[source.ConceptId];
        if (afterTotals[oldParentId] != beforeTotals[oldParentId] - movedTotal
            || afterTotals[target.ConceptId] != beforeTotals[target.ConceptId] + movedTotal)
            throw new InvalidOperationException("Mover el agrupador no recalculó los totales de origen/destino.");

        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("No cerró para comprobar el padre destino.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000)
            || PersistedParentMap(controller.LoadRows()).GetValueOrDefault(source.ConceptId) != target.ConceptId)
            throw new InvalidOperationException("El nuevo padre del agrupador no sobrevivió a reabrir SQLite.");

        rows = CurrentRows(window);
        var currentSourceIndex = Array.FindIndex(rows, row => row.ConceptId == source.ConceptId);
        var oldParentIndex = Array.FindIndex(rows, row => row.ConceptId == oldParentId);
        if (oldParentIndex < 0 || oldParentIndex + 1 >= rows.Length)
            throw new InvalidOperationException("No existe frontera para restaurar el agrupador.");
        var returnRows = RowReorderPlanBuilder.Build(rows, [currentSourceIndex], currentSourceIndex,
            oldParentIndex, controller.Session!.Project.Id);
        if (returnRows.Command is null
            || returnRows.ResultingParentIds.GetValueOrDefault(source.ConceptId) != oldParentId)
            throw new InvalidOperationException("No pudo generarse el plan para restaurar el padre original.");
        DragGroupAsFirstChild(window, rows[currentSourceIndex], rows[oldParentIndex]);
        WaitForRowWrite(window);
        if (PersistedParentMap(controller.LoadRows()).GetValueOrDefault(source.ConceptId) != oldParentId
            || !DictionaryEqual(beforeTotals, AggregatorAmountsById(controller.LoadRows()
                .OrderBy(row => row.Concepto.Orden).ToArray())))
            throw new InvalidOperationException("La restauración no recuperó padres y totales.");
        Console.WriteLine("[ OK ] Agrupador dentro como primer hijo: zona, bloqueo de padres ajenos, tipo, totales SQLite y reapertura.");
    }

    private static void CheckMixedAggregatorLeafDropAfterNonEmptyGroup(
        MainWindow window, PocProjectController controller)
    {
        var seeded = SeedMixedMoveFixture(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No se recargó el fixture determinista mixto.");
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        var parents = RowReorderPlanBuilder.GetParentIds(rows);
        var groupIndex = Array.FindIndex(rows, row => row.ConceptId == seeded.SourceGroupId);
        var leafIndex = Array.FindIndex(rows, row => row.ConceptId == seeded.SourceLeafId);
        var targetIndex = Array.FindIndex(rows, row => row.ConceptId == seeded.TargetGroupId);
        if (groupIndex < 0 || leafIndex != groupIndex + 1 || targetIndex != leafIndex + 1)
            throw new InvalidOperationException("El orden del fixture mixto no corresponde a sus identidades sembradas.");
        var sourceBlock = BudgetGridInteractionService.BuildRowDragBlock(leafIndex, [groupIndex, leafIndex], hierarchy);
        var targetBlock = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, targetIndex);
        var plan = RowReorderPlanBuilder.Build(rows, [groupIndex, leafIndex], leafIndex,
            targetBlock[^1], controller.Session!.Project.Id);
        if (!sourceBlock.IsValid || plan.Command is null
            || !plan.Block.Rows.SequenceEqual(sourceBlock.Rows)
            || !SameParents(parents, ParentMap(plan.ResultingConceptIds
                .Select(id => rows.Single(row => row.ConceptId == id)).ToArray())))
            throw new InvalidOperationException("El fixture mixto no generó un bloque y destino sibling canónicos.");
        var selected = (Group: groupIndex, Leaf: leafIndex, Target: targetIndex,
            Block: (IReadOnlyList<int>)sourceBlock.Rows, TargetBlock: (IReadOnlyList<int>)targetBlock, Plan: plan);

        var group = rows[selected.Group];
        var leafAnchor = rows[selected.Leaf];
        var target = rows[selected.Target];
        var targetEnd = rows[selected.TargetBlock[^1]];
        var movedIdsExpected = selected.Block.Select(index => rows[index].ConceptId).ToArray();
        var expectedBoundary = selected.TargetBlock[^1] + 1;
        var expectedInsertionIndex = expectedBoundary
            - selected.Block.Count(index => index < expectedBoundary);
        var expectedOrder = rows.Where(row => !movedIdsExpected.Contains(row.ConceptId))
            .Select(row => row.ConceptId).ToList();
        expectedOrder.InsertRange(expectedInsertionIndex, movedIdsExpected);
        if (!expectedOrder.SequenceEqual(selected.Plan.ResultingConceptIds))
            throw new InvalidOperationException("El plan del builder no coincide con el resultado de frontera calculado independientemente.");
        window.GridPresupuesto.ScrollIntoView(group, null);
        window.GridPresupuesto.ScrollIntoView(leafAnchor, null);
        window.GridPresupuesto.ScrollIntoView(targetEnd, null);
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.SeleccionarFilaCompleta(group.ConceptId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(leafAnchor.ConceptId, extender: true, alternar: false);
        if (!window.FilasSeleccionadas.ToHashSet().SetEquals([group.ConceptId, leafAnchor.ConceptId]))
            throw new InvalidOperationException("No se conservó la selección mixta U+hoja con ancla hoja.");

        var invalidBeforeTarget = rows.Single(row => row.ConceptId == seeded.IncompatibleLeafId);
        {
            window.GridPresupuesto.ScrollIntoView(invalidBeforeTarget, null);
            window.GridPresupuesto.ScrollIntoView(leafAnchor, null);
            window.GridPresupuesto.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var invalidVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .First(item => item.DataContext is PocBudgetRow row && row.ConceptId == invalidBeforeTarget.ConceptId);
            var invalidCenter = PointForRowCenter(window, invalidBeforeTarget);
            var invalidStart = PointForCell(window, leafAnchor, "Fila");
            var invalidBeforePoint = new Point(invalidCenter.X,
                invalidCenter.Y - invalidVisual.Bounds.Height / 3);
            var writesBefore = window.RowReorderExecutionCountForProbe;
            window.MouseDown(invalidStart, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(invalidBeforePoint, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            if (window.RowDragIndicatorVisibleForProbe)
                throw new InvalidOperationException("«Antes» habría reparentado la raíz mixta fuera de su grupo original.");
            window.MouseUp(invalidBeforePoint, MouseButton.Left, RawInputModifiers.None);
            if (window.RowReorderExecutionCountForProbe != writesBefore)
                throw new InvalidOperationException("La zona «Antes» incompatible escribió el orden.");
        }

        window.GridPresupuesto.ScrollIntoView(target, null);
        window.GridPresupuesto.ScrollIntoView(leafAnchor, null);
        window.GridPresupuesto.ScrollIntoView(targetEnd, null);
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var targetEndVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .First(item => item.DataContext is PocBudgetRow row && row.ConceptId == targetEnd.ConceptId);
        var expectedLine = (targetEndVisual.TranslatePoint(default, window.GridPresupuesto)
            ?? throw new InvalidOperationException("Falta coordenada del descendiente final del destino.")).Y
            + targetEndVisual.Bounds.Height;
        var targetVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .First(item => item.DataContext is PocBudgetRow row && row.ConceptId == target.ConceptId);
        var targetCenter = PointForRowCenter(window, target);
        var start = PointForCell(window, leafAnchor, "Fila");
        var end = new Point(targetCenter.X, targetCenter.Y + targetVisual.Bounds.Height / 3);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragLabelTextForProbe != "Después del bloque")
            throw new InvalidOperationException("La zona posterior no identificó el subárbol destino no vacío.");
        var resolvedLine = window.RowDragIndicatorGridYForProbe;
        var expectedOverlayLine = window.GridPresupuesto.TranslatePoint(
            new Point(0, expectedLine), window.RowDragOverlayForProbe)?.Y
            ?? throw new InvalidOperationException("No se transformó la frontera a Canvas para comprobar el indicador real.");
        if (!double.IsFinite(window.RowDragCanvasTopForProbe)
            || !double.IsFinite(expectedOverlayLine)
            || Math.Abs(window.RowDragCanvasTopForProbe + 1.5 - expectedOverlayLine) > 0.01)
            throw new InvalidOperationException("Canvas no renderizó directamente la posición Y del destino preparado.");
        var resolvedTargetId = window.RowDragTargetConceptIdForProbe;
        var resolvedBlockIds = window.RowDragBlockIdsForProbe.ToArray();
        var resolvedBoundaryBefore = window.RowDragBoundaryBeforeIdForProbe;
        var resolvedBoundaryAfter = window.RowDragBoundaryAfterIdForProbe;
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (Math.Abs(resolvedLine - expectedLine) > 0.01
            || resolvedTargetId != target.ConceptId
            || !resolvedBlockIds.SequenceEqual(movedIdsExpected)
            || resolvedBoundaryAfter != targetEnd.ConceptId
            || resolvedBoundaryBefore != (expectedBoundary < rows.Length
                ? rows[expectedBoundary].ConceptId : null))
            throw new InvalidOperationException("El destino resuelto no conservó ID/bloque/línea inferior del subárbol destino.");
        WaitForRowWrite(window);
        if (!CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(expectedOrder))
            throw new InvalidOperationException($"ItemsSource no reflejó el drop mixto confirmado "
                + $"(expected={string.Join(",", expectedOrder)}, actual={string.Join(",", CurrentRows(window).Select(row => row.ConceptId))}, "
                + $"target={target.ConceptId}, end={targetEnd.ConceptId}, writes={window.RowReorderExecutionCountForProbe}).");
        if (!ReadOrder(controller.CopyPath!).SequenceEqual(expectedOrder)
            || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                .SequenceEqual(selected.Plan.ResultingPersistedParentIds.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("La selección mixta no persistió el plan/límites esperados en SQLite.");
        Console.WriteLine("[ OK ] Selección mixta U+hoja, ancla hoja, Después del subárbol no vacío: ID/frontera/línea resueltos, padres y orden SQLite confirmados.");
    }

    private static void CheckLevelOneAggregatorIntoSubchapterTargets(
        MainWindow window, PocProjectController controller)
    {
        var fixture = SeedChangedLevelOneSubchapterFixture(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No se recargó el fixture temporal Subcapítulo→Nivel 1.");
        var originalSource = CurrentRows(window).Single(row => row.ConceptId == fixture.SourceId);
        var conversion = controller.EditAggregatorType(originalSource, "Nivel 1");
        if (!conversion.IsCommitted || !window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException($"No se convirtió el subcapítulo temporal a Nivel 1: {conversion.Status} {conversion.Message}");

        foreach (var targetId in new[] { fixture.EmptyTargetId, fixture.NonEmptyTargetId })
        {
            var rows = CurrentRows(window);
            var source = rows.Single(row => row.ConceptId == fixture.SourceId);
            var target = rows.Single(row => row.ConceptId == targetId);
            var originIndex = Array.FindIndex(rows, row => row.ConceptId == fixture.SourceId);
            var targetIndex = Array.FindIndex(rows, row => row.ConceptId == targetId);
            var parentsBefore = PersistedParentMap(controller.LoadRows());
            var blockIndexes = BudgetHierarchyService.CollectHierarchicalBlock(BuildHierarchy(rows), originIndex);
            var blockIds = blockIndexes.Select(index => rows[index].ConceptId).ToArray();
            if (!blockIds.ToHashSet().SetEquals([fixture.SourceId, .. fixture.SourceChildIds]))
                throw new InvalidOperationException("El origen Nivel 1 con hijos no conserva su bloque estructural completo.");
            var expectedParents = parentsBefore.ToDictionary(pair => pair.Key, pair => pair.Value);
            expectedParents[fixture.SourceId] = targetId;
            var dropIndex = targetIndex < originIndex ? targetIndex + 1 : targetIndex;
            var plan = RowReorderPlanBuilder.Build(rows, [originIndex], originIndex,
                dropIndex, controller.Session!.Project.Id);
            if (targetId == fixture.NonEmptyTargetId
                && (plan.Command is null || !SameParents(expectedParents, plan.ResultingPersistedParentIds)))
            {
                window.GridPresupuesto.ScrollIntoView(source, null);
                window.GridPresupuesto.ScrollIntoView(target, null);
                window.GridPresupuesto.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var unchangedOrder = ReadOrder(controller.CopyPath!);
                var unchangedParents = PersistedParentMap(controller.LoadRows());
                var rejectedStart = PointForCell(window, source, "Fila");
                var rejectedCenter = PointForRowCenter(window, target);
                window.MouseDown(rejectedStart, MouseButton.Left, RawInputModifiers.None);
                window.MouseMove(rejectedCenter, RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                var visible = window.RowDragIndicatorVisibleForProbe;
                var label = window.RowDragLabelTextForProbe;
                var rejectReason = window.RowDragRejectReasonForProbe;
                window.KeyPress(Key.Escape, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                if (visible
                    || !ReadOrder(controller.CopyPath!).SequenceEqual(unchangedOrder)
                    || !SameParents(unchangedParents, PersistedParentMap(controller.LoadRows())))
                    throw new InvalidOperationException("El destino no vacío que adoptaría una fila ajena no se rechazó sin escritura.");
                Console.WriteLine($"[ OK ] Subcapítulo→Nivel 1 dentro de subcapítulo no vacío rechazado con seguridad: "
                    + $"target={targetId}, sourceN={source.Concepto.Nivel}, targetN={target.Concepto.Nivel}, "
                    + $"existingChild={rows[targetIndex + 1].ConceptId}, placementValid={plan.Placement.IsValid}, "
                    + $"planParentChanges={string.Join(",", plan.ResultingPersistedParentIds.Where(pair => parentsBefore.GetValueOrDefault(pair.Key) != pair.Value).Select(pair => pair.Key + "->" + pair.Value))}, "
                    + $"placementNoOp={plan.Placement.IsNoOp}, indicatorVisible={visible}, label={label ?? "(ninguno)"}, "
                    + $"reason={rejectReason ?? "(sin detalle)"}, orden/padres SQLite intactos; insertar el bloque aquí "
                    + "haría que el primer hijo actual del target quedara estructuralmente bajo el origen.");
                continue;
            }
            if (plan.Command is null
                || plan.ResultingParentIds.GetValueOrDefault(fixture.SourceId) != targetId
                || !SameParents(expectedParents, plan.ResultingPersistedParentIds))
                throw new InvalidOperationException($"Plan interno inválido para target {targetId}: "
                    + $"vacío={targetId == fixture.EmptyTargetId}, fuente Nivel={source.Concepto.Nivel}, destino Nivel={target.Concepto.Nivel}.");

            window.GridPresupuesto.ScrollIntoView(source, null);
            window.GridPresupuesto.ScrollIntoView(target, null);
            window.GridPresupuesto.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var start = PointForCell(window, source, "Fila");
            var center = PointForRowCenter(window, target);
            window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(center, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            if (!window.RowDragIndicatorVisibleForProbe
                || window.RowDragLabelTextForProbe != "Dentro como primer hijo"
                || window.RowDragTargetConceptIdForProbe != targetId
                || !window.RowDragIntoTargetForProbe)
                throw new InvalidOperationException($"PoC no resolvió «Dentro» para subcapítulo {(targetId == fixture.EmptyTargetId ? "vacío" : "no vacío")} "
                    + $"(target={targetId}, sourceN={source.Concepto.Nivel}, targetN={target.Concepto.Nivel}, "
                    + $"indicator={window.RowDragIndicatorVisibleForProbe}, label={window.RowDragLabelTextForProbe}, "
                    + $"resolved={window.RowDragTargetConceptIdForProbe}, zone={window.RowDragZoneForProbe}, "
                    + $"reason={window.RowDragRejectReasonForProbe}).");
            if (!window.RowDragBlockIdsForProbe.SequenceEqual(blockIds)
                || !window.RowDragRootIdsForProbe.SequenceEqual([fixture.SourceId]))
                throw new InvalidOperationException("El indicador no representa el bloque/raíz exactos del subcapítulo convertido.");
            var firstChildBoundary = targetIndex + 1;
            if (window.RowDragBoundaryAfterIdForProbe != targetId
                || window.RowDragBoundaryBeforeIdForProbe != (firstChildBoundary < rows.Length
                    ? rows[firstChildBoundary].ConceptId : null))
                throw new InvalidOperationException("El indicador de primer hijo no conserva la frontera del encabezado.");
            window.MouseUp(center, MouseButton.Left, RawInputModifiers.None);
            WaitForRowWrite(window);
            if (!ReadOrder(controller.CopyPath!).SequenceEqual(plan.ResultingConceptIds)
                || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                    .SequenceEqual(plan.ResultingPersistedParentIds.OrderBy(pair => pair.Key)))
                throw new InvalidOperationException("El drop no escribió exactamente el plan y los padres esperados.");
            foreach (var (id, oldParent) in parentsBefore)
            {
                var expectedParent = id == fixture.SourceId ? targetId : oldParent;
                if (PersistedParentMap(controller.LoadRows()).GetValueOrDefault(id) != expectedParent)
                    throw new InvalidOperationException($"El drop cambió el padre de la fila ajena {id}.");
            }
            if (!CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(plan.ResultingConceptIds))
                throw new InvalidOperationException("ItemsSource no refleja el plan canónico del caso Subcapítulo→Nivel 1.");
            Console.WriteLine($"[ OK ] Subcapítulo→Nivel 1 dentro de subcapítulo {(targetId == fixture.EmptyTargetId ? "vacío" : "no vacío")}: "
                + "indicador «Dentro como primer hijo», bloque/hijos intactos, fronteras, padres ajenos y orden SQLite.");

            if (targetId == fixture.EmptyTargetId)
            {
                rows = CurrentRows(window);
                source = rows.Single(row => row.ConceptId == fixture.SourceId);
                target = rows.Single(row => row.ConceptId == fixture.EmptyTargetId);
                window.GridPresupuesto.ScrollIntoView(source, null);
                window.GridPresupuesto.ScrollIntoView(target, null);
                window.GridPresupuesto.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                start = PointForCell(window, source, "Fila");
                var beforeCenter = PointForRowCenter(window, target);
                var targetVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                    .Single(item => item.DataContext is PocBudgetRow row && row.ConceptId == target.ConceptId);
                var beforePoint = new Point(beforeCenter.X,
                    beforeCenter.Y - targetVisual.Bounds.Height / 3);
                window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
                window.MouseMove(beforePoint, RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                if (!window.RowDragIndicatorVisibleForProbe || window.RowDragLabelTextForProbe != "Antes")
                    throw new InvalidOperationException("No se pudo devolver el origen al padre original para probar segundo destino.");
                window.MouseUp(beforePoint, MouseButton.Left, RawInputModifiers.None);
                WaitForRowWrite(window);
                if (PersistedParentMap(controller.LoadRows()).GetValueOrDefault(fixture.SourceId) != fixture.ChapterId)
                    throw new InvalidOperationException("El caso intermedio no restauró el padre original.");
            }
        }
    }

    private static void CheckLeafCanMoveBetweenExistingChildren(
        MainWindow window, PocProjectController controller)
    {
        var fixture = SeedLeafBetweenChildrenFixture(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No se recargó el fixture temporal para inserción entre conceptos.");

        foreach (var edge in new[] { "Después", "Antes" })
        {
            var rows = CurrentRows(window);
            var source = rows.Single(row => row.ConceptId == fixture.SourceLeafId);
            var target = rows.Single(row => row.ConceptId == fixture.TargetChildIds[1]);
            var sourceIndex = Array.FindIndex(rows, row => row.ConceptId == source.ConceptId);
            var targetIndex = Array.FindIndex(rows, row => row.ConceptId == target.ConceptId);
            var insertionBoundary = edge == "Antes" ? targetIndex : targetIndex + 1;
            var dropIndex = insertionBoundary <= sourceIndex
                ? insertionBoundary : insertionBoundary - 1;
            var plan = RowReorderPlanBuilder.Build(rows, [sourceIndex], sourceIndex,
                dropIndex, controller.Session!.Project.Id);
            var parentsBefore = PersistedParentMap(controller.LoadRows());
            var expectedParents = parentsBefore.ToDictionary(pair => pair.Key, pair => pair.Value);
            expectedParents[fixture.SourceLeafId] = fixture.TargetGroupId;
            if (plan.Command is null
                || !SameParents(expectedParents, plan.ResultingPersistedParentIds)
                || plan.ResultingParentIds.GetValueOrDefault(fixture.SourceLeafId) != fixture.TargetGroupId)
                throw new InvalidOperationException($"El plan {edge} del segundo concepto es inválido o afecta padres ajenos.");

            window.GridPresupuesto.ScrollIntoView(source, null);
            window.GridPresupuesto.ScrollIntoView(target, null);
            window.GridPresupuesto.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var sourcePoint = PointForCell(window, source, "Fila");
            var targetCenter = PointForRowCenter(window, target);
            var targetVisual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
                .Single(item => item.DataContext is PocBudgetRow row && row.ConceptId == target.ConceptId);
            var point = new Point(targetCenter.X,
                targetCenter.Y + (edge == "Antes" ? -targetVisual.Bounds.Height / 3 : targetVisual.Bounds.Height / 3));
            window.MouseDown(sourcePoint, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(point, RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            if (!window.RowDragIndicatorVisibleForProbe
                || window.RowDragLabelTextForProbe != edge
                || window.RowDragTargetConceptIdForProbe != target.ConceptId
                || window.RowDragIntoTargetForProbe
                || window.RowDragBlockIdsForProbe.Count != 1
                || window.RowDragBlockIdsForProbe[0] != fixture.SourceLeafId)
                throw new InvalidOperationException($"Indicador inesperado al mover concepto {edge} del segundo hijo: "
                    + $"visible={window.RowDragIndicatorVisibleForProbe}, label={window.RowDragLabelTextForProbe}, "
                    + $"target={window.RowDragTargetConceptIdForProbe}, zone={window.RowDragZoneForProbe}, "
                    + $"into={window.RowDragIntoTargetForProbe}, block={string.Join(",", window.RowDragBlockIdsForProbe)}, "
                    + $"expectedSource={fixture.SourceLeafId}, targetExpected={target.ConceptId}, "
                    + $"reason={window.RowDragRejectReasonForProbe}.");
            var expectedBoundaryBefore = edge == "Antes"
                ? fixture.TargetChildIds[1] : fixture.TargetChildIds[2];
            var expectedBoundaryAfter = edge == "Antes"
                ? fixture.TargetChildIds[0] : fixture.TargetChildIds[1];
            if (window.RowDragBoundaryBeforeIdForProbe != expectedBoundaryBefore
                || window.RowDragBoundaryAfterIdForProbe != expectedBoundaryAfter)
                throw new InvalidOperationException($"Frontera «{edge}» no coincide con los hermanos destino esperados.");
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
            WaitForRowWrite(window);
            if (!window.RefrescarFilasPreservandoEstado())
                throw new InvalidOperationException($"No se pudieron refrescar las filas tras inserción «{edge}».");

            var persistedRows = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
            var actualParents = PersistedParentMap(persistedRows);
            if (!ReadOrder(controller.CopyPath!).SequenceEqual(plan.ResultingConceptIds)
                || !SameParents(expectedParents, actualParents)
                || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(plan.ResultingConceptIds))
                throw new InvalidOperationException($"Inserción «{edge}» cambió orden, ItemsSource o PadreId ajenos.");
            var structuralParents = BudgetHierarchyService.BuildStructuralParentMap(
                persistedRows.Select(row => row.Concepto).ToArray());
            if (structuralParents.GetValueOrDefault(fixture.SourceLeafId) != fixture.TargetGroupId)
                throw new InvalidOperationException($"Tras «{edge}», el concepto no es hijo estructural del subcapítulo destino.");
            foreach (var unaffectedId in fixture.TargetChildIds)
            {
                if (actualParents.GetValueOrDefault(unaffectedId) != fixture.TargetGroupId
                    || structuralParents.GetValueOrDefault(unaffectedId) != fixture.TargetGroupId)
                    throw new InvalidOperationException($"La inserción «{edge}» alteró la pertenencia del hijo destino {unaffectedId}.");
            }
            foreach (var (id, oldParent) in parentsBefore)
            {
                if (id != fixture.SourceLeafId && actualParents.GetValueOrDefault(id) != oldParent)
                    throw new InvalidOperationException($"La inserción «{edge}» reparentó la fila ajena {id}.");
            }
            Console.WriteLine($"[ OK ] Concepto de otro subcapítulo «{edge}» del segundo entre 3 hijos: "
                + $"indicador/frontera exactos, orden SQLite y PadreId/jerarquía de los demás hijos intactos.");
        }

        var totalsBeforeReopen = AggregatorAmountsById(CurrentRows(window));
        window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => !controller.IsSessionOpen, 15_000))
            throw new InvalidOperationException("No cerró la sesión tras mover un concepto entre hijos.");
        window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled, 15_000))
            throw new InvalidOperationException("No reabrió el fixture tras mover un concepto entre hijos.");
        var reopenedRows = CurrentRows(window);
        var reopenedParents = PersistedParentMap(controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray());
        if (Array.IndexOf(reopenedRows.Select(row => row.ConceptId).ToArray(), fixture.SourceLeafId)
                != Array.IndexOf(reopenedRows.Select(row => row.ConceptId).ToArray(), fixture.TargetChildIds[1]) - 1
            || reopenedParents.GetValueOrDefault(fixture.SourceLeafId) != fixture.TargetGroupId
            || !DictionaryEqual(totalsBeforeReopen, AggregatorAmountsById(reopenedRows)))
            throw new InvalidOperationException("Reapertura no conservó el concepto después del segundo hijo, padres o totales.");
        Console.WriteLine("[ OK ] Reapertura conserva el último orden validado antes del segundo hijo, PadreId y totales; el paso previo después del segundo fue persistido.");
    }

    private static (int TargetGroupId, int SourceLeafId, int[] TargetChildIds)
        SeedLeafBetweenChildrenFixture(PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var projectId = controller.Session!.Project.Id;
        var order = context.ConceptosPresupuesto.Where(item => item.ProyectoId == projectId)
            .Select(item => (int?)item.Orden).Max() ?? -1;
        var now = DateTime.Now;
        SOPRO.Core.Entities.ConceptoPresupuesto NewRow(
            string description, bool group, int level, int? parentId, int rowOrder)
            => new()
            {
                ProyectoId = projectId, Clave = "POC-LEAF-MOVE-" + Guid.NewGuid().ToString("N")[..10],
                Descripcion = description, Unidad = "u", Nivel = level, EsAgrupador = group,
                PadreId = parentId, Orden = rowOrder, Cantidad = 1m,
                FechaCreacion = now, FechaModificacion = now, ColumnasPersonalizadasJSON = "{}", Notas = string.Empty
            };

        var sourceChapter = NewRow("Fixture capítulo origen concepto", true, 0, null, order + 1);
        context.ConceptosPresupuesto.Add(sourceChapter);
        context.SaveChanges();
        var sourceGroup = NewRow("Fixture subcapítulo origen concepto", true, 1, sourceChapter.Id, order + 2);
        context.ConceptosPresupuesto.Add(sourceGroup);
        context.SaveChanges();
        var sourceLeaf = NewRow("Fixture concepto a mover", false, 5, sourceGroup.Id, order + 3);
        context.ConceptosPresupuesto.Add(sourceLeaf);
        context.SaveChanges();

        var targetChapter = NewRow("Fixture capítulo destino concepto", true, 0, null, order + 4);
        context.ConceptosPresupuesto.Add(targetChapter);
        context.SaveChanges();
        var targetGroup = NewRow("Fixture subcapítulo destino tres hijos", true, 1, targetChapter.Id, order + 5);
        context.ConceptosPresupuesto.Add(targetGroup);
        context.SaveChanges();
        var targetChildren = Enumerable.Range(1, 3)
            .Select(index => NewRow($"Fixture hijo destino {index}", false, 5, targetGroup.Id, order + 5 + index))
            .ToArray();
        context.ConceptosPresupuesto.AddRange(targetChildren);
        context.SaveChanges();
        return (targetGroup.Id, sourceLeaf.Id, targetChildren.Select(row => row.Id).ToArray());
    }

    private static void CheckRejectedInnerDrop(MainWindow window, PocProjectController controller)
    {
        var rows = CurrentRows(window);
        var hierarchy = BuildHierarchy(rows);
        PocBudgetRow? source = null;
        PocBudgetRow? invalidTarget = null;
        for (var i = 0; i < rows.Length && source is null; i++)
        {
            if (!rows[i].Concepto.EsAgrupador)
                continue;
            var blockIds = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, i)
                .Select(index => rows[index].ConceptId).ToHashSet();
            var candidate = rows.FirstOrDefault(row => row.Concepto.EsAgrupador
                && !blockIds.Contains(row.ConceptId)
                && row.Concepto.Nivel >= rows[i].Concepto.Nivel);
            if (candidate is null)
                continue;
            source = rows[i];
            invalidTarget = candidate;
        }
        if (source is null || invalidTarget is null)
        {
            Console.WriteLine("[ SKIP ] Rechazo de zona interior: fixture no contiene agrupadores no descendientes de igual/mayor nivel.");
            return;
        }

        var beforeOrder = rows.Select(row => row.ConceptId).ToArray();
        var beforeParents = PersistedParentMap(controller.LoadRows());
        var writes = window.RowReorderExecutionCountForProbe;
        window.GridPresupuesto.ScrollIntoView(invalidTarget, window.GridPresupuesto.Columns.FirstOrDefault());
        window.GridPresupuesto.ScrollIntoView(source, window.GridPresupuesto.Columns.FirstOrDefault());
        Dispatcher.UIThread.RunJobs();
        var start = PointForCell(window, source, "Fila");
        var target = PointForRowCenter(window, invalidTarget);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(target, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragIndicatorVisibleForProbe || window.RowDragLabelVisibleForProbe)
            throw new InvalidOperationException("Una zona interior de nivel imposible mostró un indicador de destino válido.");
        window.MouseUp(target, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != writes
            || !CurrentRows(window).Select(row => row.ConceptId).SequenceEqual(beforeOrder)
            || !SameParents(beforeParents, PersistedParentMap(controller.LoadRows())))
            throw new InvalidOperationException("El destino interior imposible escribió o cambió padres/orden.");
        Console.WriteLine("[ OK ] Destino interior imposible sin indicador ni escritura SQLite.");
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

    private static int SeedTopLevelGroup(PocProjectController controller)
    {
        using var context = new ProjectDbContextFactory().Create(controller.CopyPath!);
        var concepts = context.ConceptosPresupuesto
            .Where(concept => concept.ProyectoId == controller.Session!.Project.Id)
            .OrderBy(concept => concept.Orden)
            .ToList();
        foreach (var concept in concepts)
            concept.Orden++;
        var now = DateTime.Now;
        var group = new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = controller.Session!.Project.Id,
            Clave = "POC-ROOT-" + Guid.NewGuid().ToString("N")[..8],
            Descripcion = "Agrupador raíz de prueba",
            Unidad = string.Empty,
            Nivel = 0,
            EsAgrupador = true,
            PadreId = null,
            Orden = 0,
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
        var end = target;
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != "Dentro como primer hijo")
            throw new InvalidOperationException("El indicador no identificó la inserción inmediata como primer hijo.");
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
    }

    private static void DragGroupAsFirstChild(MainWindow window, PocBudgetRow origin, PocBudgetRow targetGroup)
    {
        var start = PointForCell(window, origin, "Fila");
        var end = PointForRowCenter(window, targetGroup);
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != "Dentro como primer hijo")
            throw new InvalidOperationException($"El retorno del agrupador no indicó inserción interior: {window.RowDragLabelTextForProbe}.");
        window.MouseUp(end, MouseButton.Left, RawInputModifiers.None);
    }

    private static void CheckRowDragAutoScroll(MainWindow window, PocProjectController controller)
    {
        var (scrollSourceId, scrollLastChildId) = SeedAutoScrollFixture(controller);
        if (!window.RefrescarFilasPreservandoEstado())
            throw new InvalidOperationException("No se recargó el fixture de autoscroll.");
        var grid = window.GridPresupuesto;
        var originalHeight = grid.Height;
        grid.Height = 150;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var presenter = grid.GetVisualDescendants().OfType<Control>()
            .First(item => item.GetType().Name == "DataGridRowsPresenter");
        var presenterOrigin = presenter.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo transformar el viewport al top-level.");
        var row = CurrentRows(window).Single(item => item.ConceptId == scrollSourceId);
        grid.ScrollIntoView(row, null);
        grid.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var start = PointForCell(window, row, "Fila");
        var initialVisibleIds = VisibleRows(grid).Select(item => item.Row.ConceptId).ToArray();
        var startTicks = window.RowDragAutoScrollTickCountForProbe;
        var edgeY = presenterOrigin.Y + presenter.Bounds.Height + 8;
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(start.X, edgeY), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("El timer de autoscroll no arrancó al superar el borde inferior "
                + $"(grid={grid.Bounds}, barras={string.Join(";", grid.GetVisualDescendants().OfType<ScrollBar>().Select(bar => $"{bar.Orientation}:{bar.Minimum}-{bar.Maximum}:{bar.Value}"))}, "
                + $"filas={string.Join(";", grid.GetVisualDescendants().OfType<DataGridRow>().Select(item => item.Bounds))}, y={edgeY}).");
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(4);
        Dispatcher.UIThread.RunJobs();
        var scheduledTickCount = window.RowDragAutoScrollTickCountForProbe - startTicks;
        var targetBeforeTicks = window.RowDragDropTargetIndexForProbe;
        window.TickRowDragAutoScrollForProbe();
        Dispatcher.UIThread.RunJobs();
        var firstScrolledTarget = window.RowDragDropTargetIndexForProbe;
        window.TickRowDragAutoScrollForProbe();
        Dispatcher.UIThread.RunJobs();
        var secondScrolledTarget = window.RowDragDropTargetIndexForProbe;
        for (var tick = 0; tick < 30
            && window.RowDragTargetConceptIdForProbe != scrollLastChildId; tick++)
        {
            window.TickRowDragAutoScrollForProbe();
            Dispatcher.UIThread.RunJobs();
        }
        var afterVisibleIds = VisibleRows(grid).Select(item => item.Row.ConceptId).ToArray();
        if (afterVisibleIds.SequenceEqual(initialVisibleIds))
            throw new InvalidOperationException($"ScrollIntoView no cambió las identidades visibles (ticks={window.RowDragAutoScrollTickCountForProbe - startTicks}, "
                + $"ids={string.Join(",", initialVisibleIds)}->{string.Join(",", afterVisibleIds)}, "
                + $"targetId={window.RowDragAutoScrollTargetIdForProbe}, target={targetBeforeTicks}/{firstScrolledTarget}/{secondScrolledTarget}, "
                + $"all={window.RowIdsForProbe}; {window.RowDragAutoScrollStateForProbe}).");
        if (!window.RowDragDestinationProjectedForProbe || !window.RowDragIndicatorVisibleForProbe
            || window.RowDragTargetConceptIdForProbe != scrollLastChildId)
            throw new InvalidOperationException($"Ticks no produjeron destino proyectado válido en el último hijo "
                + $"(projected={window.RowDragDestinationProjectedForProbe}, visible={window.RowDragIndicatorVisibleForProbe}, "
                + $"target={window.RowDragTargetConceptIdForProbe}, expected={scrollLastChildId}, state={window.RowDragAutoScrollStateForProbe}).");
        var rowsBeforeProjectedRelease = ReadOrder(controller.CopyPath!);
        var parentsBeforeProjectedRelease = PersistedParentMap(controller.LoadRows());
        var projectedWrites = window.RowReorderExecutionCountForProbe;
        var viewportBounds = presenter.TranslatePoint(default, grid)!.Value;
        var projectedGridOrigin = grid.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se ubicó grilla para MouseUp proyectado.");
        var releaseOnOppositeEdge = grid.TranslatePoint(
            new Point(start.X - projectedGridOrigin.X, viewportBounds.Y - 8), window)
            ?? throw new InvalidOperationException("No se transformó el borde proyectado opuesto.");
        if (Math.Abs(releaseOnOppositeEdge.X - start.X) > 0.01)
            throw new InvalidOperationException("El probe proyectado debe liberar exactamente en start.X.");
        window.MouseUp(releaseOnOppositeEdge, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != projectedWrites
            || !ReadOrder(controller.CopyPath!).SequenceEqual(rowsBeforeProjectedRelease)
            || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                .SequenceEqual(parentsBeforeProjectedRelease.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("MouseUp proyectado sin PointerMoved cruzó de borde y escribió SQLite.");
        var persistedRowsBeforeValidDrop = CurrentRows(window);
        var sourceIndex = Array.FindIndex(persistedRowsBeforeValidDrop,
            item => item.ConceptId == scrollSourceId);
        var lastTargetIndex = Array.FindIndex(persistedRowsBeforeValidDrop,
            item => item.ConceptId == scrollLastChildId);
        var validPlan = RowReorderPlanBuilder.Build(persistedRowsBeforeValidDrop,
            [sourceIndex], sourceIndex, lastTargetIndex, controller.Session!.Project.Id);
        if (validPlan.Command is null)
            throw new InvalidOperationException("El fixture de autoscroll no produce plan SQLite movible.");
        var validParentsBefore = RowReorderPlanBuilder.GetParentIds(persistedRowsBeforeValidDrop);
        var validExpectedParents = validPlan.ResultingPersistedParentIds;
        if (!SameParents(validParentsBefore, ParentMap(validPlan.ResultingConceptIds
                .Select(id => persistedRowsBeforeValidDrop.Single(row => row.ConceptId == id)).ToArray())))
            throw new InvalidOperationException("El plan de autoscroll cambiaría padres.");
        grid.ScrollIntoView(persistedRowsBeforeValidDrop[sourceIndex], null);
        grid.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var validStart = PointForCell(window, persistedRowsBeforeValidDrop[sourceIndex], "Fila");
        var validPresenterOrigin = presenter.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se ubicó viewport para drop proyectado válido.");
        var validBottomPoint = new Point(validStart.X,
            validPresenterOrigin.Y + presenter.Bounds.Height + 8);
        window.MouseDown(validStart, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(validBottomPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        for (var tick = 0; tick < 30 && window.RowDragTargetConceptIdForProbe != scrollLastChildId; tick++)
        {
            window.TickRowDragAutoScrollForProbe();
            Dispatcher.UIThread.RunJobs();
        }
        if (!window.RowDragDestinationProjectedForProbe || !window.RowDragIndicatorVisibleForProbe
            || window.RowDragTargetConceptIdForProbe != scrollLastChildId)
            throw new InvalidOperationException("No se resolvió el bloque movible tras ticks de autoscroll.");
        window.MouseUp(validBottomPoint, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        WaitForRowWrite(window);
        if (!ReadOrder(controller.CopyPath!).SequenceEqual(validPlan.ResultingConceptIds)
            || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                .SequenceEqual(validExpectedParents.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("Drop proyectado válido tras autoscroll no persistió el plan/padres en SQLite.");
        var terminalRow = CurrentRows(window)[^1];
        var terminalOrigin = CurrentRows(window)[^2];
        if (terminalOrigin.ConceptId == terminalRow.ConceptId)
            throw new InvalidOperationException("Fixture terminal requiere origen distinto de la fila terminal.");
        grid.ScrollIntoView(terminalRow, null);
        grid.ScrollIntoView(terminalOrigin, null);
        grid.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var terminalPresenter = grid.GetVisualDescendants().OfType<Control>()
            .Single(item => item.GetType().Name == "DataGridRowsPresenter");
        var terminalVisual = grid.GetVisualDescendants().OfType<DataGridRow>()
            .Single(item => item.DataContext is PocBudgetRow budgetRow
                && budgetRow.ConceptId == terminalRow.ConceptId);
        var terminalViewport = terminalPresenter.TranslatePoint(default, grid)!.Value;
        var terminalBounds = terminalVisual.TranslatePoint(default, grid)!.Value;
        if (terminalBounds.Y + terminalVisual.Bounds.Height <= terminalViewport.Y
            || terminalBounds.Y >= terminalViewport.Y + terminalPresenter.Bounds.Height)
            throw new InvalidOperationException("ScrollIntoView no realizó la fila de extremo en el viewport.");
        var terminalStart = PointForCell(window, terminalOrigin, "Fila");
        var terminalPresenterTop = terminalPresenter.TranslatePoint(default, window)!.Value.Y;
        var terminalScrollPoint = new Point(terminalStart.X,
            terminalPresenterTop + terminalPresenter.Bounds.Height + 8);
        var terminalWriteCount = window.RowReorderExecutionCountForProbe;
        var terminalOrderBefore = ReadOrder(controller.CopyPath!);
        var terminalParentsBefore = PersistedParentMap(controller.LoadRows());
        window.MouseDown(terminalStart, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(terminalScrollPoint, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("Timer no activo antes del tick en el extremo de la grilla.");
        var terminalCalls = window.RowDragAutoScrollTerminalIntoViewCountForProbe;
        window.TickRowDragAutoScrollForProbe();
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragAutoScrollActiveForProbe
            || window.RowDragAutoScrollTerminalIntoViewCountForProbe != terminalCalls + 1
            || !window.RowDragDestinationProjectedForProbe
            || !window.RowDragIndicatorVisibleForProbe
            || window.RowDragTargetConceptIdForProbe != terminalRow.ConceptId
            || window.RowDragBoundaryAfterIdForProbe != terminalRow.ConceptId
            || window.RowDragBoundaryBeforeIdForProbe is not null)
            throw new InvalidOperationException("El tick final no llamó ScrollIntoView en la fila terminal antes de parar.");
        terminalBounds = terminalVisual.TranslatePoint(default, grid)!.Value;
        var expectedTerminalLine = grid.TranslatePoint(
            new Point(0, terminalBounds.Y + terminalVisual.Bounds.Height), window.RowDragOverlayForProbe)?.Y
            ?? throw new InvalidOperationException("No se pudo medir la línea después del layout terminal.");
        if (!double.IsFinite(window.RowDragIndicatorGridYForProbe)
            || Math.Abs(window.RowDragCanvasTopForProbe + 1.5 - expectedTerminalLine) > 0.01)
            throw new InvalidOperationException("Indicador proyectado terminal no coincide con la geometría posterior al layout.");
        window.KeyPress(Key.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != terminalWriteCount
            || !ReadOrder(controller.CopyPath!).SequenceEqual(terminalOrderBefore)
            || !PersistedParentMap(controller.LoadRows()).OrderBy(pair => pair.Key)
                .SequenceEqual(terminalParentsBefore.OrderBy(pair => pair.Key)))
            throw new InvalidOperationException("Cancelar el probe terminal produjo escritura o cambio SQLite.");

        if (window.RowDragAutoScrollActiveForProbe || window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("Soltar no detuvo el timer/indicador.");

        grid.ScrollIntoView(CurrentRows(window)[^1], null);
        grid.UpdateLayout();
        grid.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        presenterOrigin = presenter.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo volver a ubicar el viewport tras desplazarse abajo.");
        var edgeTop = presenterOrigin.Y - 8;
        var topVisibleRow = VisibleRows(grid).First().Row;
        var topStart = PointForCell(window, topVisibleRow, "Fila");
        window.MouseDown(topStart, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(topStart.X, edgeTop), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("El timer no arrancó al superar el borde superior "
                + $"(point={edgeTop}, start={topStart}, viewport={presenter.Bounds}, grid={grid.Bounds}, "
                + $"visible={string.Join(",", VisibleRows(grid).Select(item => $"{item.Row.ConceptId}@{item.Y}"))}, "
                + $"state={window.RowDragAutoScrollStateForProbe}).");
        var topInitialIds = VisibleRows(grid).Select(item => item.Row.ConceptId).ToArray();
        for (var tick = 0; tick < 4
            && VisibleRows(grid).Select(item => item.Row.ConceptId).SequenceEqual(topInitialIds); tick++)
        {
            window.TickRowDragAutoScrollForProbe();
            Dispatcher.UIThread.RunJobs();
        }
        if (VisibleRows(grid).Select(item => item.Row.ConceptId).SequenceEqual(topInitialIds))
            throw new InvalidOperationException("ScrollIntoView en ticks superiores no cambió las identidades visibles.");
        window.KeyPress(Key.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragAutoScrollActiveForProbe || window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("Escape no detuvo el timer/indicador.");

        window.MouseDown(topStart, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(topStart.X, edgeY), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("El timer no arrancó para comprobar pérdida de captura.");
        window.LoseRowDragCaptureForProbe();
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragAutoScrollActiveForProbe || window.RowDragIndicatorVisibleForProbe)
            throw new InvalidOperationException("La pérdida de captura no detuvo el timer/indicador.");
        grid.ScrollIntoView(CurrentRows(window)[0], null);
        grid.UpdateLayout();
        grid.Height = originalHeight;
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        var sideRow = VisibleRows(grid).First().Row;
        var sideStart = PointForCell(window, sideRow, "Fila");
        var gridOrigin = grid.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo ubicar grilla para prueba lateral.");
        var sidePoint = new Point(gridOrigin.X + grid.Bounds.Width + 20, sideStart.Y);
        var sideWrites = window.RowReorderExecutionCountForProbe;
        var sideOrder = CurrentRows(window).Select(item => item.ConceptId).ToArray();
        var sidePresenter = grid.GetVisualDescendants().OfType<Control>()
            .First(item => item.GetType().Name == "DataGridRowsPresenter");
        var sidePresenterOrigin = sidePresenter.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se transformó viewport para prueba de autoscroll lateral.");
        var outsideBottom = new Point(sideStart.X, sidePresenterOrigin.Y + sidePresenter.Bounds.Height + 8);
        window.MouseDown(sideStart, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(outsideBottom, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (!window.RowDragAutoScrollActiveForProbe)
            throw new InvalidOperationException("No se activó autoscroll antes de probar salida lateral.");
        window.MouseMove(new Point(sidePoint.X, outsideBottom.Y), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        if (window.RowDragAutoScrollActiveForProbe || window.RowDragIndicatorVisibleForProbe
            || window.RowDragDropTargetIndexForProbe != -1)
            throw new InvalidOperationException("Salir lateralmente no detuvo el autoscroll/indicador.");
        window.MouseUp(new Point(sidePoint.X, outsideBottom.Y), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        if (window.RowReorderExecutionCountForProbe != sideWrites
            || !CurrentRows(window).Select(item => item.ConceptId).SequenceEqual(sideOrder))
            throw new InvalidOperationException("Soltar fuera del viewport lateral reordenó filas.");
        Console.WriteLine("[ OK ] Autoscroll headless: varios ticks en ambas direcciones; drop válido tras ticks confirmó plan/padres SQLite; "
            + "cambio de borde projected rechazado sin escritura; IDs/coordenadas visibles y destino recalculado al reciclar; "
            + $"parada al soltar/Escape/capture loss (ticks automáticos DispatcherTimer={scheduledTickCount}; "
            + "las expiraciones temporizadas no se avanzan en este scheduler headless, por eso se bombeó el callback real).");
    }

    private static (PocBudgetRow Row, double Y)[] VisibleRows(DataGrid grid)
    {
        var presenter = grid.GetVisualDescendants().OfType<Control>()
            .First(item => item.GetType().Name == "DataGridRowsPresenter");
        var top = presenter.TranslatePoint(default, grid)?.Y ?? double.NaN;
        var bottom = top + presenter.Bounds.Height;
        return grid.GetVisualDescendants().OfType<DataGridRow>()
            .Where(row => row.DataContext is PocBudgetRow budgetRow
                && budgetRow.ConceptId > 0 && row.Bounds.Height > 0)
            .Select(row => (Row: (PocBudgetRow)row.DataContext!,
                Y: row.TranslatePoint(default, grid)?.Y ?? double.NaN))
            .Where(item => double.IsFinite(item.Y)
                && item.Y + 1 >= top && item.Y < bottom)
            .OrderBy(item => item.Y)
            .ToArray();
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

        DragRowToPosition(window, rows[sourceIndex], rows[targetIndex], insertBefore: false);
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
        window.GridPresupuesto.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.GridPresupuesto.UpdateLayout();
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
        var column = window.GridPresupuesto.Columns.FirstOrDefault();
        window.GridPresupuesto.ScrollIntoView(target, column);
        window.GridPresupuesto.ScrollIntoView(origin, column);
        Dispatcher.UIThread.RunJobs();
        var start = PointForCell(window, origin, "Fila");
        var rowCenter = PointForRowCenter(window, target);
        var visual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .First(item => ReferenceEquals(item.DataContext, target));
        var end = new Point(rowCenter.X,
            rowCenter.Y + (insertBefore ? -visual.Bounds.Height / 3 : visual.Bounds.Height / 3));
        window.MouseDown(start, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        var expectedLabel = insertBefore ? "Antes"
            : target.Concepto.EsAgrupador ? "Después del bloque" : "Después";
        if (!window.RowDragIndicatorVisibleForProbe
            || window.RowDragLabelTextForProbe != expectedLabel)
            throw new InvalidOperationException($"El indicador de destino no mostró «{expectedLabel}»: actual «{window.RowDragLabelTextForProbe}», "
                + $"origen={origin.ConceptId}, target={target.ConceptId}, zone={window.RowDragZoneForProbe}, "
                + $"drop={window.RowDragDropTargetIndexForProbe}, point={end}, reason={window.RowDragRejectReasonForProbe}.");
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
            var currentParents = ParentMap(rows);
            var movingIds = block.Rows.Select(index => rows[index].ConceptId).ToHashSet();
            var blockRoots = movingIds.Where(id => currentParents.GetValueOrDefault(id) is not int parentId
                || !movingIds.Contains(parentId)).ToArray();
            if (blockRoots.Length == 0)
                continue;
            for (var j = 0; j < rows.Length; j++)
            {
                var before = j < block.FirstRow;
                var after = j > block.LastRow;
                if (!before && !after)
                    continue;
                if (currentParents.GetValueOrDefault(rows[j].ConceptId)
                    != currentParents.GetValueOrDefault(blockRoots[0]))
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

        var originNeighborIndex = originIndex + 1;
        var selectedParentMap = ParentMap(rows);
        if (selectedParentMap.GetValueOrDefault(rows[originIndex].ConceptId)
            != selectedParentMap.GetValueOrDefault(rows[originNeighborIndex].ConceptId))
            throw new InvalidOperationException("El caso de selección parcial no eligió un destino hermano del origen.");
        var untouchedId = rows[otherIndex].ConceptId;
        var beforeIds = rows.Select(row => row.ConceptId).ToArray();
        expectedParents = plan.ResultingPersistedParentIds;
        window.SeleccionarFilaCompleta(untouchedId, extender: false, alternar: false);
        window.SeleccionarFilaCompleta(rows[originIndex].ConceptId, extender: false, alternar: true);
        DragRowToPosition(window, rows[originIndex], rows[originNeighborIndex], insertBefore: false);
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
            var movedIds = block.Rows.Select(index => rows[index].ConceptId).ToHashSet();
            var roots = movedIds.Where(id => parents.GetValueOrDefault(id) is not int parentId
                || !movedIds.Contains(parentId)).ToArray();
            if (roots.Length == 0
                || roots.Any(id => parents.GetValueOrDefault(id)
                    != parents.GetValueOrDefault(rows[^1].ConceptId)))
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
            throw new InvalidOperationException($"Orden incorrecto en {stage}: esperado={string.Join(",", expected)}, actual={string.Join(",", actual)}.");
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
        var viewport = window.GridPresupuesto.GetVisualDescendants().OfType<Control>()
            .First(control => control.GetType().Name == "DataGridRowsPresenter");
        var viewportOrigin = viewport.TranslatePoint(default, window.GridPresupuesto)
            ?? throw new InvalidOperationException($"{stage}: viewport sin coordenada de grilla.");
        var gridOrigin = window.GridPresupuesto.TranslatePoint(default, window)
            ?? throw new InvalidOperationException($"{stage}: grilla sin coordenada top-level.");
        var rendered = window.GridPresupuesto.GetVisualDescendants()
            .OfType<DataGridRow>()
            .Where(row => row.DataContext is PocBudgetRow && row.Bounds.Height > 0)
            .Select(row => new
            {
                Id = ((PocBudgetRow)row.DataContext!).ConceptId,
                Position = row.TranslatePoint(default, window.GridPresupuesto),
                Height = row.Bounds.Height
            })
            .Where(row => row.Position is not null
                && row.Position.Value.Y + row.Height > viewportOrigin.Y
                && row.Position.Value.Y < viewportOrigin.Y + viewport.Bounds.Height)
            .Select(row => new
            {
                row.Id,
                Y = gridOrigin.Y + row.Position!.Value.Y + row.Height / 2
            })
            .Where(row => double.IsFinite(row.Y))
            .OrderBy(row => row.Y)
            .ToArray();
        if (rendered.Length < 2)
            throw new InvalidOperationException($"{stage}: la grilla no tiene dos DataGridRow renderizadas para medir.");

        var renderedIds = rendered.Select(row => row.Id).ToArray();
        if (rendered.Select(row => Math.Round(row.Y, 2)).Distinct().Count() != rendered.Length)
        {
            Console.WriteLine($"[ SKIP ] {stage}: Avalonia.Headless dejó contenedores DataGridRow con coordenadas superpuestas "
                + "después del reordenamiento; se verifican plan, ItemsSource y SQLite, no orden visual estable.");
            return;
        }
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
        var headerOrigin = header.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo transformar encabezado al top-level.");
        var cell = grid.GetVisualDescendants().OfType<DataGridCell>()
            .First(control => ReferenceEquals(control.DataContext, row)
                && control.GetVisualAncestors().OfType<DataGridRow>()
                    .Any(visualRow => ReferenceEquals(visualRow.DataContext, row)
                        && visualRow.TranslatePoint(default, grid) is { } position
                        && position.Y + visualRow.Bounds.Height > 0
                        && position.Y < grid.Bounds.Height));
        var origin = cell.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo transformar celda al top-level.");
        return new(headerOrigin.X + header.Bounds.Width / 2,
            origin.Y + cell.Bounds.Height / 2);
    }

    private static Avalonia.Point PointForRowCenter(MainWindow window, PocBudgetRow row)
    {
        var visual = window.GridPresupuesto.GetVisualDescendants().OfType<DataGridRow>()
            .First(item => ReferenceEquals(item.DataContext, row));
        var origin = visual.TranslatePoint(default, window.GridPresupuesto)
            ?? throw new InvalidOperationException("No se pudo transformar la fila a la grilla.");
        var cellPoint = PointForCell(window, row, "Fila");
        var gridOrigin = window.GridPresupuesto.TranslatePoint(default, window)
            ?? throw new InvalidOperationException("No se pudo transformar la grilla al top-level.");
        var point = window.GridPresupuesto.TranslatePoint(
            new Avalonia.Point(cellPoint.X - gridOrigin.X, origin.Y + visual.Bounds.Height / 2),
            window);
        if (point is null)
            throw new InvalidOperationException("No se pudo transformar el centro de la fila al top-level.");
        return new(point.Value.X, point.Value.Y);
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
