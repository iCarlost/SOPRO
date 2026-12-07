using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Prueba repetible de volumen sobre una COPIA temporal del proyecto sintético.
    ///
    /// Siembra una jerarquía sintética (capítulos → subcapítulos → nivel 1 → conceptos)
    /// usando SOLO los comandos canónicos de persistencia (ADR-0001): importación de
    /// renglones y pegado atómico de matrices. No agrega persistencia ni cálculo
    /// propios y nunca escribe junto al fixture rastreado.
    ///
    /// Mide, en proceso y sin ventana, la carga de filas por BudgetLoadService, la
    /// edición de cantidad por ExecuteQuantityEditCommand y el cálculo de totales
    /// anidados por BudgetHierarchyService. Verifica valores y precisión con el motor
    /// de cálculo; los tiempos son observaciones, no umbrales.
    ///
    /// ADVERTENCIA: es una medición HEADLESS. No mide renderizado, desplazamiento,
    /// virtualización, pintado ni interacción visual de Avalonia.
    /// </summary>
    public static class SyntheticVolumeProbe
    {
        private const int MaxSyntheticRows = 20_000;
        private const int MaxDimension = 1_000;
        private const int MaxIteraciones = 20;
        private const int MaxEdiciones = 50;

        public static int Run(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            var options = Options.Parse(args);
            if (!options.Ok)
            {
                Console.WriteLine($"[FALLO] {options.Error}");
                Console.WriteLine(Options.Usage);
                return 2;
            }

            CultureInfo cultura;
            try
            {
                cultura = new CultureInfo(options.Cultura ?? CultureInfo.CurrentCulture.Name);
            }
            catch (CultureNotFoundException ex)
            {
                Console.WriteLine($"[FALLO] Cultura no válida: {ex.Message}");
                return 2;
            }

            CultureInfo.CurrentCulture = cultura;
            CultureInfo.CurrentUICulture = cultura;
            CultureInfo.DefaultThreadCurrentCulture = cultura;
            CultureInfo.DefaultThreadCurrentUICulture = cultura;

            Console.WriteLine("=== Prueba de volumen sintético (HEADLESS) ===");
            Console.WriteLine($"Cultura: {cultura.Name}");
            Console.WriteLine(
                $"Tamaño solicitado: capítulos={options.Capitulos}, "
                + $"subcapítulos/capítulo={options.Subcapitulos}, "
                + $"nivel 1/subcapítulo={options.Niveles1}, "
                + $"conceptos/nivel 1={options.Conceptos}");
            ImprimirAvisoHeadless();

            var workspace = new ProbeWorkspace(options.WorkspaceRoot);
            Console.WriteLine($"Workspace: {workspace.Root}");

            string? fixturePath = options.Origen ?? PocProjectController.TryFindDefaultFixturePath();
            if (string.IsNullOrWhiteSpace(fixturePath) || !File.Exists(fixturePath))
            {
                Console.WriteLine(
                    "[FALLO] No se encontró el fixture. Indique --origen con una ruta "
                    + "existente a proyecto-sintetico-vial-demo.db.");
                workspace.Cleanup(options.KeepWorkspace);
                return 2;
            }

            fixturePath = Path.GetFullPath(fixturePath);
            var hashAntes = PocProjectController.HashFileSha256(fixturePath);
            var sidecarsAntes = Sidecars(fixturePath);
            Console.WriteLine($"Fixture (solo lectura): {fixturePath}");

            PocProjectController? controller = null;
            var passed = true;

            try
            {
                var files = new ProjectWorkspaceService(
                    workspace.Root,
                    Path.Combine(workspace.Root, "DatosLocales"));
                controller = new PocProjectController(files);

                var origenTrabajo = workspace.PathFor("origen-trabajo", Path.GetFileName(fixturePath));
                Directory.CreateDirectory(Path.GetDirectoryName(origenTrabajo)!);
                File.Copy(fixturePath, origenTrabajo, overwrite: true);

                var copyName = $"PoC-Volumen-{DateTime.Now:yyyyMMdd-HHmmss}";
                var inicial = controller.PrepareCopyAndOpen(origenTrabajo, copyName);
                var existentes = inicial.RowCount;
                Console.WriteLine(
                    $"Copia temporal abierta: {controller.CopyPath} "
                    + $"({existentes} filas existentes del fixture)");
                controller.CloseSession();

                var factory = new ProjectDbContextFactory();
                var copyPath = controller.CopyPath
                    ?? throw new InvalidOperationException("La copia publicada no tiene ruta.");
                var project = LeerProyecto(factory, copyPath);
                var matrices = LeerMatricesApu(factory, copyPath, project.Id);
                if (matrices.Count == 0)
                {
                    Console.WriteLine(
                        "[FALLO] El proyecto no contiene matrices APU propias. "
                        + "No se puede sembrar una grilla editable sin alterar el motor "
                        + "ni inventar matrices; no se escribió nada en el fixture.");
                    return 2;
                }

                var plan = SeedPlan.Build(options, project);
                var totalEsperado = existentes + plan.ImportRows.Count;
                Console.WriteLine(
                    $"Sembrando: {plan.ImportRows.Count} filas sintéticas "
                    + $"({plan.Leaves.Count} conceptos hoja, {plan.Aggregators.Count} agrupadores) "
                    + $"sobre {matrices.Count} matrices APU existentes.");

                var import = Importar(plan, project, factory, copyPath);
                if (!import.IsCommitted)
                {
                    Console.WriteLine(
                        $"[FALLO] La importación canónica no se confirmó: "
                        + $"{import.Status}: {import.Message}");
                    return 2;
                }

                var idsPorFila = import.Confirmed!.Rows
                    .Where(r => r.SourceRowNumber.HasValue)
                    .ToDictionary(r => r.SourceRowNumber!.Value, r => r.ConceptId);
                foreach (var leaf in plan.Leaves)
                {
                    if (!idsPorFila.TryGetValue(leaf.SourceRowNumber, out var id))
                    {
                        Console.WriteLine(
                            $"[FALLO] La importación no devolvió el Id de la fila "
                            + $"{leaf.SourceRowNumber} ({leaf.Clave}).");
                        return 2;
                    }

                    leaf.ConceptId = id;
                    leaf.MatrizId = matrices[leaf.IndiceGlobal % matrices.Count].Id;
                    leaf.CostoDirectoUnitario = plan.Engine.RoundAmount(
                        matrices[leaf.IndiceGlobal % matrices.Count].CostoDirecto);
                }

                var paste = PegarMatrices(plan, project, factory, copyPath);
                if (!paste.IsCommitted)
                {
                    Console.WriteLine(
                        $"[FALLO] El pegado atómico de matrices no se confirmó: "
                        + $"{paste.Status}: {paste.Message}");
                    return 2;
                }

                if (paste.Confirmed!.Rows.Count != plan.Leaves.Count)
                {
                    Console.WriteLine(
                        $"[FALLO] El pegado confirmó {paste.Confirmed.Rows.Count} filas; "
                        + $"se esperaban {plan.Leaves.Count}.");
                    return 2;
                }

                Console.WriteLine(
                    $"Importación y matrices: OK ({plan.Leaves.Count} hojas editables, "
                    + $"{totalEsperado} filas totales esperadas).");

                controller.ReopenCopy();
                Console.WriteLine("Sesión reabierta sobre la copia sembrada.");
                Console.WriteLine();

                var verification = new Verification();
                var med = EjecutarMediciones(
                    controller, plan, project, factory, totalEsperado, verification);

                controller.CloseSession();
                var hashDespues = PocProjectController.HashFileSha256(fixturePath);
                var sidecarsDespues = Sidecars(fixturePath);
                VerificarFixture(
                    fixturePath, hashAntes, hashDespues,
                    sidecarsAntes, sidecarsDespues, verification);

                passed = verification.Passed && med.Completado;
                ImprimirTiempos(med);
                ImprimirVerificacion(plan, project, verification, med);

                Console.WriteLine();
                Console.WriteLine(
                    "Baseline: NO medido en esta corrida. No se compara con WinForms "
                    + "ni con una corrida anterior. No se declara rendimiento aceptable "
                    + "ni inaceptable: solo se registran observaciones de esta máquina.");
                Console.WriteLine(
                    $"Entorno: {RuntimeInformation.OSDescription} | "
                    + $".NET {Environment.Version} | CPU lógica: {Environment.ProcessorCount}");

                Console.WriteLine(passed
                    ? "RESULTADO: OK — verificaciones de valores y precisión correctas."
                    : "RESULTADO: FAIL — hay verificaciones fallidas arriba.");
                return passed ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FALLO] {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine("RESULTADO: FAIL — la prueba abortó con un error no controlado.");
                return 1;
            }
            finally
            {
                try
                {
                    if (controller is { IsSessionOpen: true })
                    {
                        controller.CloseSession();
                    }
                }
                catch
                {
                    // La limpieza no debe reemplazar el resultado de la prueba.
                }

                workspace.Cleanup(options.KeepWorkspace);
            }
        }

        private static ImportSnapshot Importar(
            SeedPlan plan, Proyecto project, IProjectDbContextFactory factory, string copyPath)
        {
            var command = new BudgetImportCommand(
                project.Id,
                BudgetProjectCalculationBase.FromProyecto(project),
                plan.ImportRows);
            var result = BudgetPersistenceService.ExecuteImportCommand(factory, copyPath, command);
            return new ImportSnapshot(result);
        }

        private static PasteSnapshot PegarMatrices(
            SeedPlan plan, Proyecto project, IProjectDbContextFactory factory, string copyPath)
        {
            Dictionary<int, ConceptoPresupuesto> actuales;
            using (var context = factory.CreateReadOnly(copyPath))
            {
                actuales = context.ConceptosPresupuesto
                    .AsNoTracking()
                    .Where(c => c.ProyectoId == project.Id)
                    .ToDictionary(c => c.Id);
            }

            var rows = new List<BudgetPasteRowCommand>(plan.Leaves.Count);
            foreach (var leaf in plan.Leaves)
            {
                if (!actuales.TryGetValue(leaf.ConceptId, out var concepto))
                {
                    throw new InvalidOperationException(
                        $"La fila {leaf.ConceptId} ({leaf.Clave}) no existe después de la importación.");
                }

                rows.Add(new BudgetPasteRowCommand(
                    leaf.ConceptId,
                    BudgetConceptAssignmentBase.FromConcepto(concepto),
                    leaf.Clave,
                    leaf.Descripcion,
                    leaf.Unidad,
                    cantidad: null,
                    BudgetPasteKeyTarget.ForMatrix(leaf.MatrizId)));
            }

            var command = new BudgetPasteCommand(
                project.Id,
                BudgetProjectCalculationBase.FromProyecto(project),
                rows);
            var result = BudgetPersistenceService.ExecutePasteCommand(factory, copyPath, command);
            return new PasteSnapshot(result);
        }

        private static MeasurementResult EjecutarMediciones(
            PocProjectController controller,
            SeedPlan plan,
            Proyecto project,
            IProjectDbContextFactory factory,
            int totalEsperado,
            Verification verification)
        {
            var engine = plan.Engine;
            var med = new MeasurementResult();

            controller.LoadRows();
            IReadOnlyList<PocBudgetRow> rows = [];
            for (var i = 0; i < plan.Options.Iteraciones; i++)
            {
                var sw = Stopwatch.StartNew();
                rows = controller.LoadRows();
                sw.Stop();
                med.CargaFilasMs.Add(sw.Elapsed.TotalMilliseconds);
            }

            verification.Check(
                rows.Count == totalEsperado,
                $"carga de filas: {rows.Count} filas, esperadas {totalEsperado}");

            var indices = IndicesPorClave(rows);
            var hojas = rows.Where(r => plan.LeafClaves.Contains(r.Clave)).ToList();
            verification.Check(
                hojas.Count == plan.Leaves.Count,
                $"hojas sintéticas cargadas: {hojas.Count}, esperadas {plan.Leaves.Count}");
            verification.Check(
                hojas.All(r => r.EditableCantidad),
                "alguna hoja sintética no quedó editable (sin matriz) tras el pegado");

            med.Filas = rows.Count;
            med.Hojas = hojas.Count;
            med.Agrupadores = plan.Aggregators.Count;
            med.Niveles = plan.Aggregators
                .Select(a => a.Tipo)
                .Distinct(StringComparer.Ordinal)
                .Count();

            VerificarPersistencia(plan, project, factory, controller.CopyPath!, verification);
            VerificarDisplay(plan, project, rows, indices, verification);
            MedirTotalesAnidados(rows, plan, indices, verification, med.TotalesMs);

            var target = plan.Leaves[plan.Leaves.Count / 2];
            // La hoja objetivo de edición de cantidad es INTERMEDIA y debe tener
            // matriz (verificación explícita de la revisión de #282).
            verification.Check(
                rows.First(r => r.Clave == target.Clave).EditableCantidad,
                $"la hoja objetivo {target.Clave} (intermedia) no quedó editable (sin matriz)");
            var targetInicial = rows.FirstOrDefault(r => r.Clave == target.Clave);
            if (targetInicial is null)
            {
                verification.Check(false, $"no se encontró la hoja objetivo {target.Clave}");
                med.Completado = false;
                return med;
            }

            var importesAncestrosIniciales = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var claveAgg in target.AncestorClaves)
            {
                importesAncestrosIniciales[claveAgg] = ParseImporteVisible(
                    rows[indices[claveAgg]].Importe);
            }

            var importeObjetivoInicial = ParseImporteVisible(targetInicial.Importe);

            // Calentamiento fuera de la medición: primera ejecución incluye JIT.
            var calentamiento = controller.EditQuantity(
                targetInicial, targetInicial.Concepto.Cantidad + 1m);
            verification.Check(
                calentamiento.IsCommitted,
                $"edición de calentamiento no confirmada: {calentamiento.Status}: {calentamiento.Message}");

            decimal propuestaFinal = 0m;
            var todasEditadas = true;
            for (var i = 0; i < plan.Options.Ediciones; i++)
            {
                var actual = controller.LoadRows().First(r => r.Clave == target.Clave);
                var propuesta = i == plan.Options.Ediciones - 1
                    ? 1.23456789m
                    : 1m + i * 0.25m;
                if (propuesta == actual.Concepto.Cantidad)
                {
                    propuesta += 0.5m;
                }

                var sw = Stopwatch.StartNew();
                var resultado = controller.EditQuantity(actual, propuesta);
                sw.Stop();
                med.EdicionCantidadMs.Add(sw.Elapsed.TotalMilliseconds);

                if (!resultado.IsCommitted)
                {
                    verification.Check(
                        false,
                        $"edición de cantidad {propuesta} no confirmada: "
                        + $"{resultado.Status}: {resultado.Message}");
                    todasEditadas = false;
                    break;
                }

                propuestaFinal = propuesta;
            }

            if (todasEditadas)
            {
                var cantidadEsperada = engine.RoundQuantity(propuestaFinal);
                var filaTexto = controller.LoadRows().First(r => r.Clave == target.Clave);
                var descripcionPropuesta = filaTexto.Descripcion + " [volumen]";
                var swTexto = Stopwatch.StartNew();
                var resultadoTexto = controller.EditCampoTexto(
                    filaTexto, BudgetTextEditField.Descripcion, descripcionPropuesta);
                swTexto.Stop();
                med.EdicionTextoMs = swTexto.Elapsed.TotalMilliseconds;
                verification.Check(
                    resultadoTexto.IsCommitted,
                    $"edición de descripción no confirmada: {resultadoTexto.Status}: {resultadoTexto.Message}");

                controller.CloseSession();
                controller.ReopenCopy();

                var swCarga = Stopwatch.StartNew();
                var filasFinales = controller.LoadRows();
                swCarga.Stop();
                med.CargaTrasEdicionMs = swCarga.Elapsed.TotalMilliseconds;

                var indicesFinales = IndicesPorClave(filasFinales);
                VerificarPersistencia(plan, project, factory, controller.CopyPath!, verification);
                VerificarDisplay(plan, project, filasFinales, indicesFinales, verification);
                var tiemposTotalesFinales = new List<double>();
                MedirTotalesAnidados(
                    filasFinales,
                    plan,
                    indicesFinales,
                    verification,
                    tiemposTotalesFinales,
                    corridas: 1);
                med.TotalesTrasEdicionMs = tiemposTotalesFinales.Count > 0
                    ? tiemposTotalesFinales[0]
                    : 0d;

                using (var context = factory.CreateReadOnly(controller.CopyPath!))
                {
                    var persistida = context.ConceptosPresupuesto
                        .AsNoTracking()
                        .FirstOrDefault(c => c.Id == target.ConceptId);
                    if (persistida is null)
                    {
                        verification.Check(false, $"la hoja objetivo {target.Clave} no se releyó");
                    }
                    else
                    {
                        verification.Check(
                            persistida.Cantidad == cantidadEsperada,
                            $"cantidad persistida {F(persistida.Cantidad)}; "
                            + $"se esperaba {F(cantidadEsperada)} "
                            + $"(propuesta {F(propuestaFinal)}, decimales del proyecto {project.DecimalesCantidad})");
                        verification.Check(
                            string.Equals(
                                persistida.Descripcion,
                                descripcionPropuesta,
                                StringComparison.Ordinal),
                            $"descripción persistida \"{persistida.Descripcion}\"; "
                            + $"se esperaba \"{descripcionPropuesta}\"");
                        med.CantidadPropuesta = propuestaFinal;
                        med.CantidadPersistida = persistida.Cantidad;
                        med.ImportePersistido = persistida.ImporteTotal;
                        med.PrecioUnitarioPersistido = persistida.PrecioUnitario;
                    }
                }

                if (indicesFinales.ContainsKey(target.Clave))
                {
                    var objetivoFinal = filasFinales[indicesFinales[target.Clave]];
                    var importeObjetivoFinal = ParseImporteVisible(objetivoFinal.Importe);
                    var delta = importeObjetivoFinal - importeObjetivoInicial;
                    foreach (var claveAgg in target.AncestorClaves)
                    {
                        if (!indicesFinales.ContainsKey(claveAgg))
                        {
                            verification.Check(false, $"no se encontró el agrupador {claveAgg}");
                            continue;
                        }

                        var importeAggFinal = ParseImporteVisible(
                            filasFinales[indicesFinales[claveAgg]].Importe);
                        var esperado = importesAncestrosIniciales[claveAgg] + delta;
                        verification.Check(
                            importeAggFinal == esperado,
                            $"agrupador {claveAgg} tras editar: {F(importeAggFinal)}; "
                            + $"se esperaba {F(esperado)} (inicial {F(importesAncestrosIniciales[claveAgg])} + delta {F(delta)})");
                    }

                    med.ImporteObjetivoInicial = importeObjetivoInicial;
                    med.ImporteObjetivoFinal = importeObjetivoFinal;
                }
            }

            med.Completado = todasEditadas;
            return med;
        }

        private static void MedirTotalesAnidados(
            IReadOnlyList<PocBudgetRow> rows,
            SeedPlan plan,
            IReadOnlyDictionary<string, int> indices,
            Verification verification,
            List<double> tiempos,
            int? corridas = null)
        {
            var hierarchy = BuildHierarchyRows(rows);
            BudgetHierarchyService.CalculateAggregatorTotals(hierarchy);
            Dictionary<int, decimal> totales = [];
            var totalCorridas = corridas ?? plan.Options.Iteraciones;
            for (var i = 0; i < totalCorridas; i++)
            {
                var sw = Stopwatch.StartNew();
                totales = BudgetHierarchyService.CalculateAggregatorTotals(hierarchy);
                sw.Stop();
                tiempos.Add(sw.Elapsed.TotalMilliseconds);
            }

            foreach (var agg in plan.Aggregators)
            {
                if (!indices.TryGetValue(agg.Clave, out var idx))
                {
                    verification.Check(false, $"no se encontró el agrupador {agg.Clave} en la grilla");
                    continue;
                }

                if (!totales.TryGetValue(idx, out var calculado))
                {
                    verification.Check(false, $"sin total calculado para {agg.Clave}");
                    continue;
                }

                decimal esperado = 0m;
                foreach (var claveHoja in agg.LeafClaves)
                {
                    if (!indices.TryGetValue(claveHoja, out var idxHoja))
                    {
                        verification.Check(false, $"no se encontró la hoja {claveHoja} de {agg.Clave}");
                        esperado = 0m;
                        break;
                    }

                    esperado += ParseImporteVisible(rows[idxHoja].Importe);
                }

                verification.Check(
                    calculado == esperado,
                    $"total calculado de {agg.Clave}: {F(calculado)}; "
                    + $"suma independiente de hojas visibles: {F(esperado)}");

                var visible = ParseImporteVisible(rows[idx].Importe);
                verification.Check(
                    visible == esperado,
                    $"importe visible de {agg.Clave}: {F(visible)}; "
                    + $"suma independiente de hojas visibles: {F(esperado)}");
            }

            // Paridad genérica (incluye agrupadores del fixture): lo mostrado debe ser
            // exactamente el total calculado sobre la misma lista de filas.
            foreach (var par in totales)
            {
                var visible = ParseImporteVisible(rows[par.Key].Importe);
                verification.Check(
                    visible == par.Value,
                    $"agrupador {rows[par.Key].Clave}: visible {F(visible)} != calculado {F(par.Value)}");
            }
        }

        private static void VerificarDisplay(
            SeedPlan plan,
            Proyecto project,
            IReadOnlyList<PocBudgetRow> rows,
            IReadOnlyDictionary<string, int> indices,
            Verification verification)
        {
            var engine = plan.Engine;
            foreach (var leaf in plan.Leaves)
            {
                if (!indices.TryGetValue(leaf.Clave, out var idx))
                {
                    verification.Check(false, $"no se encontró la hoja {leaf.Clave} en la grilla");
                    continue;
                }

                var row = rows[idx];
                verification.Check(
                    row.EditableCantidad,
                    $"la hoja {leaf.Clave} no es editable en la grilla");

                var cantidadVisible = ParseCantidadVisible(row.Cantidad);
                var cantidadEsperada = engine.RoundQuantity(row.Concepto.Cantidad);
                verification.Check(
                    cantidadVisible == cantidadEsperada,
                    $"cantidad visible de {leaf.Clave}: {F(cantidadVisible)}; "
                    + $"se esperaba la precisión del proyecto {F(cantidadEsperada)}");

                var pu = BudgetPricingService.CalculateUnitPrice(
                    project, row.Concepto.CostoDirectoUnitario);
                var importeEsperado = engine.Multiply(row.Concepto.Cantidad, pu);
                var importeVisible = ParseImporteVisible(row.Importe);
                verification.Check(
                    importeVisible == importeEsperado,
                    $"importe visible de {leaf.Clave}: {F(importeVisible)}; "
                    + $"se esperaba {F(importeEsperado)} con la precisión del proyecto");
            }
        }

        private static void VerificarPersistencia(
            SeedPlan plan,
            Proyecto project,
            IProjectDbContextFactory factory,
            string copyPath,
            Verification verification)
        {
            Dictionary<int, ConceptoPresupuesto> porId;
            using (var context = factory.CreateReadOnly(copyPath))
            {
                porId = context.ConceptosPresupuesto
                    .AsNoTracking()
                    .Where(c => c.ProyectoId == project.Id)
                    .ToDictionary(c => c.Id);
            }

            var porClave = porId.Values
                .GroupBy(c => c.Clave ?? string.Empty, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var engine = plan.Engine;

            foreach (var leaf in plan.Leaves)
            {
                if (!porId.TryGetValue(leaf.ConceptId, out var concepto))
                {
                    verification.Check(false, $"no se releyó la hoja {leaf.Clave}");
                    continue;
                }

                verification.Check(
                    !concepto.EsAgrupador,
                    $"la hoja {leaf.Clave} quedó marcada como agrupador");
                verification.Check(
                    concepto.Nivel == 5,
                    $"la hoja {leaf.Clave} tiene nivel {concepto.Nivel}; se esperaba 5");
                verification.Check(
                    concepto.MatrizId == leaf.MatrizId,
                    $"la hoja {leaf.Clave} tiene matriz {concepto.MatrizId}; "
                    + $"se esperaba {leaf.MatrizId}");
                verification.Check(
                    concepto.CostoDirectoUnitario == leaf.CostoDirectoUnitario,
                    $"la hoja {leaf.Clave} tiene CD unitario {F(concepto.CostoDirectoUnitario)}; "
                    + $"se esperaba {F(leaf.CostoDirectoUnitario)}");

                var puEsperado = BudgetPricingService.CalculateUnitPrice(
                    project, concepto.CostoDirectoUnitario);
                verification.Check(
                    concepto.PrecioUnitario == puEsperado,
                    $"la hoja {leaf.Clave} tiene P.U. {F(concepto.PrecioUnitario)}; "
                    + $"se esperaba {F(puEsperado)}");

                var importeEsperado = engine.Multiply(concepto.Cantidad, concepto.PrecioUnitario);
                verification.Check(
                    concepto.ImporteTotal == importeEsperado,
                    $"la hoja {leaf.Clave} tiene importe persistido {F(concepto.ImporteTotal)}; "
                    + $"se esperaba {F(importeEsperado)}");

                var cdTotalEsperado = engine.Multiply(
                    concepto.Cantidad, concepto.CostoDirectoUnitario);
                verification.Check(
                    concepto.CostoDirectoTotal == cdTotalEsperado,
                    $"la hoja {leaf.Clave} tiene CD total persistido "
                    + $"{F(concepto.CostoDirectoTotal)}; se esperaba {F(cdTotalEsperado)}");
            }

            foreach (var agg in plan.Aggregators)
            {
                if (!porClave.TryGetValue(agg.Clave, out var concepto))
                {
                    verification.Check(false, $"no se releyó el agrupador {agg.Clave}");
                    continue;
                }

                verification.Check(
                    concepto.EsAgrupador,
                    $"el agrupador {agg.Clave} quedó marcado como concepto");
                verification.Check(
                    concepto.Nivel == BudgetHierarchyService.GetLevelFromType(agg.Tipo),
                    $"el agrupador {agg.Clave} tiene nivel {concepto.Nivel}; "
                    + $"se esperaba {BudgetHierarchyService.GetLevelFromType(agg.Tipo)}");

                decimal esperado = 0m;
                var completo = true;
                foreach (var claveHoja in agg.LeafClaves)
                {
                    if (!porClave.TryGetValue(claveHoja, out var hoja))
                    {
                        verification.Check(false, $"no se releyó la hoja {claveHoja} de {agg.Clave}");
                        completo = false;
                        break;
                    }

                    esperado += hoja.ImporteTotal;
                }

                if (!completo)
                {
                    continue;
                }

                verification.Check(
                    concepto.ImporteTotal == esperado,
                    $"agrupador {agg.Clave}: importe persistido {F(concepto.ImporteTotal)}; "
                    + $"suma persistida de hojas {F(esperado)}");
                verification.Check(
                    concepto.CostoDirectoTotal == esperado,
                    $"agrupador {agg.Clave}: CD total persistido {F(concepto.CostoDirectoTotal)}; "
                    + $"suma persistida de hojas {F(esperado)}");
            }
        }

        private static Proyecto LeerProyecto(
            IProjectDbContextFactory factory, string copyPath)
        {
            using var context = factory.CreateReadOnly(copyPath);
            return context.Proyectos
                .AsNoTracking()
                .FirstOrDefault()
                ?? throw new InvalidOperationException(
                    "La copia no contiene un proyecto válido.");
        }

        private static List<MatrixInfo> LeerMatricesApu(
            IProjectDbContextFactory factory, string copyPath, int projectId)
        {
            using var context = factory.CreateReadOnly(copyPath);
            return context.Matrices
                .AsNoTracking()
                .Where(m => m.ProyectoId == projectId && m.Tipo == TipoMatriz.APU)
                .OrderBy(m => m.Id)
                .ToList()
                .Select(m => new MatrixInfo(m.Id, m.CostoDirecto))
                .ToList();
        }

        private static Dictionary<string, int> IndicesPorClave(
            IReadOnlyList<PocBudgetRow> rows)
        {
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < rows.Count; i++)
            {
                indices[rows[i].Clave] = i;
            }

            return indices;
        }

        private static List<BudgetHierarchyRow> BuildHierarchyRows(
            IReadOnlyList<PocBudgetRow> rows)
        {
            var hierarchy = new List<BudgetHierarchyRow>(rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var esConcepto = !rows[i].Concepto.EsAgrupador;
                hierarchy.Add(new BudgetHierarchyRow
                {
                    RowIndex = i,
                    Tipo = esConcepto ? "Concepto" : rows[i].Tipo,
                    Importe = esConcepto ? ParseImporteVisible(rows[i].Importe) : 0m,
                    HasContent = true,
                    IsConcept = esConcepto
                });
            }

            return hierarchy;
        }

        private static decimal ParseCantidadVisible(string texto)
        {
            if (decimal.TryParse(
                    texto,
                    NumberStyles.Number,
                    CultureInfo.CurrentCulture,
                    out var valor))
            {
                return valor;
            }

            throw new InvalidOperationException(
                $"No se pudo interpretar la cantidad visible \"{texto}\" con la cultura "
                + $"{CultureInfo.CurrentCulture.Name}.");
        }

        private static decimal ParseImporteVisible(string texto)
        {
            if (decimal.TryParse(
                    texto,
                    NumberStyles.Currency,
                    CultureInfo.CurrentCulture,
                    out var valor))
            {
                return valor;
            }

            throw new InvalidOperationException(
                $"No se pudo interpretar el importe visible \"{texto}\" con la cultura "
                + $"{CultureInfo.CurrentCulture.Name}.");
        }

        private static void VerificarFixture(
            string fixturePath,
            string hashAntes,
            string hashDespues,
            IReadOnlyCollection<string> sidecarsAntes,
            IReadOnlyCollection<string> sidecarsDespues,
            Verification verification)
        {
            verification.Check(
                string.Equals(hashAntes, hashDespues, StringComparison.OrdinalIgnoreCase),
                $"el fixture cambió de hash: antes {hashAntes}, después {hashDespues}");
            verification.Check(
                sidecarsDespues.Count == 0,
                "aparecieron sidecars junto al fixture: "
                + string.Join(", ", sidecarsDespues));
            verification.Check(
                sidecarsAntes.Count == 0,
                "el fixture ya tenía sidecars antes de la corrida: "
                + string.Join(", ", sidecarsAntes));
            Console.WriteLine(
                $"Fixture intacto: hash {(hashAntes == hashDespues ? "igual" : "DISTINTO")}, "
                + $"sidecars después: {(sidecarsDespues.Count == 0 ? "ninguno" : string.Join(", ", sidecarsDespues))}.");
        }

        private static List<string> Sidecars(string path)
            => new[] { "-wal", "-shm", "-journal", ".lock" }
                .Where(suffix => File.Exists(path + suffix))
                .Select(suffix => Path.GetFileName(path) + suffix)
                .ToList();

        private static void ImprimirAvisoHeadless()
        {
            Console.WriteLine();
            Console.WriteLine("AVISO: medición HEADLESS, no visual.");
            Console.WriteLine(
                "  - No abre ventana Avalonia ni renderiza la grilla.");
            Console.WriteLine(
                "  - NO mide desplazamiento, virtualización, pintado ni interacción.");
            Console.WriteLine(
                "  - Los tiempos son de servicios de datos y cálculo en proceso; "
                + "no son un benchmark de la GUI.");
            Console.WriteLine();
        }

        private static void ImprimirTiempos(MeasurementResult med)
        {
            Console.WriteLine("Tiempos (milisegundos, observaciones; sin umbrales):");
            ImprimirSerie(
                "  Carga de filas (BudgetLoadService + totales visuales)",
                med.CargaFilasMs);
            ImprimirSerie("  Totales anidados (solo cálculo)", med.TotalesMs);
            ImprimirSerie("  Edición de cantidad (headless)", med.EdicionCantidadMs);
            if (med.EdicionTextoMs > 0)
            {
                Console.WriteLine(
                    $"  Edición de descripción (headless): "
                    + $"{F(med.EdicionTextoMs)} ms (una corrida)");
            }

            if (med.CargaTrasEdicionMs > 0)
            {
                Console.WriteLine(
                    $"  Carga tras edición (headless): "
                    + $"{F(med.CargaTrasEdicionMs)} ms (una corrida)");
            }

            if (med.TotalesTrasEdicionMs > 0)
            {
                Console.WriteLine(
                    $"  Totales tras edición (solo cálculo): "
                    + $"{F(med.TotalesTrasEdicionMs)} ms (una corrida)");
            }

            Console.WriteLine();
        }

        private static void ImprimirSerie(string titulo, IReadOnlyList<double> valores)
        {
            if (valores.Count == 0)
            {
                Console.WriteLine($"{titulo}: sin datos");
                return;
            }

            var detalle = string.Join(
                ", ",
                valores.Select(v => F(v)));
            var ordenados = valores.OrderBy(v => v).ToArray();
            var mediana = ordenados.Length % 2 == 1
                ? ordenados[ordenados.Length / 2]
                : (ordenados[ordenados.Length / 2 - 1] + ordenados[ordenados.Length / 2]) / 2.0;
            var etiqueta = valores.Count == 1 ? "corrida" : "corridas";
            Console.WriteLine(
                $"{titulo}: {valores.Count} {etiqueta} [{detalle}] | "
                + $"mín {F(ordenados[0])} / mediana {F(mediana)} / máx {F(ordenados[^1])}");
        }

        private static void ImprimirVerificacion(
            SeedPlan plan,
            Proyecto project,
            Verification verification,
            MeasurementResult med)
        {
            Console.WriteLine("Verificación (valores y precisión):");
            Console.WriteLine(
                $"  Filas: {med.Filas} totales; {med.Hojas} hojas sintéticas; "
                + $"{med.Agrupadores} agrupadores sintéticos en {med.Niveles} niveles.");
            Console.WriteLine(
                $"  Precisión del proyecto: cantidad={project.DecimalesCantidad} decimales, "
                + $"importe={project.DecimalesImporte} decimales.");
            if (med.CantidadPropuesta != 0m)
            {
                Console.WriteLine(
                    $"  Edición: propuesta {F(med.CantidadPropuesta)} → persistida "
                    + $"{F(med.CantidadPersistida)} (precisión de cantidad); "
                    + $"P.U. {F(med.PrecioUnitarioPersistido)}, importe {F(med.ImportePersistido)}.");
            }

            if (med.ImporteObjetivoInicial != 0m || med.ImporteObjetivoFinal != 0m)
            {
                Console.WriteLine(
                    $"  Hoja editada: importe visible {F(med.ImporteObjetivoInicial)} → "
                    + $"{F(med.ImporteObjetivoFinal)}; los agrupadores ancestros se "
                    + "movieron exactamente por ese delta.");
            }

            Console.WriteLine(
                $"  Agrupadores: cada importe visible = suma exacta de las hojas visibles "
                + $"en su bloque (verificados {plan.Aggregators.Count} sintéticos; "
                + "también los del fixture).");
            Console.WriteLine(
                "  Persistencia: P.U., importe, CD total y totales de agrupadores "
                + "recalculados con el motor canónico y la precisión del proyecto.");

            if (!verification.Passed)
            {
                Console.WriteLine($"  Fallos: {verification.Failures.Count}");
                foreach (var failure in verification.Failures.Take(20))
                {
                    Console.WriteLine($"    - {failure}");
                }

                if (verification.Failures.Count > 20)
                {
                    Console.WriteLine(
                        $"    ... y {verification.Failures.Count - 20} fallos más.");
                }
            }
            else
            {
                Console.WriteLine("  Todas las comprobaciones de valores y precisión pasaron.");
            }

            Console.WriteLine();
        }

        private static string F(decimal value)
            => value.ToString(CultureInfo.InvariantCulture);

        private static string F(double value)
            => value.ToString("F2", CultureInfo.InvariantCulture);

        private sealed record MatrixInfo(int Id, decimal CostoDirecto);

        private sealed class ImportSnapshot
        {
            public ImportSnapshot(BudgetImportResult result)
            {
                Result = result;
            }

            private BudgetImportResult Result { get; }

            public bool IsCommitted => Result.IsCommitted;
            public string Status => Result.Status.ToString();
            public string? Message => Result.Message;
            public BudgetImportSnapshot? Confirmed => Result.Confirmed;
        }

        private sealed class PasteSnapshot
        {
            public PasteSnapshot(BudgetPasteResult result)
            {
                Result = result;
            }

            private BudgetPasteResult Result { get; }

            public bool IsCommitted => Result.IsCommitted;
            public string Status => Result.Status.ToString();
            public string? Message => Result.Message;
            public BudgetPasteSnapshot? Confirmed => Result.Confirmed;
        }

        private sealed class MeasurementResult
        {
            public List<double> CargaFilasMs { get; } = [];
            public List<double> TotalesMs { get; } = [];
            public List<double> EdicionCantidadMs { get; } = [];
            public double EdicionTextoMs { get; set; }
            public double CargaTrasEdicionMs { get; set; }
            public double TotalesTrasEdicionMs { get; set; }
            public bool Completado { get; set; }
            public int Filas { get; set; }
            public int Hojas { get; set; }
            public int Agrupadores { get; set; }
            public int Niveles { get; set; }
            public decimal CantidadPropuesta { get; set; }
            public decimal CantidadPersistida { get; set; }
            public decimal PrecioUnitarioPersistido { get; set; }
            public decimal ImportePersistido { get; set; }
            public decimal ImporteObjetivoInicial { get; set; }
            public decimal ImporteObjetivoFinal { get; set; }
        }

        private sealed class Verification
        {
            public bool Passed { get; private set; } = true;
            public List<string> Failures { get; } = [];

            public void Check(bool condition, string failure)
            {
                if (condition)
                {
                    return;
                }

                Passed = false;
                Failures.Add(failure);
            }
        }

        private sealed class SeedLeaf
        {
            public int SourceRowNumber { get; init; }
            public string Clave { get; init; } = string.Empty;
            public string Descripcion { get; init; } = string.Empty;
            public string Unidad { get; init; } = string.Empty;
            public decimal Cantidad { get; init; }
            public int IndiceGlobal { get; init; }
            public int ConceptId { get; set; }
            public int MatrizId { get; set; }
            public decimal CostoDirectoUnitario { get; set; }
            public List<string> AncestorClaves { get; } = [];
        }

        private sealed class SeedAggregator
        {
            public SeedAggregator(string clave, string tipo)
            {
                Clave = clave;
                Tipo = tipo;
            }

            public string Clave { get; }
            public string Tipo { get; }
            public List<string> LeafClaves { get; } = [];
        }

        private sealed class SeedPlan
        {
            private SeedPlan(Proyecto project, Options options)
            {
                Project = project;
                Options = options;
                Engine = CalculationEngineFactory.FromProyecto(project);
            }

            public Proyecto Project { get; }
            public Options Options { get; }
            public Sopro.Calculation.SoproCalculationEngine Engine { get; }
            public List<BudgetImportRow> ImportRows { get; } = [];
            public List<SeedLeaf> Leaves { get; } = [];
            public List<SeedAggregator> Aggregators { get; } = [];
            public HashSet<string> LeafClaves { get; } = new(StringComparer.Ordinal);

            public static SeedPlan Build(Options options, Proyecto project)
            {
                long filas = options.Capitulos
                    + (long)options.Capitulos * options.Subcapitulos
                    + (long)options.Capitulos * options.Subcapitulos * options.Niveles1
                    + (long)options.Capitulos * options.Subcapitulos * options.Niveles1
                        * options.Conceptos;
                if (filas > MaxSyntheticRows)
                {
                    throw new ArgumentException(
                        $"El tamaño solicitado ({filas} filas sintéticas) supera el límite "
                        + $"de seguridad de {MaxSyntheticRows} filas por corrida. "
                        + "Reduzca --capitulos/--subcapitulos/--niveles1/--conceptos.");
                }

                var plan = new SeedPlan(project, options);
                var engine = plan.Engine;
                var unidades = new[] { "m2", "m3", "ml", "un", "kg", "pza" };
                var sourceRow = 1;
                var leafIndex = 0;

                SeedAggregator AddAggregator(string clave, string tipo, string descripcion)
                {
                    plan.ImportRows.Add(new BudgetImportRow(
                        sourceRow++, clave, descripcion, string.Empty, 0m, tipo));
                    var aggregator = new SeedAggregator(clave, tipo);
                    plan.Aggregators.Add(aggregator);
                    return aggregator;
                }

                for (var cap = 1; cap <= options.Capitulos; cap++)
                {
                    var capAgg = AddAggregator(
                        $"VOL-C{cap:00}",
                        "Capitulo",
                        $"Capítulo sintético {cap}");
                    for (var sub = 1; sub <= options.Subcapitulos; sub++)
                    {
                        var subAgg = AddAggregator(
                            $"VOL-C{cap:00}-S{sub:00}",
                            "Subcapitulo",
                            $"Subcapítulo sintético {cap}.{sub}");
                        for (var nivel = 1; nivel <= options.Niveles1; nivel++)
                        {
                            var nivelAgg = AddAggregator(
                                $"VOL-C{cap:00}-S{sub:00}-N{nivel:00}",
                                "Nivel 1",
                                $"Nivel 1 sintético {cap}.{sub}.{nivel}");
                            for (var hoja = 1; hoja <= options.Conceptos; hoja++)
                            {
                                var clave = $"VOL-C{cap:00}-S{sub:00}-N{nivel:00}-C{hoja:0000}";
                                var unidad = unidades[leafIndex % unidades.Length];
                                var cantidad = engine.RoundQuantity(
                                    1m + (leafIndex % 49) * 0.25m);
                                var descripcion = $"Concepto sintético {clave}";
                                plan.ImportRows.Add(new BudgetImportRow(
                                    sourceRow++,
                                    clave,
                                    descripcion,
                                    unidad,
                                    cantidad,
                                    "Concepto"));
                                var seedLeaf = new SeedLeaf
                                {
                                    SourceRowNumber = sourceRow - 1,
                                    Clave = clave,
                                    Descripcion = descripcion,
                                    Unidad = unidad,
                                    Cantidad = cantidad,
                                    IndiceGlobal = leafIndex
                                };
                                seedLeaf.AncestorClaves.AddRange(
                                    [capAgg.Clave, subAgg.Clave, nivelAgg.Clave]);
                                plan.Leaves.Add(seedLeaf);
                                plan.LeafClaves.Add(clave);
                                capAgg.LeafClaves.Add(clave);
                                subAgg.LeafClaves.Add(clave);
                                nivelAgg.LeafClaves.Add(clave);
                                leafIndex++;
                            }
                        }
                    }
                }

                return plan;
            }
        }

        private sealed class Options
        {
            public const string Usage =
                "Uso: SOPRO.Desktop.Poc.exe --probar-volumen [opciones]\n"
                + "  --origen <ruta>          fixture (por omisión se autodetecta)\n"
                + "  --workspace <ruta>       raíz de workspace (se crea una subcarpeta; no se borra)\n"
                + "  --conservar-workspace    conserva el workspace temporal propio\n"
                + "  --cultura <nombre>       cultura para formateo/parseo (p. ej. es-ES, es-MX)\n"
                + "  --capitulos <n>          capítulos (por omisión 5)\n"
                + "  --subcapitulos <n>       subcapítulos por capítulo (por omisión 4)\n"
                + "  --niveles1 <n>           nivel 1 por subcapítulo (por omisión 2)\n"
                + "  --conceptos <n>          conceptos por nivel 1 (por omisión 25)\n"
                + "  --iteraciones <n>        corridas medidas de carga/totales (por omisión 3)\n"
                + "  --ediciones <n>          ediciones de cantidad medidas (por omisión 5)\n"
                + "Salida: 0 = verificaciones OK; 1 = fallo de verificación; "
                + "2 = no se pudo sembrar/parámetros inválidos.";

            public bool Ok { get; private set; } = true;
            public string? Error { get; private set; }
            public string? Origen { get; private set; }
            public string? WorkspaceRoot { get; private set; }
            public string? Cultura { get; private set; }
            public int Capitulos { get; private set; } = 5;
            public int Subcapitulos { get; private set; } = 4;
            public int Niveles1 { get; private set; } = 2;
            public int Conceptos { get; private set; } = 25;
            public int Iteraciones { get; private set; } = 3;
            public int Ediciones { get; private set; } = 5;
            public bool KeepWorkspace { get; private set; }

            public static Options Parse(string[] args)
            {
                var options = new Options
                {
                    Origen = GetOption(args, "--origen"),
                    WorkspaceRoot = GetOption(args, "--workspace"),
                    Cultura = GetOption(args, "--cultura"),
                    KeepWorkspace = args.Any(
                        a => a.Equals("--conservar-workspace", StringComparison.OrdinalIgnoreCase))
                };

                options.Capitulos = LeerEntero(args, "--capitulos", options.Capitulos, options);
                options.Subcapitulos = LeerEntero(args, "--subcapitulos", options.Subcapitulos, options);
                options.Niveles1 = LeerEntero(args, "--niveles1", options.Niveles1, options);
                options.Conceptos = LeerEntero(args, "--conceptos", options.Conceptos, options);
                options.Iteraciones = LeerEntero(args, "--iteraciones", options.Iteraciones, options);
                options.Ediciones = LeerEntero(args, "--ediciones", options.Ediciones, options);

                if (!options.Ok)
                {
                    return options;
                }

                if (options.Iteraciones < 1 || options.Iteraciones > MaxIteraciones)
                {
                    return Invalid(
                        $"--iteraciones debe estar entre 1 y {MaxIteraciones}.");
                }

                if (options.Ediciones < 1 || options.Ediciones > MaxEdiciones)
                {
                    return Invalid(
                        $"--ediciones debe estar entre 1 y {MaxEdiciones}.");
                }

                long filas = options.Capitulos
                    + (long)options.Capitulos * options.Subcapitulos
                    + (long)options.Capitulos * options.Subcapitulos * options.Niveles1
                    + (long)options.Capitulos * options.Subcapitulos * options.Niveles1
                        * options.Conceptos;
                if (filas > MaxSyntheticRows)
                {
                    return Invalid(
                        $"El tamaño solicitado ({filas} filas sintéticas) supera el límite "
                        + $"de seguridad de {MaxSyntheticRows} por corrida.");
                }

                return options;
            }

            private static Options Invalid(string message)
                => new() { Ok = false, Error = message };

            private static int LeerEntero(
                string[] args, string option, int defaultValue, Options options)
            {
                var raw = GetOption(args, option);
                if (raw is null)
                {
                    return defaultValue;
                }

                if (!int.TryParse(
                        raw,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var value)
                    || value < 1
                    || value > MaxDimension)
                {
                    options.Ok = false;
                    options.Error =
                        $"{option} debe ser un entero entre 1 y {MaxDimension}.";
                    return defaultValue;
                }

                return value;
            }

            private static string? GetOption(string[] args, string optionName)
            {
                for (var i = 0; i < args.Length - 1; i++)
                {
                    if (args[i].Equals(optionName, StringComparison.OrdinalIgnoreCase))
                    {
                        return args[i + 1];
                    }
                }

                return null;
            }
        }
    }
}
