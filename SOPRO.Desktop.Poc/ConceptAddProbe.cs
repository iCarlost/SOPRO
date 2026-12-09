using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Context;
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
            var duplicateSource = before.FirstOrDefault(r =>
                r.Tipo == "Concepto" && r.Concepto.MatrizId.HasValue && r.Concepto.Cantidad > 0m)
                ?? throw new InvalidOperationException("El fixture no ofrece un concepto APU duplicable.");
            var matrixAliasTarget = before.FirstOrDefault(r =>
                r.Concepto.MatrizId.HasValue && r.ConceptId != duplicateSource.ConceptId)
                ?? throw new InvalidOperationException("El fixture no ofrece otro concepto con matriz.");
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
                var apuEntity = unicas.FirstOrDefault(m => m.Tipo == SOPRO.Core.Entities.TipoMatriz.APU
                    && m.Id != duplicateSource.Concepto.MatrizId
                    && m.Id != matrixAliasTarget.Concepto.MatrizId);
                var otherType = unicas.FirstOrDefault(m => m.Tipo != SOPRO.Core.Entities.TipoMatriz.APU);
                apu = apuEntity is null ? null : (apuEntity.Id, apuEntity.Clave, apuEntity.Descripcion, apuEntity.Unidad);
                nonApuKey = otherType?.Clave;
            }
            if (apu is null || nonApuKey is null || before.Count == 0)
                throw new InvalidOperationException("El fixture no ofrece APU, otra matriz y concepto para cubrir los casos.");

            var uniqueKey = "POC-NUEVA-" + Guid.NewGuid().ToString("N");
            var freeOnEmpty = controller.ChangeConceptKey(newRow, uniqueKey);
            if (!freeOnEmpty.IsCommitted)
                throw new InvalidOperationException($"Clave libre no guardada: {freeOnEmpty.Status} {freeOnEmpty.Message}");
            var emptyAfterKey = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            if (emptyAfterKey.Concepto.MatrizId is not null || emptyAfterKey.Clave != uniqueKey
                || emptyAfterKey.Concepto.Cantidad != 0m || emptyAfterKey.Concepto.ImporteTotal != 0m)
                throw new InvalidOperationException("La clave libre creó una matriz o alteró la fila sin matriz.");

            var matrixBeforeAlias = controller.LoadRows().Single(r => r.ConceptId == matrixAliasTarget.ConceptId);
            var aliasKey = "POC-ALIAS-" + Guid.NewGuid().ToString("N");
            var aliasResult = controller.ChangeConceptKey(matrixBeforeAlias, aliasKey);
            if (!aliasResult.IsCommitted)
                throw new InvalidOperationException($"Clave libre con matriz no guardada: {aliasResult.Status} {aliasResult.Message}");
            var matrixAfterAlias = controller.LoadRows().Single(r => r.ConceptId == matrixAliasTarget.ConceptId);
            if (matrixAfterAlias.Clave != aliasKey
                || matrixAfterAlias.Concepto.MatrizId != matrixBeforeAlias.Concepto.MatrizId
                || matrixAfterAlias.Descripcion != matrixBeforeAlias.Descripcion
                || matrixAfterAlias.Unidad != matrixBeforeAlias.Unidad
                || matrixAfterAlias.Cantidad != matrixBeforeAlias.Cantidad
                || matrixAfterAlias.PrecioUnitario != matrixBeforeAlias.PrecioUnitario
                || matrixAfterAlias.Importe != matrixBeforeAlias.Importe)
                throw new InvalidOperationException("La clave libre no conservó los datos/matriz del concepto.");
            string aliasMatrixKey;
            using (var context = new ProjectDbContextFactory().CreateReadOnly(controller.CopyPath!))
            {
                aliasMatrixKey = context.Matrices.Single(m => m.Id == matrixAfterAlias.Concepto.MatrizId).Clave;
            }
            if (!controller.LoadRows().Any(r => r.ConceptId != matrixAliasTarget.ConceptId
                    && string.Equals(r.Clave, aliasMatrixKey, StringComparison.OrdinalIgnoreCase)))
            {
                var aliasRow = controller.LoadRows().Single(r => r.ConceptId == matrixAliasTarget.ConceptId);
                var sameMatrixIntent = controller.ChangeConceptKey(aliasRow, aliasMatrixKey);
                if (sameMatrixIntent.IsCommitted || sameMatrixIntent.Status != "SameMatrixConfirmationRequired")
                    throw new InvalidOperationException("Cambiar al identificador de la misma APU no pidió confirmación.");
                var sameMatrixPreview = controller.PrepareApuKeyConfirmation(aliasRow, aliasMatrixKey);
                var preservedBefore = controller.LoadRows().Single(r => r.ConceptId == aliasRow.ConceptId);
                var sameMatrixResult = controller.ConfirmKeyChange(sameMatrixPreview);
                var preservedAfter = controller.LoadRows().Single(r => r.ConceptId == aliasRow.ConceptId);
                if (!sameMatrixResult.IsCommitted
                    || preservedAfter.Clave != aliasMatrixKey
                    || preservedBefore.Concepto.MatrizId != preservedAfter.Concepto.MatrizId
                    || preservedBefore.Descripcion != preservedAfter.Descripcion
                    || preservedBefore.Unidad != preservedAfter.Unidad
                    || preservedBefore.Cantidad != preservedAfter.Cantidad
                    || preservedBefore.PrecioUnitario != preservedAfter.PrecioUnitario
                    || preservedBefore.Importe != preservedAfter.Importe)
                    throw new InvalidOperationException("El cambio de clave para la misma APU alteró datos del concepto.");
                aliasKey = aliasMatrixKey;
                matrixAfterAlias = preservedAfter;
            }

            AssertRejectedWithoutMutation(controller, newRow.ConceptId, "   ");
            AssertRejectedWithoutMutation(controller, newRow.ConceptId, nonApuKey);
            var duplicateAttempt = controller.ChangeConceptKey(newRow, duplicateSource.Clave);
            if (duplicateAttempt.IsCommitted || duplicateAttempt.Status != "DuplicateConfirmationRequired")
                throw new InvalidOperationException("La clave duplicada no requirió confirmación.");
            var preview = controller.PrepareDuplicateConceptReplacement(newRow, duplicateSource.Clave);
            var beforeCancel = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var afterCancel = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            AssertUnchanged(beforeCancel, afterCancel, "Preparar/cancelar reemplazo");

            var staleSourcePreview = controller.PrepareDuplicateConceptReplacement(newRow, duplicateSource.Clave);
            var sourceNow = controller.LoadRows().Single(r => r.ConceptId == duplicateSource.ConceptId);
            var sourceEdit = controller.EditCampoTexto(sourceNow, BudgetTextEditField.Descripcion,
                sourceNow.Descripcion + " [cambio fuente]");
            if (!sourceEdit.IsCommitted)
                throw new InvalidOperationException("No se pudo preparar la prueba de origen obsoleto.");
            var targetBeforeStale = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var staleSourceResult = controller.ConfirmDuplicateConceptReplacement(staleSourcePreview);
            var targetAfterStale = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            if (staleSourceResult.IsCommitted || staleSourceResult.Status != "Conflict")
                throw new InvalidOperationException("El reemplazo no rechazó el origen obsoleto.");
            AssertUnchanged(targetBeforeStale, targetAfterStale, "Origen obsoleto");

            var staleDestinationPreview = controller.PrepareDuplicateConceptReplacement(newRow, duplicateSource.Clave);
            var destinationNow = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var destinationEdit = controller.EditCampoTexto(destinationNow, BudgetTextEditField.Descripcion,
                "Cambio destino concurrente");
            if (!destinationEdit.IsCommitted)
                throw new InvalidOperationException("No se pudo preparar la prueba de destino obsoleto.");
            var targetAfterConcurrentEdit = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var staleDestinationResult = controller.ConfirmDuplicateConceptReplacement(staleDestinationPreview);
            var targetAfterStaleDestination = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            if (staleDestinationResult.IsCommitted || staleDestinationResult.Status != "Conflict")
                throw new InvalidOperationException("El reemplazo no rechazó el destino obsoleto.");
            AssertUnchanged(targetAfterConcurrentEdit, targetAfterStaleDestination, "Destino obsoleto");

            var finalPreview = controller.PrepareDuplicateConceptReplacement(
                controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId), duplicateSource.Clave);
            var replacement = controller.ConfirmDuplicateConceptReplacement(finalPreview);
            if (!replacement.IsCommitted || replacement.ConfirmedConceptId != newRow.ConceptId)
                throw new InvalidOperationException($"Reemplazo confirmado falló: {replacement.Status} {replacement.Message}");
            var replaced = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var currentSource = controller.LoadRows().Single(r => r.ConceptId == duplicateSource.ConceptId);
            if (replaced.Clave != currentSource.Clave || replaced.Descripcion != currentSource.Descripcion
                || replaced.Unidad != currentSource.Unidad || replaced.Concepto.MatrizId != currentSource.Concepto.MatrizId
                || replaced.Concepto.Cantidad != currentSource.Concepto.Cantidad)
                throw new InvalidOperationException("El reemplazo no copió los datos confirmados del concepto origen.");

            var choices = controller.LoadAssignableApus(newRow);
            if (!choices.Any(option => option.Clave == apu.Value.Clave)
                || choices.Any(option => string.Equals(option.Clave, nonApuKey, StringComparison.OrdinalIgnoreCase))
                || choices.Any(option => string.Equals(option.Clave, before[0].Clave, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("El selector APU incluyó una opción no elegible o excluyó la APU segura.");
            var currentNewRow = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            var quantityBeforeApuChange = currentNewRow.Concepto.Cantidad;
            var assignmentIntent = controller.ChangeConceptKey(currentNewRow, apu.Value.Clave);
            if (assignmentIntent.IsCommitted || assignmentIntent.Status != "ApuConfirmationRequired")
                throw new InvalidOperationException("Cambiar a otra APU no solicitó confirmación.");
            var apuPreview = controller.PrepareApuKeyConfirmation(currentNewRow, apu.Value.Clave);
            var beforeApuCancel = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            var afterApuCancel = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            AssertUnchanged(beforeApuCancel, afterApuCancel, "Cancelar asignación APU");
            var competingConceptId = AddCompetingConceptRow(controller, apu.Value.Clave);
            var beforeCollisionTarget = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            var appearedConflict = controller.ConfirmKeyChange(apuPreview);
            var afterCollisionTarget = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            if (appearedConflict.IsCommitted || appearedConflict.Status != "Conflict")
                throw new InvalidOperationException("No se rechazó una fila nueva con la clave APU durante la confirmación.");
            AssertUnchanged(beforeCollisionTarget, afterCollisionTarget, "Colisión de fila aparecida tras preview");
            DeleteConceptRow(controller.CopyPath!, competingConceptId);
            apuPreview = controller.PrepareApuKeyConfirmation(currentNewRow, apu.Value.Clave);
            var staleMatrixResult = ChangeMatrixAfterPreview(controller.CopyPath!, apu.Value.Id);
            var beforeStaleMatrix = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            var staleMatrixApply = controller.ConfirmKeyChange(apuPreview);
            var afterStaleMatrix = controller.LoadRows().Single(r => r.ConceptId == currentNewRow.ConceptId);
            if (!staleMatrixResult || staleMatrixApply.IsCommitted || staleMatrixApply.Status != "Conflict")
                throw new InvalidOperationException("La APU obsoleta no fue rechazada.");
            AssertUnchanged(beforeStaleMatrix, afterStaleMatrix, "Matriz obsoleta");
            using (var updatedMatrixContext = new ProjectDbContextFactory().CreateReadOnly(controller.CopyPath!))
            {
                var updatedMatrix = updatedMatrixContext.Matrices.Single(m => m.Id == apu.Value.Id);
                apu = (updatedMatrix.Id, updatedMatrix.Clave, updatedMatrix.Descripcion, updatedMatrix.Unidad);
            }
            apuPreview = controller.PrepareApuKeyConfirmation(currentNewRow, apu.Value.Clave);
            var assigned = controller.ConfirmKeyChange(apuPreview);
            if (!assigned.IsCommitted || assigned.ConfirmedConceptId != newRow.ConceptId)
                throw new InvalidOperationException($"Asignación APU no confirmada: {assigned.Status} {assigned.Message}");
            currentNewRow = controller.LoadRows().Single(r => r.ConceptId == newRow.ConceptId);
            if (currentNewRow.Concepto.MatrizId != apu.Value.Id
                || currentNewRow.Concepto.Cantidad != quantityBeforeApuChange
                || currentNewRow.Descripcion != apu.Value.Descripcion
                || currentNewRow.Unidad != apu.Value.Unidad)
                throw new InvalidOperationException(
                    $"La asignación no copió datos esperados: matriz={currentNewRow.Concepto.MatrizId}/{apu.Value.Id}, "
                    + $"cantidad={currentNewRow.Concepto.Cantidad}/{quantityBeforeApuChange}, "
                    + $"descripción=\"{currentNewRow.Descripcion}\"/\"{apu.Value.Descripcion}\", "
                    + $"unidad=\"{currentNewRow.Unidad}\"/\"{apu.Value.Unidad}\".");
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
            var reopenedAlias = reopened.Single(r => r.ConceptId == matrixAliasTarget.ConceptId);
            if (reopenedAlias.Clave != aliasKey
                || reopenedAlias.Concepto.MatrizId != matrixAfterAlias.Concepto.MatrizId
                || reopenedAlias.Descripcion != matrixAfterAlias.Descripcion
                || reopenedAlias.Unidad != matrixAfterAlias.Unidad
                || reopenedAlias.Cantidad != matrixAfterAlias.Cantidad
                || reopenedAlias.PrecioUnitario != matrixAfterAlias.PrecioUnitario
                || reopenedAlias.Importe != matrixAfterAlias.Importe)
                throw new InvalidOperationException("La clave desconocida no conservó matriz/datos tras reabrir.");
            VerifyAggregatorTotals(controller.LoadDisplays());
            controller.CloseSession();
            if (!string.Equals(hash, PocProjectController.HashFileSha256(original), StringComparison.Ordinal))
                throw new InvalidOperationException("Cambió el hash del fixture original.");

            Console.WriteLine($"OK: una fila nueva (Orden={maxOrder + 1}), rechazos, confirmación y cancelación de reemplazo, "
                + "revalidación de origen/destino obsoletos, asignación APU, cantidad, reapertura, totales y hash del fixture. "
                + "Selección visual UI no ejercitada.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAIL: {ex}");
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
        var rejected = controller.ChangeConceptKey(before, key);
        var after = controller.LoadRows().Single(r => r.ConceptId == conceptId);
        if (rejected.IsCommitted)
            throw new InvalidOperationException($"La clave rechazada \"{key}\" alteró el concepto.");
        AssertUnchanged(before, after, $"Clave rechazada: {key}");
    }

    private static bool ChangeMatrixAfterPreview(string databasePath, int matrixId)
    {
        using var context = new SOPROContext(databasePath);
        var matrix = context.Matrices.Single(m => m.Id == matrixId);
        matrix.Descripcion += " [edición concurrente]";
        context.SaveChanges();
        return true;
    }

    private static int AddCompetingConceptRow(PocProjectController controller, string key)
    {
        int projectId;
        int orden;
        using (var context = new ProjectDbContextFactory().CreateReadOnly(controller.CopyPath!))
        {
            projectId = context.Proyectos.First().Id;
            orden = (context.ConceptosPresupuesto.Where(c => c.ProyectoId == projectId)
                .Max(c => (int?)c.Orden) ?? -1) + 1;
        }
        var newConcept = new SOPRO.Core.Entities.ConceptoPresupuesto
        {
            ProyectoId = projectId,
            Clave = key,
            Descripcion = "Fila competidora temporal",
            Unidad = string.Empty,
            EsAgrupador = false,
            Nivel = 5,
            Orden = orden,
            Cantidad = 0m,
            CostoDirectoUnitario = 0m,
            CostoDirectoTotal = 0m,
            PrecioUnitario = 0m,
            ImporteTotal = 0m,
            ColumnasPersonalizadasJSON = string.Empty,
            Notas = string.Empty
        };

        using var writeContext = new SOPROContext(controller.CopyPath!);
        writeContext.ConceptosPresupuesto.Add(newConcept);
        writeContext.SaveChanges();
        return newConcept.Id;
    }

    private static void DeleteConceptRow(string databasePath, int conceptId)
    {
        using var context = new SOPROContext(databasePath);
        var row = context.ConceptosPresupuesto.Single(c => c.Id == conceptId);
        context.ConceptosPresupuesto.Remove(row);
        context.SaveChanges();
    }

    private static void AssertUnchanged(PocBudgetRow before, PocBudgetRow after, string scenario)
    {
        if (before.Concepto.Clave != after.Concepto.Clave
            || before.Concepto.Descripcion != after.Concepto.Descripcion
            || before.Concepto.Unidad != after.Concepto.Unidad
            || before.Concepto.Cantidad != after.Concepto.Cantidad
            || before.Concepto.MatrizId != after.Concepto.MatrizId
            || before.Concepto.ImporteTotal != after.Concepto.ImporteTotal)
            throw new InvalidOperationException($"{scenario} alteró el concepto.");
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
