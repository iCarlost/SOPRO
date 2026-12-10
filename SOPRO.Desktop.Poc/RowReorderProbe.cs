using Microsoft.EntityFrameworkCore;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;
using System.Globalization;

namespace Sopro.DesktopPoc;

/// <summary>Prueba de modelo/planes y persistencia de reordenamiento sobre una copia temporal.</summary>
public static class RowReorderProbe
{
    public static int Run(string[] args)
    {
        string? workspace = null;
        PocProjectController? controller = null;
        try
        {
            CheckSelectionModel();
            CheckCanonicalPlans();

            workspace = GetOption(args, "--workspace")
                ?? Path.Combine(Path.GetTempPath(), "SOPRO-PoC-reorder-" + Guid.NewGuid().ToString("N"));
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);

            var original = PocProjectController.FindDefaultFixturePath();
            var originalHash = PocProjectController.HashFileSha256(original);
            var sourceCopy = Path.Combine(workspace, Path.GetFileName(original));
            File.Copy(original, sourceCopy, overwrite: true);
            var projectWorkspace = Path.Combine(workspace, "workspace");
            controller = new PocProjectController(new ProjectWorkspaceService(
                projectWorkspace, Path.Combine(projectWorkspace, "DatosLocales")));
            controller.PrepareCopyAndOpen(sourceCopy, "PoC reordenamiento headless");

            var initialRows = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
            if (initialRows.Length < 2)
                throw new InvalidOperationException("El fixture no contiene filas suficientes.");
            var projectId = controller.Session!.Project.Id;

            var nestedAggregator = FindNestedAggregator(initialRows);
            var nestedHierarchy = BuildHierarchy(initialRows);
            var nestedBlock = BudgetGridInteractionService.BuildRowDragBlock(
                nestedAggregator, [nestedAggregator], nestedHierarchy);
            if (!nestedBlock.IsValid || nestedBlock.Rows.Count < 3 || !nestedBlock.ExpandedHierarchy)
                throw new InvalidOperationException("El bloque de agrupador anidado no incluyó toda su descendencia.");

            var move = BuildMoveFromAdjacentConcepts(initialRows, projectId);
            if (move.Command is null || move.Placement.IsNoOp)
                throw new InvalidOperationException("No se pudo crear un plan de movimiento real desde filas hermanas.");
            var committed = BudgetPersistenceService.ExecuteReorderCommand(
                new ProjectDbContextFactory(), controller.CopyPath!, move.Command);
            if (!committed.IsCommitted)
                throw new InvalidOperationException($"Reordenamiento no confirmado: {committed.Status} {committed.Message}");
            AssertSequence(controller.LoadRows(), move.ResultingConceptIds, "orden persistido");
            CheckAggregatorDisplayTotals(controller);
            Console.WriteLine("[ OK ] Reordenamiento confirmado atómicamente y totales de agrupadores recalculados.");

            controller.CloseSession();
            controller.ReopenCopy();
            AssertSequence(controller.LoadRows(), move.ResultingConceptIds, "orden tras reapertura");
            CheckAggregatorDisplayTotals(controller);
            Console.WriteLine("[ OK ] Orden y totales conservados tras cerrar/reabrir la copia.");

            CheckStaleConflict(controller, projectId);
            CheckRollback(controller, projectId);

            if (!string.Equals(originalHash, PocProjectController.HashFileSha256(original), StringComparison.Ordinal))
                throw new InvalidOperationException("El fixture original cambió.");
            Console.WriteLine("[ OK ] Fixture original intacto.");
            Console.WriteLine("RESULTADO: OK — selección, planes canónicos y persistencia headless.");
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

            if (workspace is not null && GetOption(args, "--workspace") is null)
            {
                try { Directory.Delete(workspace, recursive: true); } catch { }
            }
        }
    }

    private static void CheckSelectionModel()
    {
        var ids = new[] { 11, 22, 33, 44, 55 };
        var selection = new RowSelectionModel();
        selection.Select(22, ids, extend: false, toggle: false);
        selection.Select(44, ids, extend: true, toggle: false);
        if (!selection.GetSelectedIndexes(ids).SequenceEqual([1, 2, 3]))
            throw new InvalidOperationException("Shift no seleccionó un rango contiguo completo.");
        selection.Select(33, ids, extend: false, toggle: true);
        if (!selection.GetSelectedIndexes(ids).SequenceEqual([1, 3]))
            throw new InvalidOperationException("Ctrl no conservó una selección discontinua.");
        selection.Reconcile([11, 22, 44, 55]);
        if (!selection.GetSelectedIndexes([11, 22, 44, 55]).SequenceEqual([1, 2]))
            throw new InvalidOperationException("La reconciliación no eliminó la fila desaparecida.");
        Console.WriteLine("[ OK ] Modelo de selección independiente: rango Shift, toggle Ctrl y reconciliación.");
    }

    private static void CheckCanonicalPlans()
    {
        var rows = new[]
        {
            new BudgetHierarchyRow { RowIndex = 0, Tipo = "Capitulo", HasContent = true },
            new BudgetHierarchyRow { RowIndex = 1, Tipo = "Subcapitulo", HasContent = true },
            new BudgetHierarchyRow { RowIndex = 2, Tipo = "Concepto", IsConcept = true, HasContent = true },
            new BudgetHierarchyRow { RowIndex = 3, Tipo = "Capitulo", HasContent = true },
            new BudgetHierarchyRow { RowIndex = 4, Tipo = "Concepto", IsConcept = true, HasContent = true }
        };
        var multi = BudgetGridInteractionService.BuildRowDragBlock(1, [0, 1], rows);
        if (!multi.IsMultiSelection || !multi.Rows.SequenceEqual([0, 1, 2]))
            throw new InvalidOperationException("La selección contigua no expandió agrupadores sin duplicar descendencia.");
        var scattered = BudgetGridInteractionService.BuildRowDragBlock(0, [0, 3], rows);
        if (scattered.IsMultiSelection || !scattered.Rows.SequenceEqual([0, 1, 2]))
            throw new InvalidOperationException("La selección no contigua no degradó al origen como WinForms.");

        CheckPlacement([2, 3], 0, 5, isValid: true, noOp: false, insertion: 0);
        CheckPlacement([2, 3], 1, 5, isValid: true, noOp: false, insertion: 1);
        CheckPlacement([2, 3], 2, 5, isValid: true, noOp: true, insertion: 2);
        CheckPlacement([2, 3], 4, 5, isValid: true, noOp: false, insertion: 3);
        CheckPlacement([2, 3], 5, 5, isValid: false, noOp: false, insertion: -1);
        Console.WriteLine("[ OK ] Planes canónicos: bloques anidados/contiguos, degradación dispersa y límites/no-op.");
    }

    private static void CheckPlacement(
        IReadOnlyList<int> block, int drop, int count, bool isValid, bool noOp, int insertion)
    {
        var placement = BudgetGridInteractionService.ResolveRowDragPlacement(block, drop, count - 1, count);
        if (placement.IsValid != isValid || placement.IsNoOp != noOp
            || placement.InsertionIndex != insertion)
            throw new InvalidOperationException($"Destino {drop} produjo un plan distinto al esperado.");
    }

    private static int FindNestedAggregator(IReadOnlyList<PocBudgetRow> rows)
    {
        var hierarchy = BuildHierarchy(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            if (!rows[i].Concepto.EsAgrupador)
                continue;
            var block = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, i);
            if (block.Count >= 3 && block.Skip(1).Any(index => rows[index].Concepto.EsAgrupador))
                return i;
        }
        throw new InvalidOperationException("El fixture no contiene un agrupador anidado con descendencia.");
    }

    private static BudgetHierarchyRow[] BuildHierarchy(IReadOnlyList<PocBudgetRow> rows)
        => rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
            HasContent = row.ConceptId > 0,
            IsConcept = !row.Concepto.EsAgrupador,
            Importe = row.Concepto.ImporteTotal
        }).ToArray();

    private static RowReorderPlanBuilder.Plan BuildMoveFromAdjacentConcepts(
        IReadOnlyList<PocBudgetRow> rows, int projectId)
    {
        var hierarchy = BuildHierarchy(rows);
        for (var i = 0; i + 1 < rows.Count; i++)
        {
            if (rows[i].Concepto.EsAgrupador || rows[i + 1].Concepto.EsAgrupador)
                continue;
            if (BudgetHierarchyService.FindParentIndex(hierarchy, i)
                != BudgetHierarchyService.FindParentIndex(hierarchy, i + 1))
                continue;

            var plan = RowReorderPlanBuilder.Build(rows, [i], i, i + 1, projectId);
            if (plan.Command is not null)
                return plan;
        }
        throw new InvalidOperationException("El fixture no contiene conceptos hermanos reordenables.");
    }

    private static void CheckStaleConflict(PocProjectController controller, int projectId)
    {
        var rows = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
        var plan = BuildMoveFromAdjacentConcepts(rows, projectId);
        var targets = plan.Command!.Targets.Select(target => new BudgetReorderTarget(
            target.ConceptId,
            target.ExpectedOrder + (target.ConceptId == rows[0].ConceptId ? 100 : 0),
            target.ProposedOrder,
            target.ExpectedLevel,
            target.ExpectedIsAggregator,
            target.ExpectedParentId)).ToArray();
        var stale = new BudgetReorderCommand(projectId, targets);
        var before = ReadOrder(controller.CopyPath!);
        var result = BudgetPersistenceService.ExecuteReorderCommand(
            new ProjectDbContextFactory(), controller.CopyPath!, stale);
        if (result.IsCommitted || result.Status != BudgetOperationStatus.Conflict)
            throw new InvalidOperationException($"El orden obsoleto no se rechazó: {result.Status}.");
        if (!before.SequenceEqual(ReadOrder(controller.CopyPath!)))
            throw new InvalidOperationException("El conflicto stale alteró el orden persistido.");
        Console.WriteLine("[ OK ] Base esperada obsoleta rechazada sin mutación.");
    }

    private static void CheckRollback(PocProjectController controller, int projectId)
    {
        var rows = controller.LoadRows().OrderBy(row => row.Concepto.Orden).ToArray();
        var plan = BuildMoveFromAdjacentConcepts(rows, projectId);
        var before = ReadOrder(controller.CopyPath!);
        using (var context = new ProjectDbContextFactory().Create(controller.CopyPath!))
        {
            context.Database.ExecuteSqlRaw(
                "CREATE TRIGGER [poc_reorder_abort] BEFORE UPDATE OF [Orden] ON [ConceptosPresupuesto] "
                + "BEGIN SELECT RAISE(ABORT, 'probe rollback'); END;");
        }

        var result = BudgetPersistenceService.ExecuteReorderCommand(
            new ProjectDbContextFactory(), controller.CopyPath!, plan.Command);
        using (var context = new ProjectDbContextFactory().Create(controller.CopyPath!))
            context.Database.ExecuteSql($"DROP TRIGGER IF EXISTS [poc_reorder_abort];");
        if (result.IsCommitted || result.Status is not (BudgetOperationStatus.Failed or BudgetOperationStatus.OutcomeUnknown))
            throw new InvalidOperationException($"El trigger no provocó fallo/resultado incierto: {result.Status}.");
        if (!before.SequenceEqual(ReadOrder(controller.CopyPath!)))
            throw new InvalidOperationException("El fallo de escritura dejó un orden parcial en la base.");
        Console.WriteLine($"[ OK ] Fallo de escritura ({result.Status}) sin orden parcial.");
    }

    private static int[] ReadOrder(string path)
    {
        using var context = new ProjectDbContextFactory().CreateReadOnly(path);
        return context.ConceptosPresupuesto.OrderBy(row => row.Orden).ThenBy(row => row.Id)
            .Select(row => row.Id).ToArray();
    }

    private static void AssertSequence(
        IReadOnlyList<PocBudgetRow> rows, IReadOnlyList<int> expected, string label)
    {
        var actual = rows.OrderBy(row => row.Concepto.Orden).Select(row => row.ConceptId);
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"No coincide {label}.");
    }

    private static void CheckAggregatorDisplayTotals(PocProjectController controller)
    {
        var rows = controller.LoadDisplays();
        var hierarchy = rows.Select((row, index) =>
        {
            var isConcept = !row.Concepto.EsAgrupador;
            var type = isConcept ? "Concepto" : row.Concepto.Nivel switch
            {
                0 => "Capitulo",
                1 => "Subcapitulo",
                2 => "Nivel 1",
                3 => "Nivel 2",
                4 => "Nivel 3",
                _ => "Nivel 3"
            };
            var amount = row.ValuesByInternalName.TryGetValue("Importe", out var displayed)
                && decimal.TryParse(displayed?.ToString(), NumberStyles.Currency,
                    CultureInfo.CurrentCulture, out var parsed) ? parsed : row.Concepto.ImporteTotal;
            return new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = isConcept ? "Concepto" : type,
                HasContent = row.Concepto.Id > 0,
                IsConcept = isConcept,
                Importe = amount
            };
        }).ToArray();
        var expected = BudgetHierarchyService.CalculateAggregatorTotals(hierarchy);
        foreach (var pair in expected)
        {
            if (!rows[pair.Key].ValuesByInternalName.TryGetValue("Importe", out var displayed)
                || !decimal.TryParse(displayed?.ToString(), NumberStyles.Currency,
                    CultureInfo.CurrentCulture, out var actual)
                || actual != pair.Value)
                throw new InvalidOperationException(
                    $"Total visible de agrupador no coincide con el cálculo canónico en índice {pair.Key}: "
                    + $"visible={displayed}, esperado={pair.Value}.");
        }
    }

    private static string? GetOption(string[] args, string option)
    {
        for (var i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals(option, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }
}
