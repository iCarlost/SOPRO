using SOPRO.Application.Contracts;
using SOPRO.Application.Models;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Sonda del diseño VIGENTE de #282, entre procesos reales: duplica una copia
    /// desde una copia temporal del fixture (nunca duplica el archivo rastreado en
    /// sitio), abre una sesión en el proceso padre y verifica con subprocesos que
    /// (a) una apertura concurrente es rechazada con la sesión activa y (b) tras
    /// cerrar la sesión otro proceso SÍ puede abrir el proyecto (readquisición).
    /// Complementa a --probar-bloqueo (que solo evalúa un intento aislado).
    /// </summary>
    public static class CurrentDesignLockProbe
    {
        public static int Run(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            var ejecutable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(ejecutable) || !File.Exists(ejecutable))
            {
                Console.WriteLine("FALLO: no se pudo localizar el ejecutable de la PoC.");
                return 3;
            }

            var workspace = GetOption(args, "--workspace");
            workspace ??= Path.Combine(Path.GetTempPath(), "opencode", $"poc-lock-actual-{DateTime.Now:yyyyMMdd-HHmmss}");
            workspace = Path.GetFullPath(workspace);
            Directory.CreateDirectory(workspace);
            Console.WriteLine($"Workspace temporal: {workspace}");

            var passed = true;

            // Origen: copia temporal del fixture rastreado (nunca duplicar en sitio).
            var fixture = FixtureParaSonda(workspace);
            var fixtureRastreado = PocProjectController.TryFindDefaultFixturePath();
            var hashFixture = PocProjectController.HashFileSha256(fixture);
            Console.WriteLine($"Origen de trabajo (copia temporal): {fixture}");

            var controller = new PocProjectController(new ProjectWorkspaceService(
                workspace,
                Path.Combine(workspace, "DatosLocales")));

            var copiaNombre = $"PoC-Lock-{DateTime.Now:yyyyMMdd-HHmmss}";
            PocSessionSnapshot snapshot;
            try
            {
                snapshot = controller.PrepareCopyAndOpen(fixture, copiaNombre);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] La duplicación/apertura falló: {ex.Message}");
                return 1;
            }

            Console.WriteLine($"[ OK ] Copia abierta en el padre: {snapshot.CopyPath}");

            // (a) Apertura concurrente con sesión activa: RECHAZADA.
            var (codigoActivo, salidaActiva) = EjecutarHijo(ejecutable, snapshot.CopyPath);
            if (codigoActivo == 0)
            {
                Console.WriteLine($"[ OK ] Hijo rechazado con la sesión activa: {salidaActiva}");
            }
            else
            {
                passed = false;
                Console.WriteLine($"[FAIL] Hijo NO rechazado con la sesión activa (código {codigoActivo}): {salidaActiva}");
            }

            // (b) Tras cerrar la sesión del padre: el hijo SÍ abre (readquisición
            // entre procesos), valida la copia y cierra su propia sesión.
            controller.CloseSession();
            var (codigoCerrado, salidaCerrado) = EjecutarHijo(ejecutable, snapshot.CopyPath);
            if (codigoCerrado == 1)
            {
                Console.WriteLine($"[ OK ] Tras cerrar la sesión, otro proceso abrió la copia y la validó: {salidaCerrado}");
            }
            else
            {
                passed = false;
                Console.WriteLine($"[FAIL] La readquisición entre procesos falló (código {codigoCerrado}): {salidaCerrado}");
            }

            // Estado del archivo .lock junto a la copia: el diseño vigente puede
            // conservarlo; se registra, no se afirma ni se borra nada ajeno.
            var lockCopia = snapshot.CopyPath + ".lock";
            Console.WriteLine(File.Exists(lockCopia)
                ? "INFO: el .lock de la copia sigue presente (persistente por diseño #282; el candado es el handle)."
                : "INFO: el .lock de la copia no está presente tras el ciclo.");

            // El fixture rastreado: hash intacto y sin sidecars nuevos (el .lock
            // persistente junto a la COPIA temporal es esperado por diseño).
            var hashFinal = PocProjectController.HashFileSha256(fixture);
            var sidecars = new[] { "-wal", "-shm", "-journal", ".lock" }
                .Where(s => File.Exists(fixture + s))
                .ToList();
            var trackedOk = true;
            if (fixtureRastreado is not null)
            {
                var hashTracked = PocProjectController.HashFileSha256(fixtureRastreado);
                var sidecarsTracked = new[] { "-wal", "-shm", "-journal", ".lock" }
                    .Where(s => File.Exists(fixtureRastreado + s))
                    .ToList();
                trackedOk = hashTracked == hashFixture && sidecarsTracked.Count == 0;
                if (!trackedOk)
                {
                    Console.WriteLine($"[FAIL] Fixture rastreado afectado: hash igual={hashTracked == hashFixture}, "
                        + $"sidecars={string.Join(", ", sidecarsTracked)}");
                }
            }

            if (hashFinal == hashFixture && trackedOk)
            {
                Console.WriteLine("[ OK ] Origen temporal íntegro y fixture rastreado intacto sin sidecars");
            }
            else
            {
                passed = false;
                Console.WriteLine($"[FAIL] Origen temporal modificado o verificación del rastreado fallida: hash igual={hashFinal == hashFixture}");
            }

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
                ? "RESULTADO: OK — sonda del diseño actual correcta (rechazo con sesión activa + readquisición entre procesos)."
                : "RESULTADO: FAIL — hay verificaciones fallidas arriba.");
            return passed ? 0 : 1;
        }

        private static string FixtureParaSonda(string workspace)
        {
            var fixture = PocProjectController.TryFindDefaultFixturePath()
                ?? throw new FileNotFoundException("No se encontró el proyecto sintético de prueba.");
            var destino = Path.Combine(workspace, "origen-trabajo", Path.GetFileName(fixture));
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            File.Copy(fixture, destino, overwrite: true);
            return destino;
        }

        private static (int Codigo, string Salida) EjecutarHijo(string ejecutable, string rutaCopia)
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = ejecutable,
                Arguments = $"--probar-bloqueo \"{rutaCopia}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proceso = System.Diagnostics.Process.Start(startInfo)
                ?? throw new InvalidOperationException("El subproceso no se pudo iniciar.");
            var salida = proceso.StandardOutput.ReadToEnd().Trim();
            proceso.WaitForExit(60_000);
            return (proceso.ExitCode, salida);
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
