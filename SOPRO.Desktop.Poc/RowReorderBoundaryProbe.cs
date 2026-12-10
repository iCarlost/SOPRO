using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;

namespace Sopro.DesktopPoc;

/// <summary>Regresión sintética de salida de agrupadores en los límites de padre.</summary>
public static class RowReorderBoundaryProbe
{
    public static int Run()
    {
        try
        {
            CheckDownwardExitCrossesFullDelimiterBlock();
            CheckNoDelimiterIsExplicitNoOp();
            CheckUpwardExitPreservesType();
            Console.WriteLine("RESULTADO: OK — límites jerárquicos y bloques delimitadores.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"RESULTADO: FAIL — {exception.GetType().Name}: {exception.Message}");
            return 1;
        }
    }

    private static void CheckDownwardExitCrossesFullDelimiterBlock()
    {
        var rows = Rows(
            ("Capitulo", true), ("Subcapitulo", true), ("Nivel 1", true),
            ("Nivel 2", true), ("Concepto", false),
            ("Capitulo", true), ("Subcapitulo", true), ("Nivel 1", true),
            ("Concepto", false));

        var plan = RowReorderPlanBuilder.BuildAdjacentMove(rows, [3], 3, up: false, projectId: 1);
        if (plan?.Command is null)
            throw new InvalidOperationException("No se generó salida descendente cruzando el delimitador.");

        var ids = plan.ResultingConceptIds;
        int moved = Array.IndexOf(ids.ToArray(), rows[3].ConceptId);
        int delimiterEnd = Array.IndexOf(ids.ToArray(), rows[8].ConceptId);
        if (moved <= delimiterEnd)
            throw new InvalidOperationException("El movimiento no cruzó el bloque delimitador completo.");

        var target = plan.Command.Targets.Single(item => item.ConceptId == rows[3].ConceptId);
        if (target.ExpectedLevel != rows[3].Concepto.Nivel || !target.ExpectedIsAggregator
            || rows[3].Tipo != "Nivel 2")
            throw new InvalidOperationException("El movimiento cambió el tipo o nivel del agrupador.");

        var resultingHierarchy = ids.Select((id, index) =>
        {
            var row = rows.Single(item => item.ConceptId == id);
            return new BudgetHierarchyRow
            {
                RowIndex = index,
                Tipo = row.Tipo,
                IsConcept = !row.Concepto.EsAgrupador,
                HasContent = true
            };
        }).ToArray();
        int movedIndex = Array.IndexOf(ids.ToArray(), rows[3].ConceptId);
        var ancestors = BudgetHierarchyService.GetAncestorIndexes(resultingHierarchy, movedIndex);
        if (ancestors.Contains(Array.IndexOf(ids.ToArray(), rows[2].ConceptId))
            || ancestors.Contains(Array.IndexOf(ids.ToArray(), rows[1].ConceptId))
            || ancestors.Contains(Array.IndexOf(ids.ToArray(), rows[0].ConceptId)))
            throw new InvalidOperationException("El agrupador quedó bajo un ancestro del padre original.");

        Console.WriteLine("[ OK ] Salida descendente cruza el bloque del delimitador incluso con nivel intermedio.");
    }

    private static void CheckNoDelimiterIsExplicitNoOp()
    {
        var rows = Rows(("Capitulo", true), ("Nivel 3", true), ("Concepto", false));
        var plan = RowReorderPlanBuilder.BuildAdjacentMove(rows, [1], 1, up: false, projectId: 1);
        if (plan is not null)
            throw new InvalidOperationException("Sin delimitador se reportó una salida descendente imposible.");
        Console.WriteLine("[ OK ] Sin fila delimitadora posterior, el movimiento es no-op explícito.");
    }

    private static void CheckUpwardExitPreservesType()
    {
        var rows = Rows(("Capitulo", true), ("Subcapitulo", true), ("Nivel 3", true),
            ("Concepto", false), ("Capitulo", true));
        var plan = RowReorderPlanBuilder.BuildAdjacentMove(rows, [2], 2, up: true, projectId: 1);
        if (plan?.Command is null
            || Array.IndexOf(plan.ResultingConceptIds.ToArray(), rows[2].ConceptId)
                >= Array.IndexOf(plan.ResultingConceptIds.ToArray(), rows[1].ConceptId))
            throw new InvalidOperationException("No se pudo mover hacia arriba del padre completo.");
        var target = plan.Command.Targets.Single(item => item.ConceptId == rows[2].ConceptId);
        if (target.ExpectedLevel != rows[2].Concepto.Nivel || rows[2].Tipo != "Nivel 3")
            throw new InvalidOperationException("La salida ascendente alteró tipo o nivel.");
        Console.WriteLine("[ OK ] Salida ascendente conserva el tipo/nivel y el bloque de descendientes.");
    }

    private static PocBudgetRow[] Rows(params (string Type, bool Aggregator)[] definitions)
        => definitions.Select((definition, index) =>
        {
            var concept = new ConceptoPresupuesto
            {
                Id = index + 1,
                Orden = index,
                Nivel = definition.Type switch
                {
                    "Capitulo" => 0,
                    "Subcapitulo" => 1,
                    "Nivel 1" => 2,
                    "Nivel 2" => 3,
                    "Nivel 3" => 4,
                    _ => 5
                },
                EsAgrupador = definition.Aggregator
            };
            var display = new SOPRO.Application.Models.Presupuesto.BudgetGridRowDisplay
            {
                Concepto = concept,
                ValuesByInternalName = new Dictionary<string, object?>
                {
                    ["Tipo"] = definition.Type
                }
            };
            return new PocBudgetRow(display);
        }).ToArray();
}
