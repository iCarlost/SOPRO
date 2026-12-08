using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc;

/// <summary>Prueba headless de alta única sobre copia temporal del fixture.</summary>
public static class ConceptAddProbe
{
    public static int Run(string[] args)
    {
        string? workspace = null;
        try
        {
            if (!MainWindow.DebeCancelarCierre(escrituraPresupuestoEnCurso: true)
                || MainWindow.DebeCancelarCierre(escrituraPresupuestoEnCurso: false))
                throw new InvalidOperationException("La política de cierre durante el alta es inconsistente.");

            var rejected = new PocEditResult(false, "Rejected", "prueba");
            if (rejected.ConfirmedConceptId is not null)
                throw new InvalidOperationException("Un resultado no confirmado expuso un Id.");

            workspace = Path.Combine(Path.GetTempPath(), "SOPRO-PoC-alta-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workspace);
            var original = PocProjectController.FindDefaultFixturePath();
            var hash = PocProjectController.HashFileSha256(original);
            var temporarySource = Path.Combine(workspace, Path.GetFileName(original));
            File.Copy(original, temporarySource);
            var projectWorkspace = Path.Combine(workspace, "workspace");
            var controller = new PocProjectController(new ProjectWorkspaceService(
                projectWorkspace, Path.Combine(projectWorkspace, "DatosLocales")));
            var snapshot = controller.PrepareCopyAndOpen(temporarySource, "PoC alta individual");
            var before = controller.LoadRows();
            var maxOrder = before.Max(r => r.Concepto.Orden);

            var result = controller.AddConceptAtEnd();
            if (!result.IsCommitted || result.ConfirmedConceptId is null)
                throw new InvalidOperationException($"Alta no confirmada: {result.Status} {result.Message}");

            var after = controller.LoadRows();
            var added = after.Single(r => r.Concepto.Orden == maxOrder + 1);
            if (after.Count != before.Count + 1 || added.ConceptId != result.ConfirmedConceptId
                || added.Tipo != "Concepto"
                || added.Concepto.MatrizId is not null
                || !string.IsNullOrEmpty(added.Descripcion)
                || !string.IsNullOrEmpty(added.Unidad))
                throw new InvalidOperationException("La fila nueva no cumple el estado esperado.");

            VerifyAggregatorTotals(controller.LoadDisplays());
            var newRow = controller.LoadRows().Single(r => r.ConceptId == result.ConfirmedConceptId);
            (int Id, string Clave, string Descripcion, string Unidad)? apu;
            string? nonApuKey;
            using (var context = new ProjectDbContextFactory().CreateReadOnly(controller.CopyPath!))
            {
                var project = context.Proyectos.First();
                var budgetKeys = controller.LoadRows().Select(r => r.Clave).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var matrices = context.Matrices.Where(m => m.ProyectoId == project.Id).ToList();
                var unicas = matrices.GroupBy(m => m.Clave.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Where(group => group.Count() == 1)
                    .Select(group => group.Single())
                    .Where(m => !budgetKeys.Contains(m.Clave.Trim()))
                    .ToList();
                var apuEntity = unicas.FirstOrDefault(m => m.Tipo == SOPRO.Core.Entities.TipoMatriz.APU);
                var otherType = unicas.FirstOrDefault(m => m.Tipo != SOPRO.Core.Entities.TipoMatriz.APU);
                apu = apuEntity is null ? null : (apuEntity.Id, apuEntity.Clave, apuEntity.Descripcion, apuEntity.Unidad);
                nonApuKey = otherType?.Clave;
            }
            if (apu is null || nonApuKey is null || before.Count == 0)
                throw new InvalidOperationException("El fixture no ofrece APU, otra matriz y concepto para cubrir los casos.");

            AssertRejectedWithoutMutation(controller, newRow.ConceptId, Guid.NewGuid().ToString("N"));
            AssertRejectedWithoutMutation(controller, newRow.ConceptId, before[0].Clave);
            AssertRejectedWithoutMutation(controller, newRow.ConceptId, nonApuKey);
            var choices = controller.LoadAssignableApus(newRow);
            if (!choices.Any(option => option.Clave == apu.Value.Clave)
                || choices.Any(option => string.Equals(option.Clave, nonApuKey, StringComparison.OrdinalIgnoreCase))
                || choices.Any(option => string.Equals(option.Clave, before[0].Clave, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("El selector APU incluyó una opción no elegible o excluyó la APU segura.");
            var currentNewRow = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var assigned = controller.AssignApuByKey(currentNewRow, apu.Value.Clave);
            if (!assigned.IsCommitted || assigned.ConfirmedConceptId != newRow.ConceptId)
                throw new InvalidOperationException($"Asignación APU no confirmada: {assigned.Status} {assigned.Message}");
            currentNewRow = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            if (currentNewRow.Concepto.MatrizId != apu.Value.Id
                || currentNewRow.Concepto.Cantidad != 1m
                || currentNewRow.Descripcion != apu.Value.Descripcion
                || currentNewRow.Unidad != apu.Value.Unidad)
                throw new InvalidOperationException("La asignación no copió los datos APU/cantidad inicial esperados.");
            var edit = controller.EditQuantity(currentNewRow, 2m);
            if (!edit.IsCommitted)
                throw new InvalidOperationException($"Edición de cantidad no confirmada: {edit.Status} {edit.Message}");
            controller.CloseSession();
            controller.ReopenCopy();
            var reopened = controller.LoadRows();
            if (reopened.Count != before.Count + 1
                || reopened.Single(r => r.Concepto.Orden == maxOrder + 1).Concepto.Id != added.ConceptId)
                throw new InvalidOperationException("La fila no persistió exactamente una vez tras reabrir.");
            var reopenedAdded = reopened.Single(r => r.ConceptId == result.ConfirmedConceptId);
            if (reopenedAdded.Concepto.MatrizId is null || reopenedAdded.Concepto.Cantidad != 2m)
                throw new InvalidOperationException("Asignación APU o cantidad no persistieron tras reabrir.");
            VerifyAggregatorTotals(controller.LoadDisplays());
            controller.CloseSession();
            if (!string.Equals(hash, PocProjectController.HashFileSha256(original), StringComparison.Ordinal))
                throw new InvalidOperationException("Cambió el hash del fixture original.");

            Console.WriteLine($"OK: una fila nueva (Orden={maxOrder + 1}), rechazo de clave desconocida/duplicada/no-APU, "
                + "asignación APU, cantidad, reapertura, totales y hash del fixture verificados. "
                + "Selección visual UI no ejercitada.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
        finally
        {
            if (workspace is not null)
            {
                try { Directory.Delete(workspace, recursive: true); }
                catch { Console.WriteLine($"Workspace temporal conservado: {workspace}"); }
            }
        }
    }

    private static void AssertRejectedWithoutMutation(
        PocProjectController controller, int conceptId, string key)
    {
        var before = controller.LoadRows().Single(r => r.ConceptId == conceptId);
        var rejected = controller.AssignApuByKey(before, key);
        var after = controller.LoadRows().Single(r => r.ConceptId == conceptId);
        if (rejected.IsCommitted
            || before.Concepto.Clave != after.Concepto.Clave
            || before.Concepto.Descripcion != after.Concepto.Descripcion
            || before.Concepto.Unidad != after.Concepto.Unidad
            || before.Concepto.Cantidad != after.Concepto.Cantidad
            || before.Concepto.MatrizId != after.Concepto.MatrizId
            || before.Concepto.ImporteTotal != after.Concepto.ImporteTotal)
            throw new InvalidOperationException($"La clave rechazada \"{key}\" alteró el concepto.");
    }

    private static void VerifyAggregatorTotals(IReadOnlyList<BudgetGridRowDisplay> displays)
    {
        var rows = displays.Select((display, index) =>
        {
            var isConcept = !display.Concepto.EsAgrupador;
            var amount = isConcept
                && decimal.TryParse(display.ValuesByInternalName.GetValueOrDefault("Importe")?.ToString(),
                    System.Globalization.NumberStyles.Currency, System.Globalization.CultureInfo.CurrentCulture, out var parsed)
                    ? parsed
                    : 0m;
            return new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = isConcept ? "Concepto" : display.ValuesByInternalName.GetValueOrDefault("Tipo")?.ToString() ?? "",
                IsConcept = isConcept,
                HasContent = true,
                Importe = amount
            };
        }).ToList();
        var totals = BudgetHierarchyService.CalculateAggregatorTotals(rows);
        foreach (var (index, expected) in totals)
        {
            var text = displays[index].ValuesByInternalName.GetValueOrDefault("Importe")?.ToString();
            if (!decimal.TryParse(text, System.Globalization.NumberStyles.Currency,
                    System.Globalization.CultureInfo.CurrentCulture, out var actual) || actual != expected)
                throw new InvalidOperationException($"Total visual de agrupador inconsistente en fila {index}.");
        }
    }
}
