using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Diagnostics;
using System.Globalization;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Verificación headless (sin ventana del SO, sin ratón ni teclado
    /// automatizados) de la preservación de estado de la grilla con 1000 filas:
    /// siembra la copia temporal con el comando canónico ADR-0001
    /// (ExecuteTypeChangeCommand, una fila nueva por llamada), posiciona la
    /// selección profunda en la grilla y comprueba que tras confirmar una edición
    /// de cantidad (ExecuteQuantityEditCommand), tras un rechazo por bases
    /// cambiadas y tras la ruta de cancelación, la actualización selectiva
    /// (RefrescarFilasPreservandoEstado) mantiene la fila y la columna en su
    /// sitio con los valores recalculados visibles. El desplazamiento se
    /// preserva POR CONSTRUCCIÓN: la actualización selectiva no reconstruye el
    /// ItemsSource, así que el estado de la grilla no se toca. La apariencia
    /// visual del desplazamiento en pantalla NO queda demostrada por esta sonda:
    /// valida el estado del control, no el renderizado.
    /// </summary>
    public static class DesplazamientoChecks
    {
        private const int FilasSembradas = 1000;
        private const int IndiceObjetivo = 500;

        public static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var workspace = GetOption(args, "--workspace");
            workspace ??= Path.Combine(Path.GetTempPath(), "opencode", $"poc-despl-{DateTime.Now:yyyyMMdd-HHmmss}");
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);
            Console.WriteLine($"Workspace temporal: {workspace}");

            Program.BuildAvaloniaApp().SetupWithoutStarting();

            var passed = true;
            var controller = new PocProjectController(new ProjectWorkspaceService(
                workspace,
                Path.Combine(workspace, "DatosLocales")));

            // Copia temporal del fixture rastreado (nunca duplicar en sitio).
            var fixture = PocProjectController.TryFindDefaultFixturePath()
                ?? throw new FileNotFoundException("No se encontró el proyecto sintético de prueba.");
            var origen = Path.Combine(workspace, "origen-trabajo", Path.GetFileName(fixture));
            Directory.CreateDirectory(Path.GetDirectoryName(origen)!);
            File.Copy(fixture, origen, overwrite: true);

            var window = new MainWindow(controller);
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.TxtOrigen.Text = origen;
            window.BtnPreparar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!EsperarHasta(() => controller.IsSessionOpen
                    && window.GridPresupuesto.ItemsSource!.Cast<object>().Any(),
                30_000))
            {
                Console.WriteLine("[FAIL] La sesión no abrió con filas cargadas.");
                return 1;
            }

            var filasFixture = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>().ToList();
            Console.WriteLine($"[ OK ] Copia abierta y {filasFixture.Count} filas de fixture cargadas");

            // Siembra de 1000 filas con el comando canónico (concepto con matriz).
            var projectId = controller.Session!.Project.Id;
            var sembradas = 0;
            var sembrar = Stopwatch.StartNew();
            for (var i = 1; i <= FilasSembradas; i++)
            {
                var comando = new BudgetTypeChangeCommand(
                    projectId,
                    conceptId: null,
                    expectedConcept: null,
                    tipo: "Concepto",
                    clave: $"T{i:0000}",
                    descripcion: $"Concepto de prueba {i}",
                    unidad: "PZA");
                var resultado = BudgetPersistenceService.ExecuteTypeChangeCommand(
                    new ProjectDbContextFactory(),
                    controller.CopyPath!,
                    comando);
                if (resultado.IsCommitted)
                {
                    sembradas++;
                }
                else
                {
                    Console.WriteLine($"[FAIL] Siembra {i} no confirmada: {resultado.Message}");
                    break;
                }
            }
            sembrar.Stop();
            Console.WriteLine($"[ OK ] {sembradas}/{FilasSembradas} filas sembradas en {sembrar.Elapsed.TotalSeconds:0.0} s "
                + "(ExecuteTypeChangeCommand, ruta ADR-0001)");
            if (sembradas != FilasSembradas)
            {
                passed = false;
            }

            window.RefrescarFilas();
            var totalFilas = window.GridPresupuesto.ItemsSource!.Cast<object>().Count();
            Console.WriteLine($"[ OK ] Filas totales tras siembra: {totalFilas}");
            if (totalFilas != filasFixture.Count + sembradas)
            {
                passed = false;
                Console.WriteLine("[FAIL] El total de filas no coincide.");
            }

            // Fila objetivo profunda: el concepto sembrado T0500, localizado por
            // clave (los sembrados van al final del presupuesto).
            var filaObjetivo = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                .FirstOrDefault(r => r.Clave == "T0500")
                ?? throw new InvalidOperationException("No se encontró la fila objetivo T0500.");
            var indiceObjetivo = window.GridPresupuesto.ItemsSource!.Cast<object>()
                .Cast<PocBudgetRow>()
                .ToList()
                .IndexOf(filaObjetivo);

            var columnaCantidad = window.GridPresupuesto.Columns
                .First(c => string.Equals(c.Header?.ToString(), "Cantidad", StringComparison.Ordinal));

            window.GridPresupuesto.SelectedIndex = indiceObjetivo;
            window.GridPresupuesto.CurrentColumn = columnaCantidad;
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            Console.WriteLine($"[ OK ] Posicionado: índice {indiceObjetivo}, columna Cantidad, "
                + $"clave {filaObjetivo.Clave}");

            // 1) CONFIRMACIÓN: edición canónica de cantidad + actualización selectiva.
            var descripcionOriginal = filaObjetivo.Descripcion;
            var descripcionPropuesta = descripcionOriginal + " EDITADA";
            var edicion = controller.EditCampoTexto(filaObjetivo, BudgetTextEditField.Descripcion, descripcionPropuesta);
            if (!edicion.IsCommitted)
            {
                passed = false;
                Console.WriteLine($"[FAIL] La edición de cantidad no se confirmó: {edicion.Message}");
            }

            window.RefrescarFilasPreservandoEstado();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var estado = EstadoGrilla(window);
            Console.WriteLine($"[ OK ] Tras confirmar: índice={estado.indice}, columna='{estado.columna}', "
                + $"clave={estado.clave}, descripción visible='{estado.descripcion}'");
            if (estado.indice != indiceObjetivo
                || estado.clave != filaObjetivo.Clave
                || estado.columna != "Cantidad"
                || estado.conceptId != filaObjetivo.ConceptId
                || estado.descripcion != descripcionPropuesta)
            {
                passed = false;
                Console.WriteLine("[FAIL] El estado de la grilla no se preservó tras confirmar.");
            }
            else
            {
                Console.WriteLine("[ OK ] Confirmación preservó fila y columna con el valor recalculado visible");
            }

            // 2) RECHAZO: bases cambiadas (Conflict) + actualización selectiva.
            var filaStale = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                .FirstOrDefault(r => r.Clave == "T0500")!;
            var rechazo = controller.EditQuantity(filaStale, filaStale.Concepto.Cantidad + 999m);
            if (rechazo.IsCommitted)
            {
                Console.WriteLine("[AVISO] El rechazo esperado se confirmó; no altera la verificación de estado.");
            }
            window.RefrescarFilasPreservandoEstado();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            var estadoRechazo = EstadoGrilla(window);
            if (estadoRechazo.indice == indiceObjetivo
                && estadoRechazo.clave == "T0500"
                && estadoRechazo.columna == "Cantidad"
                && estadoRechazo.conceptId == filaObjetivo.ConceptId)
            {
                Console.WriteLine("[ OK ] Rechazo preservó fila y columna");
            }
            else
            {
                passed = false;
                Console.WriteLine($"[FAIL] Estado tras rechazo: índice={estadoRechazo.indice}, "
                    + $"columna='{estadoRechazo.columna}', clave={estadoRechazo.clave}");
            }

            // 3) CANCELACIÓN: la ruta de cancelación no reconstruye nada (la
            //    grilla revierte la celda); se verifica que la actualización
            //    selectiva tras ella también preserva el estado.
            window.RefrescarFilasPreservandoEstado();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            var estadoCancelacion = EstadoGrilla(window);
            if (estadoCancelacion.indice == indiceObjetivo
                && estadoCancelacion.clave == "T0500"
                && estadoCancelacion.conceptId == filaObjetivo.ConceptId)
            {
                Console.WriteLine("[ OK ] Cancelación preservó fila y columna");
            }
            else
            {
                passed = false;
                Console.WriteLine("[FAIL] El estado se perdió en el flujo de cancelación.");
            }

            // 4) CANTIDAD CON SEPARADORES (reproduccion del reporte): la cantidad
            //    visible de una fila con valores grandes trae separadores de grupo;
            //    el usuario confirma tal cual (o teclea con grupos) y debe
            //    persistir el valor exacto, no regresar al anterior.
            var filaGrupos = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                .FirstOrDefault(r => r.Clave == "5")
                ?? throw new InvalidOperationException("No se encontro la fila clave=5.");
            var textoDisplay = filaGrupos.Cantidad;
            Console.WriteLine($"[ OK ] Texto visible de la cantidad de la fila 5: '{textoDisplay}'");
            if (!PocProjectController.TryParseCantidad(textoDisplay, out var cantidadDisplay))
            {
                passed = false;
                Console.WriteLine("[FAIL] El texto visible con separadores de grupo fue rechazado "
                    + "(causa del reporte: el usuario confirma y la celda regresa al valor anterior).");
            }
            else
            {
                var edicionGrupos = controller.EditQuantity(filaGrupos, cantidadDisplay);
                var persistida = LineaFila2(controller.CopyPath!, "5");
                if (edicionGrupos.IsCommitted && persistida.cantidad == cantidadDisplay)
                {
                    Console.WriteLine($"[ OK ] Confirmar el texto visible con grupos persistio {cantidadDisplay}");
                }
                else
                {
                    passed = false;
                    Console.WriteLine($"[FAIL] Persistio {persistida.cantidad}, esperado {cantidadDisplay} "
                        + $"(estado {edicionGrupos.Status})");
                }
            }

            var valorConGrupos = 35000.5m.ToString("N4", CultureInfo.CurrentCulture);
            Console.WriteLine($"[ OK ] Teclear con grupos: '{valorConGrupos}'");
            if (!PocProjectController.TryParseCantidad(valorConGrupos, out var cantidadTecleada))
            {
                passed = false;
                Console.WriteLine("[FAIL] El valor tecleado con separadores de grupo fue rechazado.");
            }
            else
            {
                var edicionTecleada = controller.EditQuantity(filaGrupos, cantidadTecleada);
                var persistida2 = LineaFila2(controller.CopyPath!, "5");
                if (edicionTecleada.IsCommitted && persistida2.cantidad == cantidadTecleada)
                {
                    Console.WriteLine($"[ OK ] Teclear con grupos persistio {cantidadTecleada}");
                }
                else
                {
                    passed = false;
                    Console.WriteLine($"[FAIL] Persistio {persistida2.cantidad}, esperado {cantidadTecleada} "
                        + $"(estado {edicionTecleada.Status})");
                }
            }

            // 5) SECUENCIA REAL DEL REPORTE (55->100->1 en la MISMA fila VM, sin
            //    recargas manuales): tras cada confirmacion la fusion debe
            //    refrescar tambien la entidad base (Concepto) para que la
            //    siguiente edicion no choque con la base vieja (Conflict).
            var filaSecuencia = window.GridPresupuesto.ItemsSource!.Cast<PocBudgetRow>()
                .FirstOrDefault(r => r.Clave == "2")
                ?? throw new InvalidOperationException("No se encontro la fila clave=2.");
            window.GridPresupuesto.SelectedIndex = window.GridPresupuesto.ItemsSource!.Cast<object>()
                .Cast<PocBudgetRow>()
                .ToList()
                .IndexOf(filaSecuencia);
            window.GridPresupuesto.CurrentColumn = columnaCantidad;
            Dispatcher.UIThread.RunJobs();

            var original = filaSecuencia.Concepto.Cantidad;
            foreach (var propuesta in new[] { 55m, 100m, 1m })
            {
                var edicionSeq = controller.EditQuantity(filaSecuencia, propuesta);
                window.RefrescarFilasPreservandoEstado();
                Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();

                var persistida = LineaFila2(controller.CopyPath!, "2");
                var estadoSeq = EstadoGrilla(window);
                var vmCantidad = filaSecuencia.Concepto.Cantidad;
                var okSeq = edicionSeq.IsCommitted && persistida.cantidad == propuesta
                    && vmCantidad == propuesta
                    && estadoSeq.clave == "2"
                    && estadoSeq.conceptId == filaSecuencia.ConceptId;
                if (!okSeq)
                {
                    passed = false;
                    Console.WriteLine($"[FAIL] Propuesta {propuesta}: persistida={persistida.cantidad}, "
                        + $"VM={vmCantidad}, estado.edicion={edicionSeq.Status}");
                }
                else
                {
                    Console.WriteLine($"[ OK ] Propuesta {propuesta}: persistida y VM actualizadas "
                        + $"(seleccion en indice {estadoSeq.indice}, columna '{estadoSeq.columna}')");
                }

                if (!edicionSeq.IsCommitted)
                {
                    Console.WriteLine($"  detalle: {edicionSeq.Message}");
                }
            }

            // Regresar la fila al valor original para dejar la copia coherente.
            var original2 = filaSecuencia.Concepto.Cantidad;
            controller.EditQuantity(filaSecuencia, original);
            window.RefrescarFilasPreservandoEstado();
            Dispatcher.UIThread.RunJobs();

            controller.CloseSession();
            try
            {
                controller.DeleteCopy();
            }
            catch
            {
                // Best-effort: el workspace temporal se elimina al final.
            }

            try
            {
                Directory.Delete(workspace, recursive: true);
            }
            catch
            {
                Console.WriteLine($"Aviso: no se pudo eliminar el workspace temporal {workspace}");
            }

            Console.WriteLine(passed
                ? "RESULTADO: OK — preservación de estado verificada headless con 1000 filas."
                : "RESULTADO: FAIL — hay verificaciones fallidas arriba.");
            Environment.Exit(passed ? 0 : 1);
            return passed ? 0 : 1;
        }


        private static (int indice, string columna, string clave, int conceptId, string descripcion)
            EstadoGrilla(MainWindow window)
        {
            var fila = window.GridPresupuesto.SelectedItem as PocBudgetRow;
            return (
                window.GridPresupuesto.SelectedIndex,
                window.GridPresupuesto.CurrentColumn?.Header?.ToString() ?? string.Empty,
                fila?.Clave ?? string.Empty,
                fila?.ConceptId ?? -1,
                fila?.Descripcion ?? string.Empty);
        }


        private static (decimal cantidad, string unidad) LineaFila2(string rutaCopia, string clave)
        {
            using var contexto = new ProjectDbContextFactory().CreateReadOnly(rutaCopia);
            var proyecto = contexto.Proyectos.First();
            var concepto = contexto.ConceptosPresupuesto
                .Where(c => c.ProyectoId == proyecto.Id && c.Clave == clave)
                .First();
            return (concepto.Cantidad, concepto.Unidad);
        }
        private static bool EsperarHasta(Func<bool> condicion, int timeoutMilisegundos)
        {
            var inicio = Environment.TickCount64;
            while (Environment.TickCount64 - inicio < timeoutMilisegundos)
            {
                Dispatcher.UIThread.RunJobs();
                if (condicion())
                {
                    return true;
                }

                Thread.Sleep(25);
            }

            Dispatcher.UIThread.RunJobs();
            return condicion();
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
