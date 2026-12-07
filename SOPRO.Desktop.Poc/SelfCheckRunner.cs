using System.Globalization;
using SOPRO.Application.Contracts;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Ejecución sin interfaz del ciclo de la PoC (misma orquestación que la UI):
    /// duplicar → abrir → verificar bloqueo → editar cantidad y descripción →
    /// cerrar → reabrir → verificar persistencia → verificar que el original no
    /// cambió. Cada paso se imprime con su resultado; el código de salida es 0
    /// solo si todos los pasos exigidos pasan.
    /// </summary>
    public static class SelfCheckRunner
    {
        public static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var sourcePath = GetOption(args, "--origen");
            var workspaceOverride = GetOption(args, "--workspace");
            var culturaNombre = GetOption(args, "--cultura");
            var deleteCopy = args.Any(a => a.Equals("--limpiar-copia", StringComparison.OrdinalIgnoreCase));

            try
            {
                if (!string.IsNullOrWhiteSpace(culturaNombre))
                {
                    var cultura = new CultureInfo(culturaNombre);
                    CultureInfo.CurrentCulture = cultura;
                    CultureInfo.CurrentUICulture = cultura;
                    CultureInfo.DefaultThreadCurrentCulture = cultura;
                    Console.WriteLine(
                        $"Cultura forzada: {cultura.Name} "
                        + $"(decimal '{cultura.NumberFormat.NumberDecimalSeparator}', "
                        + $"grupo '{cultura.NumberFormat.NumberGroupSeparator}')");
                }

                var controller = workspaceOverride is null
                    ? new PocProjectController()
                    : new PocProjectController(new ProjectWorkspaceService(
                        workspaceOverride,
                        Path.Combine(workspaceOverride, "DatosLocales")));

                sourcePath ??= PocProjectController.FindDefaultFixturePath();
                if (!File.Exists(sourcePath))
                {
                    Console.WriteLine($"[FALLO] El proyecto de prueba indicado no existe: {sourcePath}");
                    return 1;
                }

                // El fixture rastreado (o cualquier origen) NUNCA se duplica en
                // sitio: el diseño vigente de duplicación toma el candado del
                // origen, lo que crearía un .lock junto al archivo. La copia de
                // trabajo vive en el workspace temporal y es desechable; la
                // integridad del ORIGINAL se verifica por hash y sidecars.
                var carpetaOrigen = Path.Combine(
                    workspaceOverride ?? Path.GetTempPath(), "origen-trabajo");
                Directory.CreateDirectory(carpetaOrigen);
                var origenTrabajo = Path.Combine(carpetaOrigen, Path.GetFileName(sourcePath));
                File.Copy(sourcePath, origenTrabajo, overwrite: true);
                Console.WriteLine($"Origen de trabajo (copia temporal): {origenTrabajo}");

                var cantidadReproduccion = !string.IsNullOrWhiteSpace(culturaNombre);
                var ok = Execute(controller, sourcePath, origenTrabajo, deleteCopy, cantidadReproduccion);
                Console.WriteLine(ok
                    ? "RESULTADO: OK — todos los pasos exigidos pasaron."
                    : "RESULTADO: FAIL — hay pasos fallidos arriba.");
                return ok ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FALLO] {ex.GetType().Name}: {ex.Message}");
                Console.WriteLine("RESULTADO: FAIL — el ciclo abortó con un error no controlado.");
                return 1;
            }
        }

        private static bool Execute(
            PocProjectController controller,
            string sourcePath,
            string origenTrabajo,
            bool deleteCopy,
            bool cantidadReproduccion)
        {
            var passed = true;

            var hashBefore = string.Empty;
            var hashOrigenTrabajo = string.Empty;
            Step(ref passed, "1. Hash SHA-256 del original (antes del ciclo)", () =>
            {
                hashBefore = PocProjectController.HashFileSha256(sourcePath);
                hashOrigenTrabajo = PocProjectController.HashFileSha256(origenTrabajo);
                return hashBefore == hashOrigenTrabajo
                    ? $"{hashBefore} (copia de trabajo idéntica; el original nunca se duplica en sitio)"
                    : $"FALLO: la copia de trabajo difiere del original ({hashOrigenTrabajo})";
            });

            var copyName = $"PoC-Auto-{DateTime.Now:yyyyMMdd-HHmmss}";
            var snapshotObtained = false;
            Step(ref passed, "2. Preparar duplicado desde la copia de trabajo temporal y abrirlo", () =>
            {
                var snapshot = controller.PrepareCopyAndOpen(origenTrabajo, copyName);
                snapshotObtained = true;
                return $"{snapshot.RowCount} filas de presupuesto cargadas";
            });

            if (!snapshotObtained)
            {
                Console.WriteLine("[FAIL] Sin copia abierta no se puede continuar el ciclo.");
                return false;
            }

            string lockRejectionMessage = string.Empty;
            var lockRejected = true;
            Step(ref passed, "3. Segunda apertura EN ESTE PROCESO rechazada por candado (no es prueba entre procesos)", () =>
            {
                var message = controller.TrySecondOpenExpectingLockRejection();
                lockRejectionMessage = message ?? "NO FUE RECHAZADA";
                return message is null
                    ? "FALLO: la segunda apertura no fue rechazada"
                    : "Rechazada: " + message.Split('\n')[0].Trim();
            }, requiresSuccess: false);

            if (lockRejectionMessage == "NO FUE RECHAZADA")
            {
                lockRejected = false;
            }

            if (!lockRejected)
            {
                passed = false;
                Console.WriteLine("[FAIL] La semántica de bloqueo no rechazó la segunda apertura en el mismo proceso.");
            }

            // Fallo cerrado en TODOS los sistemas: si un subproceso independiente
            // logra abrir la copia con la sesión activa, el selfcheck falla aquí
            // mismo. El resultado es por corrida y por sistema operativo: pasarlo
            // en Windows no declara resuelto el riesgo en Linux/macOS ni la
            // carrera de borrado posterior a la liberación del candado.
            Step(ref passed, "3b. Sonda ENTRE PROCESOS real (subproceso --probar-bloqueo)", () =>
            {
                var (exitCode, output) = RunLockProbeSubprocess(controller.CopyPath!);
                if (exitCode == 0)
                {
                    return "Apertura del subproceso rechazada por el candado: " + output;
                }

                if (exitCode == 1)
                {
                    return $"FALLO: otro proceso abrió el proyecto con la sesión activa ({output})";
                }

                return $"FALLO: la sonda entre procesos terminó con código {exitCode}: {output}";
            });

            decimal originalQuantity = 0m;
            decimal proposedQuantity = 0m;
            string originalDescription = string.Empty;
            string proposedDescription = string.Empty;
            var unidadPropuestaEdicion = string.Empty;
            string editedRowClave = string.Empty;
            PocBudgetRow[] rows = [];

            Step(ref passed, "4. Cargar grilla (ruta BudgetLoadService) y elegir fila editable", () =>
            {
                rows = controller.LoadRows().ToArray();
                var row = rows.FirstOrDefault(r => r.EditableCantidad)
                    ?? throw new InvalidOperationException("El proyecto de prueba no tiene conceptos con matriz.");
                originalQuantity = row.Concepto.Cantidad;
                originalDescription = row.Concepto.Descripcion ?? string.Empty;
                proposedQuantity = cantidadReproduccion ? 1.5m : originalQuantity + 7m;
                proposedDescription = originalDescription + " [editada por PoC]";
                editedRowClave = row.Clave;
                return cantidadReproduccion
                    ? $"Fila {editedRowClave}: cantidad {originalQuantity} → propuesta decimal 1,5 (reproducción)"
                    : $"Fila {editedRowClave}: cantidad {originalQuantity}, {rows.Length} filas totales";
            });

            Step(ref passed, "4b. Parseo de cantidad sin ambigüedad en varias culturas (TryParseCantidad)", () =>
            {
                var fallos = new List<string>();
                // Reglas de la revision: grupos correctamente ubicados se aceptan
                // (el decimal viaja sin serializacion tras #281); el separador de
                // grupo mal ubicado y el decimal de otra cultura se RECHAZAN
                // ("1,5" en es-MX y "1.5" en es-ES ya no se interpretan 15);
                // negativos y grupos grandes validos; texto no numerico rechazado.
                var casos = new (string Cultura, string Texto, bool Esperado, decimal Valor)[]
                {
                    ("es-ES", "1,5", true, 1.5m),
                    ("es-ES", "1.234,5", true, 1234.5m),
                    ("es-ES", "1.5", false, 0m),
                    ("es-ES", "-1.234,5", true, -1234.5m),
                    ("es-ES", "12.345.678,9", true, 12345678.9m),
                    ("es-MX", "1.5", true, 1.5m),
                    ("es-MX", "1,234.5", true, 1234.5m),
                    ("es-MX", "-1,234.5", true, -1234.5m),
                    ("es-MX", "1,234,567.89", true, 1234567.89m),
                    ("es-MX", "34,581.3000", true, 34581.3m),
                    ("es-MX", "1,5", false, 0m),
                    ("es-MX", "12,34,5", false, 0m),
                    ("es-MX", "no-es-numero", false, 0m)
                };

                foreach (var (culturaNombre, texto, esperado, valorEsperado) in casos)
                {
                    var cultura = new CultureInfo(culturaNombre);
                    var aceptado = PocProjectController.TryParseCantidad(texto, out var valor, cultura);
                    if (aceptado != esperado || (aceptado && valor != valorEsperado))
                    {
                        fallos.Add($"{culturaNombre} \"{texto}\": aceptado={aceptado}, valor={valor}, "
                            + $"esperado={esperado}/{valorEsperado}");
                    }
                }

                return fallos.Count == 0
                    ? $"{casos.Length} casos verificados: grupos correctamente ubicados aceptados; "
                    + "grupo mal ubicado y decimal de otra cultura rechazados (1,5 en es-MX y "
                    + "1.5 en es-ES ya no se interpretan 15)"
                    : $"FALLO: {string.Join("; ", fallos)}";
            });

            Step(ref passed, "4c. Validación de descripción en la PoC (fallo cerrado)", () =>
            {
                var casos = new (string? Texto, bool Esperado)[]
                {
                    ("Texto válido", true),
                    (" ", false),
                    ("", false),
                    (null, false)
                };

                var fallos = casos
                    .Where(c => PocProjectController.TextoPropuestoValido(c.Texto) != c.Esperado)
                    .Select(c => $"\"{c.Texto}\"")
                    .ToList();

                return fallos.Count == 0
                    ? "Texto vacío o de solo espacios rechazado; texto válido aceptado"
                    : $"FALLO: casos desviados: {string.Join(", ", fallos)}";
            });

            Step(ref passed, "4d. Totales visuales de agrupadores al abrir (CalculateAggregatorTotals sobre importes visibles)", () =>
                VerificarTotalesVisuales(controller));

            Step(ref passed, "4e. Interpretación de importes visibles: fallo explícito y culturas es-ES/es-MX", () =>
                VerificarInterpretacionImportes());

            Step(ref passed, "5. Edición de cantidad con ExecuteQuantityEditCommand (ADR-0001)", () =>
            {
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var result = controller.EditQuantity(row, proposedQuantity);
                return result.IsCommitted
                    ? $"Confirmada: cantidad {originalQuantity} → {proposedQuantity}"
                    : $"FALLO: no confirmada ({result.Status}): {result.Message}";
            });

            Step(ref passed, "6. Ediciones de texto con ExecuteTextEditCommand (ADR-0001): descripción y unidad", () =>
            {
                var fila = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var descripcion = controller.EditCampoTexto(fila, BudgetTextEditField.Descripcion, proposedDescription);
                var filaTrasDescripcion = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var unidadPropuesta = filaTrasDescripcion.Unidad + "-P";
                var unidad = controller.EditCampoTexto(filaTrasDescripcion, BudgetTextEditField.Unidad, unidadPropuesta);
                unidadPropuestaEdicion = unidad.IsCommitted ? unidadPropuesta : unidadPropuestaEdicion;
                var ok = descripcion.IsCommitted && unidad.IsCommitted;
                return ok
                    ? "Descripción y unidad confirmadas con el comando canónico"
                    : $"FALLO: descripción=({descripcion.Status}) unidad=({unidad.Status})";
            });

            Step(ref passed, "7. Recarga en caliente de la grilla con la sesión abierta", () =>
            {
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                return $"Cantidad visible: {row.Cantidad} | Descripción visible: {row.Descripcion}";
            });

            Step(ref passed, "7b. Totales visuales de agrupadores tras la edición (múltiples niveles)", () =>
                VerificarTotalesVisuales(controller));

            Step(ref passed, "8. Cerrar sesión y RE-ADQUIRIR el candado de la copia", () =>
            {
                controller.CloseSession();
                return controller.VerificarReadquisicionCandado();
            });

            Step(ref passed, "9. Reabrir la copia y verificar persistencia", () =>
            {
                controller.ReopenCopy();
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var persistedQuantity = row.Concepto.Cantidad;
                var persistedDescription = row.Concepto.Descripcion ?? string.Empty;

                var descriptionOk = string.Equals(persistedDescription, proposedDescription, StringComparison.Ordinal);
                var persistedUnidad = row.Concepto.Unidad ?? string.Empty;
                var unidadOk = string.IsNullOrWhiteSpace(unidadPropuestaEdicion)
                    || string.Equals(persistedUnidad, unidadPropuestaEdicion, StringComparison.Ordinal);
                var quantityOk = persistedQuantity == proposedQuantity;
                return quantityOk && descriptionOk && unidadOk
                    ? $"Cantidad persistida exactamente {persistedQuantity}, unidad {persistedUnidad} y "
                    + "descripción correctas (sin corrupción de cultura)"
                    : $"FALLO: cantidad={persistedQuantity} (esperada exactamente {proposedQuantity}), "
                    + $"unidad={persistedUnidad} (esperada {unidadPropuestaEdicion}), "
                    + $"descripción={persistedDescription} (esperada {proposedDescription})";
            });

            Step(ref passed, "10. Original intacto y SIN sidecars junto al original rastreado", () =>
            {
                var hashAfter = PocProjectController.HashFileSha256(sourcePath);
                var sidecars = new[] { "-wal", "-shm", "-journal", ".lock" }
                    .Where(suffix => File.Exists(sourcePath + suffix))
                    .ToList();
                var unchanged = string.Equals(hashBefore, hashAfter, StringComparison.OrdinalIgnoreCase);
                return unchanged && sidecars.Count == 0
                    ? "Original intacto (hash igual) y sin sidecars (.lock/-wal/-shm/-journal) junto al original rastreado"
                    : $"FALLO: hash {(unchanged ? "igual" : "CAMBIADO")}, sidecars: {string.Join(", ", sidecars)}";
            });

            Step(ref passed, "11. Cierre final de la sesión y RE-ADQUISICIÓN del candado", () =>
            {
                controller.CloseSession();
                return controller.VerificarReadquisicionCandado();
            });

            if (deleteCopy && controller.CopyPath is not null)
            {
                Step(ref passed, "12. Eliminar la copia (--limpiar-copia)", () =>
                    controller.DeleteCopy() ? "Copia eliminada" : "La copia ya no existía");
            }

            Console.WriteLine();
            Console.WriteLine($"Copia conservada en: {controller.CopyPath ?? "(eliminada)"}");
            return passed;
        }

        private static (int ExitCode, string Output) RunLockProbeSubprocess(string copyPath)
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                throw new InvalidOperationException(
                    "No se pudo localizar el ejecutable de la PoC para la sonda entre procesos.");
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = executable,
                Arguments = $"--probar-bloqueo \"{copyPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = System.Diagnostics.Process.Start(startInfo)
                ?? throw new InvalidOperationException("El subproceso de bloqueo no se pudo iniciar.");
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(60_000);
            return (process.ExitCode, output);
        }

        private static string VerificarTotalesVisuales(PocProjectController controller)
        {
            var filas = controller.LoadRows();
            var snapshot = new List<BudgetHierarchyRow>();
            for (var i = 0; i < filas.Count; i++)
            {
                var esConcepto = string.Equals(filas[i].Tipo, "Concepto", StringComparison.OrdinalIgnoreCase);
                snapshot.Add(new BudgetHierarchyRow
                {
                    RowIndex = i,
                    Tipo = esConcepto ? "Concepto" : filas[i].Tipo,
                    Importe = esConcepto ? ParseImporteVisible(filas[i].Importe) : 0m,
                    HasContent = true,
                    IsConcept = esConcepto
                });
            }

            var totales = BudgetHierarchyService.CalculateAggregatorTotals(snapshot);
            var niveles = new SortedSet<string>();
            var fallos = new List<string>();
            foreach (var par in totales)
            {
                var filaAgrupador = filas[par.Key];
                var importeMostrado = ParseImporteVisible(filaAgrupador.Importe);
                niveles.Add(filaAgrupador.Tipo);
                if (importeMostrado != par.Value)
                {
                    fallos.Add($"{filaAgrupador.Tipo} \"{filaAgrupador.Clave}\": "
                        + $"visible={filaAgrupador.Importe} esperado={par.Value}");
                }
            }

            return fallos.Count == 0
                ? $"{totales.Count} agrupadores en {niveles.Count} niveles "
                + $"({string.Join(", ", niveles)}): importe visible = suma jerárquica exacta de conceptos visibles"
                : $"FALLO: {string.Join("; ", fallos)}";
        }

        private static decimal ParseImporteVisible(string texto)
            => decimal.TryParse(texto, NumberStyles.Currency, CultureInfo.CurrentCulture, out var valor)
                ? valor
                : 0m;

        private static string VerificarInterpretacionImportes()
        {
            var fallos = new List<string>();

            // 1) Importe interpretable: el mismo texto se lee exacto en es-ES y es-MX
            //    cuando se usa la cultura que lo formateó (el parseo es el inverso
            //    del formato de pantalla; sin ambigüedad entre culturas).
            foreach (var nombre in new[] { "es-ES", "es-MX" })
            {
                var cultura = CultureInfo.GetCultureInfo(nombre);
                var texto = 1234.56m.ToString("C2", cultura);
                var display = new BudgetGridRowDisplay
                {
                    Concepto = new ConceptoPresupuesto { Clave = "T", Descripcion = "prueba de cultura" },
                    ValuesByInternalName = new Dictionary<string, object?> { ["Importe"] = texto }
                };

                try
                {
                    var leido = PocProjectController.ImporteVisibleDeConcepto(display, cultura);
                    if (leido != 1234.56m)
                    {
                        fallos.Add($"{nombre}: leído {leido} de \"{texto}\" (esperado 1234.56)");
                    }
                }
                catch (Exception ex)
                {
                    fallos.Add($"{nombre}: \"{texto}\" rechazado indebidamente ({ex.Message})");
                }
            }

            // 2) Importe no interpretable: fallo explícito con la fila identificada.
            var displayBasura = new BudgetGridRowDisplay
            {
                Concepto = new ConceptoPresupuesto { Clave = "X", Descripcion = "prueba de fallo" },
                ValuesByInternalName = new Dictionary<string, object?> { ["Importe"] = "no-es-un-importe" }
            };
            try
            {
                PocProjectController.ImporteVisibleDeConcepto(displayBasura);
                fallos.Add("texto ilegible no lanzó la excepción esperada");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("\"X\""))
            {
                // Esperado: la fila queda identificada en el mensaje.
            }
            catch (Exception ex)
            {
                fallos.Add($"texto ilegible lanzó una excepción inesperada: {ex.GetType().Name}");
            }

            // 3) Importe ausente: también fallo explícito, nunca cero silencioso.
            var displayVacio = new BudgetGridRowDisplay
            {
                Concepto = new ConceptoPresupuesto { Clave = "V", Descripcion = "prueba de ausente" },
                ValuesByInternalName = new Dictionary<string, object?>()
            };
            try
            {
                PocProjectController.ImporteVisibleDeConcepto(displayVacio);
                fallos.Add("importe ausente no lanzó la excepción esperada");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("(ausente)"))
            {
                // Esperado: la ausencia queda identificada en el mensaje.
            }
            catch (Exception ex)
            {
                fallos.Add($"importe ausente lanzó una excepción inesperada: {ex.GetType().Name}");
            }

            return fallos.Count == 0
                ? "es-ES y es-MX interpretan el importe formateado en su cultura; texto ilegible "
                + "y ausente fallan explícitamente con la fila identificada (nunca cero silencioso)"
                : $"FALLO: {string.Join("; ", fallos)}";
        }

        private static void Step(
            ref bool passed,
            string title,
            Func<string> action,
            bool requiresSuccess = true)
        {
            try
            {
                var detail = action();
                var failed = requiresSuccess && detail.Contains("FALLO", StringComparison.Ordinal);
                var mark = failed ? "[FAIL]" : "[ OK ]";
                if (failed)
                {
                    passed = false;
                }

                Console.WriteLine($"{mark} {title}: {detail}");
            }
            catch (Exception ex)
            {
                passed = false;
                Console.WriteLine($"[FAIL] {title}: {ex.GetType().Name}: {ex.Message}");
            }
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