using Microsoft.EntityFrameworkCore;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;

namespace SOPRO.Application.Services
{
    public static partial class BudgetPersistenceService
    {

        /// <summary>
        /// Elimina una o varias filas YA persistidas del presupuesto (ADR-0001) sobre un
        /// contexto NUEVO por operación. Revalida proyecto, existencia y base esperada de
        /// TODAS las filas, las elimina en una sola operación, recalcula los agrupadores
        /// que permanecen con <see cref="PricePropagationService.ActualizarAgrupadores"/>
        /// (sin guardar) y confirma una sola vez. Un conflicto o fallo deja la base sin
        /// cambios; la vista conserva sus filas hasta conocer el resultado.
        /// </summary>
        public static BudgetDeletionResult ExecuteDeletionCommand(
            IProjectDbContextFactory factory,
            string databasePath,
            BudgetDeletionCommand command)
        {
            ArgumentNullException.ThrowIfNull(factory);
            if (string.IsNullOrWhiteSpace(databasePath))
                throw new ArgumentException("La ruta de la base del proyecto es requerida.", nameof(databasePath));
            ArgumentNullException.ThrowIfNull(command);

            var execution = BudgetWriteExecutor.Execute(
                factory,
                databasePath,
                useTransaction: true,
                context => StageDeletion(context, command));

            return new BudgetDeletionResult(execution.Result, execution.Confirmed, execution.Diagnostic);
        }

        private static BudgetWriteStep<BudgetDeletionSnapshot> StageDeletion(
            SOPROContext context,
            BudgetDeletionCommand command)
        {
            var proyecto = context.Proyectos
                .AsNoTracking()
                .FirstOrDefault(p => p.Id == command.ProjectId);

            if (proyecto == null)
                return BudgetWriteStep<BudgetDeletionSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        $"El proyecto {command.ProjectId} no existe en la base; la vista debe recargarse."));

            var ids = command.Targets.Select(t => t.ConceptId).ToList();

            var conceptos = context.ConceptosPresupuesto
                .Where(c => ids.Contains(c.Id))
                .ToList();

            if (conceptos.Count != ids.Count)
                return BudgetWriteStep<BudgetDeletionSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "Una o más filas a eliminar ya no existen en la base; la vista debe recargarse."));

            if (conceptos.Any(c => c.ProyectoId != command.ProjectId))
                return BudgetWriteStep<BudgetDeletionSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "Una o más filas a eliminar no pertenecen al proyecto; la vista debe recargarse."));

            var porId = conceptos.ToDictionary(c => c.Id);

            foreach (var target in command.Targets)
            {
                var concepto = porId[target.ConceptId];
                if (concepto.Orden != target.ExpectedOrder
                    || concepto.Nivel != target.ExpectedLevel
                    || concepto.EsAgrupador != target.ExpectedIsAggregator)
                {
                    return BudgetWriteStep<BudgetDeletionSnapshot>.Abort(
                        BudgetOperationResult.Conflict(
                            $"La fila {target.ConceptId} cambió en la base desde que se cargó; " +
                            "la vista debe recargarse."));
                }
            }

            // Dependencia explícita fuera del conjunto: eliminar solo el padre dejaría
            // hijos huérfanos o haría fallar la FK. Se rechaza la operación completa.
            bool haySubFilasFuera = context.ConceptosPresupuesto.Any(c =>
                c.ProyectoId == command.ProjectId
                && c.PadreId.HasValue
                && ids.Contains(c.PadreId.Value)
                && !ids.Contains(c.Id));

            if (haySubFilasFuera)
                return BudgetWriteStep<BudgetDeletionSnapshot>.Abort(
                    BudgetOperationResult.Failed(
                        "La selección deja sub-filas vinculadas fuera de la eliminación; " +
                        "no se guardó nada."));

            context.ConceptosPresupuesto.RemoveRange(conceptos);

            // El recálculo debe ignorar las filas marcadas para eliminar: el SaveChanges
            // aún no ocurrió y una consulta normal todavía las devolvería.
            PricePropagationService.ActualizarAgrupadores(
                context, new List<Proyecto> { proyecto }, ids);

            var agrupadores = context.ConceptosPresupuesto
                .Where(c => c.ProyectoId == command.ProjectId
                    && c.EsAgrupador
                    && !ids.Contains(c.Id))
                .OrderBy(c => c.Orden)
                .ThenBy(c => c.Id)
                .ToList();

            var snapshot = new BudgetDeletionSnapshot(
                command.ProjectId,
                ids,
                agrupadores.Select(BudgetConfirmedConceptRow.FromConcepto).ToArray());

            return BudgetWriteStep<BudgetDeletionSnapshot>.Commit(snapshot, ids);
        }

        /// <summary>
        /// Reordena las filas YA persistidas del presupuesto (ADR-0001) sobre un contexto
        /// NUEVO por operación. Revalida que el comando cubra todas las filas del
        /// proyecto y que la base esperada de cada una siga vigente, aplica todos los
        /// cambios de Orden, recalcula los agrupadores con la jerarquía resultante
        /// (sin guardado intermedio) y confirma una sola vez. Un conflicto o fallo deja
        /// la base sin cambios; la vista conserva su borrador visual.
        /// </summary>
        public static BudgetReorderResult ExecuteReorderCommand(
            IProjectDbContextFactory factory,
            string databasePath,
            BudgetReorderCommand command)
        {
            ArgumentNullException.ThrowIfNull(factory);
            if (string.IsNullOrWhiteSpace(databasePath))
                throw new ArgumentException("La ruta de la base del proyecto es requerida.", nameof(databasePath));
            ArgumentNullException.ThrowIfNull(command);

            var execution = BudgetWriteExecutor.Execute(
                factory,
                databasePath,
                useTransaction: true,
                context => StageReorder(context, command));

            return new BudgetReorderResult(execution.Result, execution.Confirmed, execution.Diagnostic);
        }

        private static BudgetWriteStep<BudgetReorderSnapshot> StageReorder(
            SOPROContext context,
            BudgetReorderCommand command)
        {
            var proyecto = context.Proyectos
                .AsNoTracking()
                .FirstOrDefault(p => p.Id == command.ProjectId);

            if (proyecto == null)
                return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        $"El proyecto {command.ProjectId} no existe en la base; la vista debe recargarse."));

            var ids = command.Targets.Select(t => t.ConceptId).ToList();

            var conceptos = context.ConceptosPresupuesto
                .Where(c => ids.Contains(c.Id))
                .ToList();

            if (conceptos.Count != ids.Count)
                return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "Una o más filas reordenadas ya no existen en la base; la vista debe recargarse."));

            if (conceptos.Any(c => c.ProyectoId != command.ProjectId))
                return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "Una o más filas reordenadas no pertenecen al proyecto; la vista debe recargarse."));

            // El Orden persistido es contiguo sobre las filas persistidas: si la vista
            // no cubre todas las filas del proyecto, aplicarlo dejaría posiciones
            // ambiguas. Se rechaza la operación completa.
            int filasEnProyecto = context.ConceptosPresupuesto
                .Count(c => c.ProyectoId == command.ProjectId);

            if (filasEnProyecto != command.Targets.Count)
                return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "La vista no contiene todas las filas del proyecto; la vista debe recargarse."));

            var porId = conceptos.ToDictionary(c => c.Id);

            foreach (var target in command.Targets)
            {
                var concepto = porId[target.ConceptId];
                if (concepto.Orden != target.ExpectedOrder
                    || concepto.Nivel != target.ExpectedLevel
                    || concepto.EsAgrupador != target.ExpectedIsAggregator
                    || concepto.PadreId != target.ExpectedParentId)
                {
                    return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                        BudgetOperationResult.Conflict(
                            $"La fila {target.ConceptId} cambió en la base desde que se cargó; " +
                            "la vista debe recargarse."));
                }
            }

            var ordenAntes = conceptos
                .OrderBy(c => c.Orden)
                .ThenBy(c => c.Id)
                .ToList();

            var padresEstructuralesAntes = BudgetHierarchyService.BuildStructuralParentMap(ordenAntes);

            foreach (var target in command.Targets)
                porId[target.ConceptId].Orden = target.ProposedOrder;

            // El mapa es estructural, igual que la grilla: los agrupadores usan su nivel
            // tipado y las hojas siempre ocupan el nivel Concepto. No se usa PadreId
            // para inferir la estructura, pues puede ser null histórico o estar desfasado.
            var ordenados = conceptos
                .OrderBy(c => c.Orden)
                .ThenBy(c => c.Id)
                .ToList();
            var padresEstructuralesDespues = BudgetHierarchyService.BuildStructuralParentMap(ordenados);

            foreach (var concepto in ordenados)
            {
                if (padresEstructuralesAntes[concepto.Id] == padresEstructuralesDespues[concepto.Id])
                    continue;

                var nuevoPadreId = padresEstructuralesDespues[concepto.Id];
                if (nuevoPadreId is int parentId)
                {
                    if (!porId.TryGetValue(parentId, out var parent) || parent.ProyectoId != command.ProjectId
                        || !parent.EsAgrupador || parentId == concepto.Id)
                        return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                            BudgetOperationResult.Conflict(
                                "La jerarquía propuesta contiene un padre no válido; la vista debe recargarse."));
                }

                concepto.PadreId = nuevoPadreId;
            }

            var padrePersistidoInvalido = ordenados.FirstOrDefault(concepto =>
                concepto.PadreId is int parentId
                && (!porId.TryGetValue(parentId, out var parent)
                    || parent.ProyectoId != command.ProjectId
                    || !parent.EsAgrupador
                    || parentId == concepto.Id));
            if (padrePersistidoInvalido is not null || HasParentCycle(ordenados))
                return BudgetWriteStep<BudgetReorderSnapshot>.Abort(
                    BudgetOperationResult.Conflict(
                        "La jerarquía persistida contiene padres inválidos o un ciclo; debe corregirse antes de reordenar."));

            PricePropagationService.ActualizarAgrupadores(proyecto, ordenados);

            var snapshot = new BudgetReorderSnapshot(
                command.ProjectId,
                command.Targets
                    .OrderBy(t => t.ProposedOrder)
                    .Select(t => new BudgetConfirmedConceptOrder(
                        t.ConceptId, t.ProposedOrder, porId[t.ConceptId].PadreId))
                    .ToArray(),
                ordenados
                    .Where(c => c.EsAgrupador)
                    .Select(BudgetConfirmedConceptRow.FromConcepto)
                    .ToArray());

            return BudgetWriteStep<BudgetReorderSnapshot>.Commit(snapshot, ids);
        }

        private static bool HasParentCycle(IReadOnlyList<ConceptoPresupuesto> concepts)
        {
            var parentById = concepts.ToDictionary(concept => concept.Id, concept => concept.PadreId);
            var completed = new HashSet<int>();
            foreach (var concept in concepts)
            {
                var path = new HashSet<int>();
                int? currentId = concept.Id;
                while (currentId is int id && parentById.TryGetValue(id, out int? parentId))
                {
                    if (completed.Contains(id))
                        break;
                    if (!path.Add(id))
                        return true;
                    currentId = parentId;
                }
                completed.UnionWith(path);
            }

            return false;
        }

    }
}
