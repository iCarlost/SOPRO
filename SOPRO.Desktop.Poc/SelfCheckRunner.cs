using System.Globalization;
using SOPRO.Application.Contracts;
using SOPRO.Application.Services;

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

                var cantidadReproduccion = !string.IsNullOrWhiteSpace(culturaNombre);
                var ok = Execute(controller, sourcePath, deleteCopy, cantidadReproduccion);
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
            bool deleteCopy,
            bool cantidadReproduccion)
        {
            var passed = true;

            var hashBefore = string.Empty;
            Step(ref passed, "1. Hash SHA-256 del original (antes del ciclo)", () =>
            {
                hashBefore = PocProjectController.HashFileSha256(sourcePath);
                return hashBefore;
            });

            var copyName = $"PoC-Auto-{DateTime.Now:yyyyMMdd-HHmmss}";
            var snapshotObtained = false;
            Step(ref passed, "2. Preparar duplicado del proyecto de prueba y abrirlo", () =>
            {
                var snapshot = controller.PrepareCopyAndOpen(sourcePath, copyName);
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

            var crossProcessExpected = OperatingSystem.IsWindows();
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
            }, requiresSuccess: crossProcessExpected);
            if (!crossProcessExpected)
            {
                Console.WriteLine("       Nota: en esta plataforma el resultado de la sonda se registra sin exigirlo; "
                    + "la semántica de candado entre procesos debe validarse con una corrida en ese SO.");
            }

            decimal originalQuantity = 0m;
            decimal proposedQuantity = 0m;
            string originalDescription = string.Empty;
            string proposedDescription = string.Empty;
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

            Step(ref passed, "4b. Parseo de cantidad sin ambigüedad de cultura (TryParseCantidad)", () =>
            {
                var formato = CultureInfo.CurrentCulture.NumberFormat;
                var valido = PocProjectController.TryParseCantidad($"1{formato.NumberDecimalSeparator}5", out var valor);
                var conGrupo = PocProjectController.TryParseCantidad(
                    $"1{formato.NumberGroupSeparator}234{formato.NumberDecimalSeparator}5", out _);
                return valido && valor == 1.5m && !conGrupo
                    ? $"Decimal simple aceptado; separador de grupo ({formato.NumberGroupSeparator}) rechazado"
                    : $"FALLO: valido={valido}, valor={valor}, conGrupo={conGrupo}";
            });

            Step(ref passed, "5. Edición de cantidad con ExecuteQuantityEditCommand (ADR-0001)", () =>
            {
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var result = controller.EditQuantity(row, proposedQuantity);
                return result.IsCommitted
                    ? $"Confirmada: cantidad {originalQuantity} → {proposedQuantity}"
                    : $"FALLO: no confirmada ({result.Status}): {result.Message}";
            });

            Step(ref passed, "6. Edición de descripción con ExecuteTextEditCommand (ADR-0001)", () =>
            {
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var result = controller.EditDescription(row, proposedDescription);
                return result.IsCommitted
                    ? "Confirmada"
                    : $"FALLO: no confirmada ({result.Status}): {result.Message}";
            });

            Step(ref passed, "7. Recarga en caliente de la grilla con la sesión abierta", () =>
            {
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                return $"Cantidad visible: {row.Cantidad} | Descripción visible: {row.Descripcion}";
            });

            Step(ref passed, "8. Cerrar sesión (liberación de contexto y candado)", () =>
            {
                controller.CloseSession();
                var lockFile = controller.CopyPath + ".lock";
                return File.Exists(lockFile)
                    ? $"FALLO: el candado sigue presente ({lockFile})"
                    : "Candado liberado";
            });

            Step(ref passed, "9. Reabrir la copia y verificar persistencia", () =>
            {
                controller.ReopenCopy();
                var row = controller.LoadRows().First(r => r.Clave == editedRowClave);
                var persistedQuantity = row.Concepto.Cantidad;
                var persistedDescription = row.Concepto.Descripcion ?? string.Empty;

                var descriptionOk = string.Equals(persistedDescription, proposedDescription, StringComparison.Ordinal);
                var quantityOk = persistedQuantity == proposedQuantity;
                return quantityOk && descriptionOk
                    ? $"Cantidad persistida exactamente {persistedQuantity} y descripción persistida "
                    + "correctas (sin corrupción de cultura)"
                    : $"FALLO: cantidad={persistedQuantity} (esperada exactamente {proposedQuantity}), "
                    + $"descripción={persistedDescription} (esperada {proposedDescription})";
            });

            Step(ref passed, "10. Hash SHA-256 del original (tras el ciclo, sin sidecars)", () =>
            {
                var hashAfter = PocProjectController.HashFileSha256(sourcePath);
                var sidecars = new[] { "-wal", "-shm", "-journal" }
                    .Where(suffix => File.Exists(sourcePath + suffix))
                    .ToList();
                var unchanged = string.Equals(hashBefore, hashAfter, StringComparison.OrdinalIgnoreCase);
                return unchanged && sidecars.Count == 0
                    ? "Original intacto y sin sidecars"
                    : $"FALLO: hash {(unchanged ? "igual" : "CAMBIADO")}, sidecars: {string.Join(", ", sidecars)}";
            });

            Step(ref passed, "11. Cierre final de la sesión (sin residuo de candado)", () =>
            {
                controller.CloseSession();
                var lockFile = controller.CopyPath + ".lock";
                return File.Exists(lockFile)
                    ? $"FALLO: el candado sigue presente ({lockFile})"
                    : "Sesión cerrada y candado eliminado";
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
