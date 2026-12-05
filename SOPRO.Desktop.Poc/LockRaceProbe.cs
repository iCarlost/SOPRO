using System.Runtime.InteropServices;
using System.Text;
using SOPRO.Application.Services;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Sonda de la carrera liberar→borrar del candado de workspace
    /// (<see cref="WorkspaceLock"/>). No modifica el núcleo: ejecuta el mismo par
    /// de operaciones que <c>WorkspaceLock.Dispose</c> (cerrar el handle y borrar
    /// el archivo <c>.lock</c>) en actores de proceso separados, con un handshake
    /// entre ambas. El resultado es por sistema operativo y por corrida: no se
    /// extrapola a otro SO ni declara corregido el riesgo.
    ///
    /// Escena 1 (determinista): el titular simulado abre el archivo con los
    /// mismos parámetros que <c>WorkspaceLock.Acquire</c>
    /// (OpenOrCreate/ReadWrite/FileShare.None), cierra el handle, el retador
    /// adquiere con <see cref="WorkspaceLock.Acquire"/> real y recién entonces el
    /// titular ejecuta el borrado. Un tercer proceso intenta adquirir con la API
    /// real mientras el retador sigue vivo.
    ///
    /// Escena 2 (control): el titular usa <see cref="WorkspaceLock.Acquire"/> y
    /// <c>Dispose</c> literal. No hay punto observable entre las dos operaciones
    /// del Dispose, así que la carrera no se puede fijar de forma determinista;
    /// esta escena verifica el bloqueo básico y el traspaso normal.
    /// </summary>
    public static class LockRaceProbe
    {
        private const int HandshakeTimeoutMilliseconds = 30_000;
        private const int ActorExitTimeoutMilliseconds = 30_000;

        public static int RunParent(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            var keepWorkspace = HasFlag(args, "--conservar-workspace");
            var workspace = new ProbeWorkspace(GetOption(args, "--workspace"));
            var fixturePath = GetOption(args, "--origen") ?? PocProjectController.FindDefaultFixturePath();

            try
            {
                Console.WriteLine("== Sonda de carrera release->delete del candado de workspace ==");
                Console.WriteLine(
                    "[HISTORICA] Simula el ALGORITMO ANTIGUO (Dispose borraba el .lock). El diseño "
                    + "vigente de #282 ya no borra el .lock al liberar y la duplicación toma el candado "
                    + "del origen; sus verificaciones son --probar-bloqueo y --probar-candado-actual. "
                    + "No usar como validación del diseño actual.");
                Console.WriteLine(
                    $"OS: {RuntimeInformation.OSDescription} | Arquitectura: {RuntimeInformation.OSArchitecture}");
                Console.WriteLine($"Runtime: .NET {Environment.Version}");
                Console.WriteLine($"Workspace de la sonda: {workspace.Root}");
                if (ProbeRuntime.IsFileLockingDisabled())
                {
                    Console.WriteLine(
                        "[AVISO] El runtime tiene deshabilitado el bloqueo de archivos "
                        + "(System.IO.DisableFileLocking / DOTNET_SYSTEM_IO_DISABLEFILELOCKING); "
                        + "en Unix esto anula incluso FileShare.None y la corrida no es representativa.");
                }
                Console.WriteLine();

                var fixtureHashBefore = PocProjectController.HashFileSha256(fixturePath);
                var fixtureSidecarsBefore = ListSidecars(fixturePath);
                Console.WriteLine($"Fixture original: {fixturePath}");
                Console.WriteLine($"SHA-256 original (antes): {fixtureHashBefore}");
                if (fixtureSidecarsBefore.Count > 0)
                {
                    Console.WriteLine(
                        "[AVISO] El fixture ya tenía sidecars antes de la sonda: "
                        + string.Join(", ", fixtureSidecarsBefore));
                }

                var originDirectory = workspace.PathFor("origen-carrera");
                Directory.CreateDirectory(originDirectory);
                var simulatedProject = CopyFixture(fixturePath, originDirectory, "proyecto-candado-simulado.soproproj");
                var literalProject = CopyFixture(fixturePath, originDirectory, "proyecto-candado-literal.soproproj");

                var simulated = RunSimulatedScene(workspace, simulatedProject);
                Console.WriteLine();
                var literal = RunLiteralScene(workspace, literalProject);

                Console.WriteLine();
                var fixtureHashAfter = PocProjectController.HashFileSha256(fixturePath);
                var fixtureSidecarsAfter = ListSidecars(fixturePath);
                var newSidecars = fixtureSidecarsAfter
                    .Except(fixtureSidecarsBefore, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var hashUnchanged = string.Equals(
                    fixtureHashBefore,
                    fixtureHashAfter,
                    StringComparison.OrdinalIgnoreCase);
                var fixtureIntact = hashUnchanged && newSidecars.Count == 0;
                Console.WriteLine($"SHA-256 original (después): {fixtureHashAfter}");
                Console.WriteLine(
                    fixtureIntact
                        ? "[ OK ] Fixture original intacto y sin sidecars nuevos junto a él."
                        : $"[FALLO] Fixture original modificado o con sidecars nuevos: "
                          + $"hash {(hashUnchanged ? "igual" : "CAMBIADO")}, "
                          + $"sidecars nuevos: {(newSidecars.Count == 0 ? "ninguno" : string.Join(", ", newSidecars))}");

                Console.WriteLine();
                Console.WriteLine("== Veredicto de esta corrida ==");

                if (!simulated.Instrumented || !literal.Instrumented || !fixtureIntact)
                {
                    Console.WriteLine(
                        "[ERROR] La instrumentación no produjo un resultado concluyente; "
                        + "no se interpreta como ausencia ni como presencia de la carrera.");
                    return 3;
                }

                if (!literal.BasicLockRejected)
                {
                    Console.WriteLine(
                        "[ALERTA] El bloqueo básico entre procesos no rechazó a un tercero "
                        + "mientras el titular seguía activo en este OS. Es un hallazgo distinto "
                        + "de la carrera release->delete: el candado no impide la apertura concurrente.");
                    return 2;
                }

                if (simulated.RaceReproduced || literal.RaceReproduced)
                {
                    Console.WriteLine(
                        "[RIESGO CONFIRMADO] La carrera release->delete se reprodujo en este OS: "
                        + "un tercer proceso adquirió el candado con el retador todavía vivo. "
                        + "El código de WorkspaceLock no se modificó y el riesgo no está corregido.");
                    return 2;
                }

                Console.WriteLine(
                    "[SIN CARRERA OBSERVADA] En este OS y en este interleaving el tercer proceso fue "
                    + "rechazado. Esto NO demuestra que el riesgo esté corregido: es el resultado de "
                    + "una corrida en una sola plataforma y el diseño release->delete sigue igual.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR INSTRUMENTACIÓN] {ex.GetType().Name}: {ex.Message}");
                return 3;
            }
            finally
            {
                workspace.Cleanup(keepWorkspace);
            }
        }

        public static int RunActor(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            var start = Array.FindIndex(args, a => a.Equals("--actor-candado", StringComparison.OrdinalIgnoreCase));
            if (start < 0 || args.Length < start + 5)
            {
                Console.Error.WriteLine(
                    "Uso interno: --actor-candado <rol> <proyecto> <carpeta-senales> <etiqueta>");
                return 3;
            }

            var role = args[start + 1];
            var projectPath = args[start + 2];
            var signalsDirectory = args[start + 3];
            var tag = args[start + 4];

            try
            {
                return role switch
                {
                    "titular-simulado" => RunSimulatedHolder(projectPath, signalsDirectory, tag),
                    "titular-literal" => RunLiteralHolder(projectPath, signalsDirectory, tag),
                    "retador" => RunContender(projectPath, signalsDirectory, tag),
                    "intruso" => RunContender(projectPath, signalsDirectory, tag),
                    _ => throw new ArgumentException($"Rol de actor desconocido: {role}")
                };
            }
            catch (Exception ex)
            {
                ProbeSignals.TrySignal(
                    signalsDirectory,
                    tag + "-fatal",
                    $"{ex.GetType().Name}: {FirstLine(ex.Message)}");
                Console.Error.WriteLine(ex);
                return 5;
            }
        }

        private static int RunSimulatedHolder(string projectPath, string signalsDirectory, string tag)
        {
            var lockPath = projectPath + ".lock";
            FileStream? stream = null;

            try
            {
                // Mismos parámetros que WorkspaceLock.Acquire.
                stream = new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None);

                ProbeSignals.Signal(signalsDirectory, tag + "-held", "abierto");
                ProbeSignals.Wait(signalsDirectory, tag + "-close", HandshakeTimeoutMilliseconds);

                // Primera operación del Dispose: cerrar el handle.
                stream.Dispose();
                stream = null;
                ProbeSignals.Signal(signalsDirectory, tag + "-closed", "cerrado");

                ProbeSignals.Wait(signalsDirectory, tag + "-delete", HandshakeTimeoutMilliseconds);

                // Segunda operación del Dispose: borrar el archivo .lock.
                string result;
                try
                {
                    File.Delete(lockPath);
                    result = "deleted";
                }
                catch (Exception ex)
                {
                    result = "delete-error:" + ex.GetType().Name;
                }

                ProbeSignals.Signal(signalsDirectory, tag + "-result", result);
                return 0;
            }
            finally
            {
                stream?.Dispose();
            }
        }

        private static int RunLiteralHolder(string projectPath, string signalsDirectory, string tag)
        {
            IWorkspaceLock? workspaceLock = null;

            try
            {
                workspaceLock = WorkspaceLock.Acquire(projectPath);
                ProbeSignals.Signal(signalsDirectory, tag + "-held", "adquirido");
                ProbeSignals.Wait(signalsDirectory, tag + "-release", HandshakeTimeoutMilliseconds);

                // Dispose literal: no hay forma de pausar entre sus dos operaciones.
                workspaceLock.Dispose();
                workspaceLock = null;
                ProbeSignals.Signal(signalsDirectory, tag + "-released", "liberado");
                return 0;
            }
            finally
            {
                workspaceLock?.Dispose();
            }
        }

        private static int RunContender(string projectPath, string signalsDirectory, string tag)
        {
            IWorkspaceLock? workspaceLock = null;

            try
            {
                try
                {
                    workspaceLock = WorkspaceLock.Acquire(projectPath);
                }
                catch (WorkspaceLockedException)
                {
                    ProbeSignals.Signal(signalsDirectory, tag + "-result", "locked");
                    return 0;
                }

                ProbeSignals.Signal(signalsDirectory, tag + "-result", "ok");
                ProbeSignals.Wait(signalsDirectory, tag + "-release", HandshakeTimeoutMilliseconds);
                workspaceLock.Dispose();
                workspaceLock = null;
                ProbeSignals.Signal(signalsDirectory, tag + "-released", "liberado");
                return 0;
            }
            finally
            {
                workspaceLock?.Dispose();
            }
        }

        private static SceneResult RunSimulatedScene(ProbeWorkspace workspace, string projectPath)
        {
            var signals = workspace.PathFor("senales-simulada");
            Directory.CreateDirectory(signals);
            var lockPath = projectPath + ".lock";

            const string holderTag = "titular";
            const string contenderTag = "retador";
            const string intruderTag = "intruso";

            ProbeActor? holder = null;
            ProbeActor? contender = null;
            ProbeActor? intruder = null;
            var detail = new List<string>();
            var instrumented = true;
            var raceReproduced = false;
            var deleteResult = "no-ejecutado";

            try
            {
                Console.WriteLine("-- Escena 1: liberación simulada en dos pasos (determinista) --");
                Console.WriteLine(
                    "   El titular usa un FileStream con los mismos parámetros que WorkspaceLock.Acquire");
                Console.WriteLine(
                    "   y ejecuta por separado las DOS operaciones del Dispose: (1) cerrar el handle");
                Console.WriteLine(
                    "   FileShare.None y (2) borrar el .lock, con un handshake entre ambas. Retador e");
                Console.WriteLine("   intruso usan WorkspaceLock.Acquire real en procesos separados.");

                holder = new ProbeActor(
                    "--actor-candado", "titular-simulado", projectPath, signals, holderTag);
                detail.Add("titular abre el handle: " + WaitForSignal(signals, holderTag, holderTag + "-held"));

                ProbeSignals.Signal(signals, holderTag + "-close");
                detail.Add("titular cierra el handle: " + WaitForSignal(signals, holderTag, holderTag + "-closed"));

                contender = new ProbeActor(
                    "--actor-candado", "retador", projectPath, signals, contenderTag);
                var contenderResult = WaitForSignal(signals, contenderTag, contenderTag + "-result");
                detail.Add("retador tras el cierre: " + contenderResult);

                if (!string.Equals(contenderResult, "ok", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"El retador no adquirió el candado después de cerrarse el handle ({contenderResult}); "
                        + "el interleaving no se pudo fijar.");
                }

                ProbeSignals.Signal(signals, holderTag + "-delete");
                deleteResult = WaitForSignal(signals, holderTag, holderTag + "-result");
                detail.Add("borrado del titular: " + deleteResult);
                detail.Add(
                    "archivo .lock tras el borrado: "
                    + (File.Exists(lockPath) ? "existe" : "ausente"));

                intruder = new ProbeActor(
                    "--actor-candado", "intruso", projectPath, signals, intruderTag);
                var intruderResult = WaitForSignal(signals, intruderTag, intruderTag + "-result");
                detail.Add("intruso con el retador vivo: " + intruderResult);
                raceReproduced = string.Equals(intruderResult, "ok", StringComparison.Ordinal);

                if (raceReproduced)
                {
                    detail.Add("El intruso adquirió un segundo candado sobre el mismo proyecto.");

                    // Cascada: al liberar el retador, su Dispose borra el archivo
                    // que ahora pertenece al intruso.
                    ProbeSignals.Signal(signals, contenderTag + "-release");
                    detail.Add(
                        "liberación del retador: "
                        + WaitForSignal(signals, contenderTag, contenderTag + "-released"));
                    detail.Add(
                        "archivo .lock tras liberar el retador: "
                        + (File.Exists(lockPath) ? "existe" : "ausente"));

                    ProbeSignals.Signal(signals, intruderTag + "-release");
                    WaitForSignal(signals, intruderTag, intruderTag + "-released");
                }
                else
                {
                    ProbeSignals.Signal(signals, contenderTag + "-release");
                    detail.Add(
                        "liberación del retador: "
                        + WaitForSignal(signals, contenderTag, contenderTag + "-released"));
                }

                instrumented &= CheckExit(holder, holderTag, detail);
                instrumented &= CheckExit(contender, contenderTag, detail);
                instrumented &= CheckExit(intruder, intruderTag, detail);
            }
            catch (Exception ex)
            {
                instrumented = false;
                detail.Add("ERROR: " + ex.GetType().Name + ": " + FirstLine(ex.Message));
            }
            finally
            {
                ProbeSignals.TrySignal(signals, intruderTag + "-release");
                ProbeSignals.TrySignal(signals, contenderTag + "-release");
                ProbeSignals.TrySignal(signals, holderTag + "-delete");
                intruder?.Dispose();
                contender?.Dispose();
                holder?.Dispose();
                TryDelete(lockPath);
            }

            PrintDetail(detail);
            if (!instrumented)
            {
                Console.WriteLine("   RESULTADO: INSTRUMENTACIÓN INCOMPLETA");
            }
            else if (raceReproduced)
            {
                Console.WriteLine("   RESULTADO: CARRERA REPRODUCIDA EN ESTE SO");
                Console.WriteLine(
                    "   Explicación: el borrado del .lock no quedó impedido por el handle del retador; "
                    + "un tercer proceso creó un archivo nuevo (otro inodo) y obtuvo un segundo candado.");
            }
            else
            {
                Console.WriteLine("   RESULTADO: SIN CARRERA EN ESTE INTERLEAVING");
                if (deleteResult.StartsWith("delete-error:", StringComparison.Ordinal))
                {
                    Console.WriteLine(
                        $"   Explicación: el borrado del .lock falló ({deleteResult["delete-error:".Length..]}) "
                        + "porque otro handle lo retenía; el archivo siguió siendo el mismo y el "
                        + "intruso encontró el candado del retador.");
                }
            }

            return new SceneResult(instrumented, raceReproduced, true, string.Join(" | ", detail));
        }

        private static SceneResult RunLiteralScene(ProbeWorkspace workspace, string projectPath)
        {
            var signals = workspace.PathFor("senales-literal");
            Directory.CreateDirectory(signals);
            var lockPath = projectPath + ".lock";

            const string holderTag = "literal";
            const string baselineIntruderTag = "intruso-base";
            const string contenderTag = "literal-retador";
            const string finalIntruderTag = "intruso-final";

            ProbeActor? holder = null;
            ProbeActor? baselineIntruder = null;
            ProbeActor? contender = null;
            ProbeActor? finalIntruder = null;
            var detail = new List<string>();
            var instrumented = true;
            var raceReproduced = false;
            var basicLockRejected = false;

            try
            {
                Console.WriteLine("-- Escena 2: Dispose literal (control) --");
                Console.WriteLine(
                    "   El titular usa WorkspaceLock.Acquire + Dispose completo. Al no existir un punto");
                Console.WriteLine(
                    "   observable entre cerrar y borrar, esta escena no reproduce la carrera de forma");
                Console.WriteLine(
                    "   determinista; solo verifica el bloqueo básico y el traspaso normal.");

                holder = new ProbeActor(
                    "--actor-candado", "titular-literal", projectPath, signals, holderTag);
                detail.Add("titular adquiere: " + WaitForSignal(signals, holderTag, holderTag + "-held"));

                baselineIntruder = new ProbeActor(
                    "--actor-candado", "intruso", projectPath, signals, baselineIntruderTag);
                var baselineResult = WaitForSignal(signals, baselineIntruderTag, baselineIntruderTag + "-result");
                detail.Add("tercero con el titular activo: " + baselineResult);
                basicLockRejected = string.Equals(baselineResult, "locked", StringComparison.Ordinal);

                if (string.Equals(baselineResult, "ok", StringComparison.Ordinal))
                {
                    ProbeSignals.Signal(signals, baselineIntruderTag + "-release");
                    WaitForSignal(signals, baselineIntruderTag, baselineIntruderTag + "-released");
                }

                ProbeSignals.Signal(signals, holderTag + "-release");
                detail.Add(
                    "titular ejecuta Dispose: "
                    + WaitForSignal(signals, holderTag, holderTag + "-released"));

                contender = new ProbeActor(
                    "--actor-candado", "retador", projectPath, signals, contenderTag);
                var contenderResult = WaitForSignal(signals, contenderTag, contenderTag + "-result");
                detail.Add("retador tras el traspaso: " + contenderResult);

                if (!string.Equals(contenderResult, "ok", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"El retador no adquirió el candado tras el Dispose literal ({contenderResult}).");
                }

                finalIntruder = new ProbeActor(
                    "--actor-candado", "intruso", projectPath, signals, finalIntruderTag);
                var finalResult = WaitForSignal(signals, finalIntruderTag, finalIntruderTag + "-result");
                detail.Add("tercero con el retador vivo: " + finalResult);
                raceReproduced = string.Equals(finalResult, "ok", StringComparison.Ordinal);

                if (raceReproduced)
                {
                    ProbeSignals.Signal(signals, finalIntruderTag + "-release");
                    WaitForSignal(signals, finalIntruderTag, finalIntruderTag + "-released");
                }

                ProbeSignals.Signal(signals, contenderTag + "-release");
                detail.Add(
                    "liberación del retador: "
                    + WaitForSignal(signals, contenderTag, contenderTag + "-released"));

                instrumented &= CheckExit(holder, holderTag, detail);
                instrumented &= CheckExit(baselineIntruder, baselineIntruderTag, detail);
                instrumented &= CheckExit(contender, contenderTag, detail);
                instrumented &= CheckExit(finalIntruder, finalIntruderTag, detail);
            }
            catch (Exception ex)
            {
                instrumented = false;
                detail.Add("ERROR: " + ex.GetType().Name + ": " + FirstLine(ex.Message));
            }
            finally
            {
                ProbeSignals.TrySignal(signals, finalIntruderTag + "-release");
                ProbeSignals.TrySignal(signals, baselineIntruderTag + "-release");
                ProbeSignals.TrySignal(signals, contenderTag + "-release");
                ProbeSignals.TrySignal(signals, holderTag + "-release");
                finalIntruder?.Dispose();
                contender?.Dispose();
                baselineIntruder?.Dispose();
                holder?.Dispose();
                TryDelete(lockPath);
            }

            PrintDetail(detail);
            if (!instrumented)
            {
                Console.WriteLine("   RESULTADO: INSTRUMENTACIÓN INCOMPLETA");
            }
            else
            {
                Console.WriteLine(
                    basicLockRejected
                        ? "   Bloqueo básico con el titular activo: RECHAZADO (esperado)."
                        : "   Bloqueo básico con el titular activo: NO RECHAZADO (hallazgo).");
                Console.WriteLine(
                    raceReproduced
                        ? "   RESULTADO: SOLAPAMIENTO INESPERADO CON DISPOSE LITERAL"
                        : "   RESULTADO: TRASPASO NORMAL, SIN SOLAPAMIENTO OBSERVABLE");
            }

            return new SceneResult(instrumented, raceReproduced && basicLockRejected, basicLockRejected, string.Join(" | ", detail));
        }

        private static string WaitForSignal(string directory, string tag, string expected)
        {
            var names = new[] { expected, tag + "-fatal" };
            var (name, payload) = ProbeSignals.WaitAny(directory, names, HandshakeTimeoutMilliseconds);
            if (string.Equals(name, tag + "-fatal", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"El actor '{tag}' reportó un error fatal: {payload}");
            }

            return payload;
        }

        private static bool CheckExit(ProbeActor actor, string tag, List<string> detail)
        {
            try
            {
                var exitCode = actor.WaitExit(ActorExitTimeoutMilliseconds);
                var stderr = actor.StdErr;
                detail.Add(
                    $"{tag} salida={exitCode}"
                    + (string.IsNullOrEmpty(stderr) ? string.Empty : $" stderr={FirstLine(stderr)}"));
                return exitCode == 0;
            }
            catch (Exception ex)
            {
                detail.Add($"{tag}: {ex.GetType().Name}: {FirstLine(ex.Message)}");
                return false;
            }
        }

        private static void PrintDetail(List<string> detail)
        {
            foreach (var line in detail)
            {
                Console.WriteLine("   " + line);
            }
        }

        private static string CopyFixture(string fixturePath, string directory, string name)
        {
            var destination = Path.Combine(directory, name);
            File.Copy(fixturePath, destination, overwrite: true);
            return destination;
        }

        private static IReadOnlyList<string> ListSidecars(string path)
        {
            var suffixes = new[] { "-wal", "-shm", "-journal", ".lock" };
            return suffixes
                .Select(suffix => path + suffix)
                .Where(File.Exists)
                .ToList();
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Solo limpieza.
            }
        }

        private static string FirstLine(string text)
            => text.Split('\n')[0].Trim();

        private static bool HasFlag(string[] args, string name)
            => args.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));

        private static string? GetOption(string[] args, string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        private sealed record SceneResult(
            bool Instrumented,
            bool RaceReproduced,
            bool BasicLockRejected,
            string Detail);
    }
}
