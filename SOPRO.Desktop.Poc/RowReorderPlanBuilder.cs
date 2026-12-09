using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;

namespace Sopro.DesktopPoc;

/// <summary>Adapta filas de la PoC a los planes canónicos de interacción y persistencia.</summary>
internal static class RowReorderPlanBuilder
{
    internal sealed record Plan(
        BudgetGridInteractionService.RowDragBlock Block,
        BudgetGridInteractionService.RowDragPlacement Placement,
        IReadOnlyList<int> ResultingConceptIds,
        BudgetReorderCommand? Command);

    internal static Plan Build(
        IReadOnlyList<PocBudgetRow> rows,
        IReadOnlyList<int>? selectedIndexes,
        int originIndex,
        int dropIndex,
        int projectId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(row => row.ConceptId <= 0))
            throw new InvalidOperationException("El movimiento requiere filas persistidas.");

        var hierarchy = rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Concepto.EsAgrupador ? row.Tipo : "Concepto",
            IsConcept = !row.Concepto.EsAgrupador,
            // LoadRows materializes persisted concepts only; empty screen placeholders
            // are not part of this collection and cannot enter a reorder command.
            HasContent = row.ConceptId > 0
        }).ToArray();

        var block = BudgetGridInteractionService.BuildRowDragBlock(originIndex, selectedIndexes, hierarchy);
        var lastContentRow = Array.FindLastIndex(hierarchy, row => row.HasContent);
        var placement = BudgetGridInteractionService.ResolveRowDragPlacement(
            block.Rows, dropIndex, lastContentRow, rows.Count);
        if (!block.IsValid || !placement.IsValid || placement.IsNoOp)
            return new(block, placement, rows.Select(row => row.ConceptId).ToArray(), null);

        var movingIndexes = block.Rows.ToHashSet();
        var reordered = rows.Where((_, index) => !movingIndexes.Contains(index))
            .Select(row => row.ConceptId).ToList();
        reordered.InsertRange(placement.InsertionIndex, block.Rows.Select(index => rows[index].ConceptId));

        if (reordered.Count != rows.Count || reordered.Distinct().Count() != rows.Count)
            throw new InvalidOperationException("El plan no conserva exactamente todas las filas.");

        var byId = rows.ToDictionary(row => row.ConceptId);
        var targets = reordered.Select((id, proposedOrder) =>
        {
            var concept = byId[id].Concepto;
            return new BudgetReorderTarget(
                concept.Id, concept.Orden, proposedOrder, concept.Nivel, concept.EsAgrupador);
        }).ToArray();

        return new(block, placement, reordered, new BudgetReorderCommand(projectId, targets));
    }

    internal static Plan? BuildAdjacentMove(
        IReadOnlyList<PocBudgetRow> rows, IReadOnlyList<int> selectedIndexes,
        int originIndex, bool up, int projectId)
    {
        if (originIndex < 0 || originIndex >= rows.Count)
            return null;

        var hierarchy = rows.Select((row, index) => new BudgetHierarchyRow
        {
            RowIndex = index,
            Tipo = row.Tipo,
            IsConcept = !row.Concepto.EsAgrupador,
            HasContent = row.ConceptId > 0
        }).ToArray();
        var block = BudgetGridInteractionService.BuildRowDragBlock(originIndex, selectedIndexes, hierarchy);
        if (!block.IsValid || block.Rows.Count == 0
            || !rows[block.FirstRow].Concepto.EsAgrupador)
            return null;

        int parent = BudgetHierarchyService.FindParentIndex(hierarchy, block.FirstRow);
        int neighbor = up ? -1 : block.LastRow + 1;
        IReadOnlyList<int>? neighborBlock = null;
        if (up)
        {
            for (int candidate = block.FirstRow - 1; candidate >= 0; candidate--)
            {
                if (BudgetHierarchyService.FindParentIndex(hierarchy, candidate) != parent)
                    continue;
                var candidateBlock = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, candidate);
                if (candidateBlock.Count > 0 && candidateBlock[^1] == block.FirstRow - 1)
                {
                    neighbor = candidate;
                    neighborBlock = candidateBlock;
                    break;
                }
            }
        }
        else if (neighbor < rows.Count
            && BudgetHierarchyService.FindParentIndex(hierarchy, neighbor) == parent)
            neighborBlock = BudgetHierarchyService.CollectHierarchicalBlock(hierarchy, neighbor);

        if (neighbor < 0 || neighbor >= rows.Count || neighborBlock is null)
            return null;
        if (neighborBlock.Count == 0)
            return null;
        int dropIndex = up ? neighborBlock[0] : neighborBlock[^1];
        return Build(rows, selectedIndexes, originIndex, dropIndex, projectId);
    }
}
