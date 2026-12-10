using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Sopro.DesktopPoc;

public static class TypeChangeScenarioProbe
{
    public static void RunCase(string parentWorkspace)
    {
        var workspace = Path.Combine(parentWorkspace, "caso-preliminares");
        Directory.CreateDirectory(workspace);
        var fixture = PocProjectController.FindDefaultFixturePath();
        var fixtureHash = PocProjectController.HashFileSha256(fixture);
        var source = Path.Combine(workspace, Path.GetFileName(fixture));
        File.Copy(fixture, source, overwrite: true);
        var projectWorkspace = Path.Combine(workspace, "workspace");
        var controller = new PocProjectController(new ProjectWorkspaceService(
            projectWorkspace, Path.Combine(projectWorkspace, "DatosLocales")));
        var window = new MainWindow(controller);
        window.Show();
        window.TxtOrigen.Text = source;
        window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.IsEnabled
                && window.GridPresupuesto.ItemsSource?.Cast<object>().Any() == true))
            throw new InvalidOperationException("Caso Preliminares: no se abrió la copia temporal.");

        try
        {
            var originalRows = CurrentRows(window);
            var preliminares = FindRow(originalRows, "PRELIMINARES", aggregator: true);
            var concepto1 = FindConcept(originalRows, "1");
            var concepto2 = FindConcept(originalRows, "2");
            var concepto3 = FindConcept(originalRows, "3");
            var limpiezaIndex = BudgetHierarchyService.FindParentIndex(BuildHierarchy(originalRows),
                Array.IndexOf(originalRows, concepto3));
            if (limpiezaIndex < 0)
                throw new InvalidOperationException("Concepto 3 no tiene agrupador Limpieza.");
            var limpiezaId = originalRows[limpiezaIndex].ConceptId;
            if (!originalRows[limpiezaIndex].Descripcion.Contains("LIMPIEZA", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("El padre inicial del concepto 3 no es Limpieza.");

            var beforeRootTotal = ParseMoney(FindRow(originalRows, "OBRA:", true).Importe);
            var beforePrelimTotal = ParseMoney(preliminares.Importe);
            var concept1Amount = ParseMoney(concepto1.Importe);
            var concept2Amount = ParseMoney(concepto2.Importe);
            var concept3Amount = ParseMoney(concepto3.Importe);
            var persistedBefore = ReadSqliteAmounts(controller.CopyPath!);
            var expectedRootPersisted = originalRows.Where(row => !row.Concepto.EsAgrupador)
                .Sum(row => persistedBefore[row.ConceptId]);
            var expectedPrelimPersisted = persistedBefore[concepto1.ConceptId]
                + persistedBefore[concepto2.ConceptId];
            var expectedCleaningPersisted = expectedPrelimPersisted + persistedBefore[concepto3.ConceptId];
            if (beforePrelimTotal != concept1Amount + concept2Amount)
                throw new InvalidOperationException("Total inicial de Preliminares no coincide con conceptos 1+2.");

            var oldHierarchy = BuildHierarchy(originalRows);
            var prelimIndex = Array.IndexOf(originalRows, preliminares);
            var block = BudgetHierarchyService.CollectHierarchicalBlock(oldHierarchy, prelimIndex);
            if (!block.Select(index => originalRows[index].ConceptId).ToHashSet()
                    .SetEquals([preliminares.ConceptId, concepto1.ConceptId, concepto2.ConceptId]))
                throw new InvalidOperationException("El bloque Preliminares no contiene exactamente agrupador e hijas 1/2.");
            var plan = RowReorderPlanBuilder.BuildAdjacentMove(
                originalRows, [prelimIndex], prelimIndex, false, controller.Session!.Project.Id);
            if (plan.Command is null)
                throw new InvalidOperationException("No se pudo preparar el plan canónico para mover Preliminares.");

            window.SeleccionarFilaCompleta(preliminares.ConceptId, extender: false, alternar: false);
            window.BtnMoverFilaAbajo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!WaitUntil(() => !window.ReordenamientoFilasOcupado))
                throw new InvalidOperationException("Movimiento de Preliminares no terminó.");
            var movedRows = CurrentRows(window);
            AssertIds(movedRows, plan.ResultingConceptIds, "movimiento Preliminares debajo de Limpieza/concepto 3");
            if (!ReadSqliteOrder(controller.CopyPath!).SequenceEqual(plan.ResultingConceptIds))
                throw new InvalidOperationException("SQLite no contiene el orden esperado tras mover Preliminares.");

            preliminares = movedRows.Single(row => row.ConceptId == preliminares.ConceptId);
            var changed = controller.EditAggregatorType(preliminares, "Nivel 1");
            if (!changed.IsCommitted)
                throw new InvalidOperationException($"Cambio a Nivel 1 no confirmado: {changed.Status}: {changed.Message}");
            if (!window.RefrescarFilasPreservandoEstado())
                throw new InvalidOperationException("La grilla no se reconcilió tras cambiar Tipo.");

            var changedRows = CurrentRows(window);
            preliminares = changedRows.Single(row => row.ConceptId == preliminares.ConceptId);
            AssertParents(changedRows, preliminares.ConceptId, limpiezaId,
                concepto1.ConceptId, concepto2.ConceptId, concepto3.ConceptId);
            var expectedCleaningTotal = beforePrelimTotal + concept3Amount;
            var cleaningAfter = changedRows.Single(row => row.ConceptId == limpiezaId);
            var prelimAfter = changedRows.Single(row => row.ConceptId == preliminares.ConceptId);
            if (ParseMoney(prelimAfter.Importe) != beforePrelimTotal
                || ParseMoney(cleaningAfter.Importe) != expectedCleaningTotal
                || ParseMoney(changedRows[0].Importe) != beforeRootTotal)
                throw new InvalidOperationException("Totales de Preliminares, Limpieza u obra no coinciden con los esperados.");
            if (prelimAfter.Tipo != "Nivel 1"
                || window.LeerTextoCeldaRenderizada(prelimAfter.ConceptId, "Tipo") != "Nivel 1")
                throw new InvalidOperationException("El Tipo Nivel 1 no coincide en VM/renderizado.");
            if (!ReadSqliteOrder(controller.CopyPath!).SequenceEqual(plan.ResultingConceptIds))
                throw new InvalidOperationException("El cambio de Tipo alteró el orden de SQLite inesperadamente.");
            AssertSqliteTotals(controller.CopyPath!, limpiezaId, preliminares.ConceptId,
                expectedRootPersisted, expectedPrelimPersisted, expectedCleaningPersisted);

            window.BtnCerrar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!WaitUntil(() => !controller.IsSessionOpen))
                throw new InvalidOperationException("No se cerró la sesión antes de reabrir.");
            window.BtnReabrir.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!WaitUntil(() => controller.IsSessionOpen
                    && window.GridPresupuesto.ItemsSource?.Cast<object>().Any() == true))
                throw new InvalidOperationException("No se reabrió la copia tras el cambio.");
            var reopened = CurrentRows(window);
            AssertIds(reopened, plan.ResultingConceptIds, "reapertura de copia");
            AssertParents(reopened, preliminares.ConceptId, limpiezaId,
                concepto1.ConceptId, concepto2.ConceptId, concepto3.ConceptId);
            if (ParseMoney(reopened.Single(row => row.ConceptId == limpiezaId).Importe) != expectedCleaningTotal
                || window.LeerTextoCeldaRenderizada(preliminares.ConceptId, "Tipo") != "Nivel 1")
                throw new InvalidOperationException("SQLite/reapertura no conserva Tipo, render o total esperado.");
            AssertSqliteTotals(controller.CopyPath!, limpiezaId, preliminares.ConceptId,
                expectedRootPersisted, expectedPrelimPersisted, expectedCleaningPersisted);

            Console.WriteLine("[ OK ] Caso real Preliminares→debajo Limpieza/concepto 3; Nivel 1: "
                + $"botón de movimiento, orden SQLite, padres exactos 1/2/3, totales UI "
                + $"Preliminares={beforePrelimTotal} Limpieza={expectedCleaningTotal} Obra={beforeRootTotal}; "
                + $"totales SQLite Preliminares={expectedPrelimPersisted} Limpieza={expectedCleaningPersisted} "
                + $"Obra={expectedRootPersisted}, render Tipo y reapertura.");
            if (PocProjectController.HashFileSha256(fixture) != fixtureHash)
                throw new InvalidOperationException("El fixture original cambió.");
        }
        finally
        {
            if (controller.IsSessionOpen)
                controller.CloseSession();
            window.Close();
        }
    }

    public static int Inspect(string[] args)
    {
        var workspace = GetOption(args, "--workspace")
            ?? Path.Combine(Path.GetTempPath(), "opencode", "type-scenario-inspect");
        workspace = Path.GetFullPath(workspace);
        Directory.CreateDirectory(workspace);
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();

        var fixture = PocProjectController.FindDefaultFixturePath();
        var source = Path.Combine(workspace, Path.GetFileName(fixture));
        File.Copy(fixture, source, overwrite: true);
        var projectWorkspace = Path.Combine(workspace, "workspace");
        var controller = new PocProjectController(new ProjectWorkspaceService(
            projectWorkspace, Path.Combine(projectWorkspace, "DatosLocales")));
        var window = new MainWindow(controller);
        window.Show();
        window.TxtOrigen.Text = source;
        window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!WaitUntil(() => controller.IsSessionOpen && window.GridPresupuesto.ItemsSource?.Cast<object>().Any() == true))
            throw new InvalidOperationException("No se abrió el fixture.");

        var rows = controller.LoadRows().ToArray();
        var hierarchy = rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
            IsConcept = !row.Concepto.EsAgrupador,
            HasContent = row.ConceptId > 0
        }).ToArray();
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var parentIndex = BudgetHierarchyService.FindParentIndex(hierarchy, index);
            var parent = parentIndex >= 0 ? rows[parentIndex] : null;
            Console.WriteLine($"{index}: id={row.ConceptId} tipo={row.Tipo} clave={row.Clave} "
                + $"desc={row.Descripcion} parent={parent?.Clave}/{parent?.Descripcion} importe={row.Importe}");
        }

        try { controller.CloseSession(); } catch { }
        try { window.Close(); } catch { }
        return 0;
    }

    private static string? GetOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, arg => arg.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static bool WaitUntil(Func<bool> condition)
    {
        var limit = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limit)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
                return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private static PocBudgetRow[] CurrentRows(MainWindow window)
        => window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ToArray();

    private static BudgetHierarchyRow[] BuildHierarchy(IReadOnlyList<PocBudgetRow> rows)
        => rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
            IsConcept = !row.Concepto.EsAgrupador,
            HasContent = row.ConceptId > 0
        }).ToArray();

    private static PocBudgetRow FindRow(IEnumerable<PocBudgetRow> rows, string description, bool aggregator)
        => rows.Single(row => row.Concepto.EsAgrupador == aggregator
            && row.Descripcion.Contains(description, StringComparison.OrdinalIgnoreCase));

    private static PocBudgetRow FindConcept(IEnumerable<PocBudgetRow> rows, string key)
        => rows.Single(row => !row.Concepto.EsAgrupador && row.Clave == key);

    private static decimal ParseMoney(string value)
        => decimal.Parse(value, NumberStyles.Currency, CultureInfo.CurrentCulture);

    private static int[] ReadSqliteOrder(string path)
    {
        using var context = new ProjectDbContextFactory().CreateReadOnly(path);
        return context.ConceptosPresupuesto.AsNoTracking()
            .OrderBy(concept => concept.Orden).ThenBy(concept => concept.Id)
            .Select(concept => concept.Id).ToArray();
    }

    private static void AssertSqliteTotals(
        string path,
        int limpiezaId,
        int preliminaresId,
        decimal expectedRoot,
        decimal expectedPreliminares,
        decimal expectedLimpieza)
    {
        using var context = new ProjectDbContextFactory().CreateReadOnly(path);
        var persisted = context.ConceptosPresupuesto.AsNoTracking()
            .Where(concept => concept.Id == limpiezaId || concept.Id == preliminaresId
                || concept.Id == 1)
            .Select(concept => new { concept.Id, concept.ImporteTotal })
            .ToDictionary(row => row.Id, row => row.ImporteTotal);
        if (persisted.GetValueOrDefault(1) != expectedRoot
            || persisted.GetValueOrDefault(preliminaresId) != expectedPreliminares
            || persisted.GetValueOrDefault(limpiezaId) != expectedLimpieza)
            throw new InvalidOperationException(
                $"Los totales SQLite no coinciden: obra {persisted.GetValueOrDefault(1)} vs {expectedRoot}; "
                + $"Preliminares {persisted.GetValueOrDefault(preliminaresId)} vs {expectedPreliminares}; "
                + $"Limpieza {persisted.GetValueOrDefault(limpiezaId)} vs {expectedLimpieza}.");
    }

    private static Dictionary<int, decimal> ReadSqliteAmounts(string path)
    {
        using var context = new ProjectDbContextFactory().CreateReadOnly(path);
        return context.ConceptosPresupuesto.AsNoTracking()
            .Select(concept => new { concept.Id, concept.ImporteTotal })
            .ToDictionary(row => row.Id, row => row.ImporteTotal);
    }

    private static void AssertIds(IReadOnlyList<PocBudgetRow> rows, IReadOnlyList<int> expected, string operation)
    {
        var actual = rows.Select(row => row.ConceptId).ToArray();
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException($"Orden incorrecto tras {operation}.");
    }

    private static void AssertParents(
        IReadOnlyList<PocBudgetRow> rows,
        int preliminaresId,
        int limpiezaId,
        int concept1Id,
        int concept2Id,
        int concept3Id)
    {
        var hierarchy = BuildHierarchy(rows);
        int? ParentId(int conceptId)
        {
            var index = rows.ToList().FindIndex(row => row.ConceptId == conceptId);
            var parentIndex = BudgetHierarchyService.FindParentIndex(hierarchy, index);
            return parentIndex < 0 ? null : rows[parentIndex].ConceptId;
        }

        if (ParentId(preliminaresId) != limpiezaId
            || ParentId(concept1Id) != preliminaresId
            || ParentId(concept2Id) != preliminaresId
            || ParentId(concept3Id) != limpiezaId)
            throw new InvalidOperationException(
                "Padres incorrectos: se esperaba Preliminares→Limpieza, conceptos 1/2→Preliminares y 3→Limpieza.");
    }
}
