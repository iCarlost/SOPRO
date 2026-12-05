using System.Data;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SOPRO.Application.Models;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Sonda de duplicación con la fuente realmente abierta (sesión de proyecto y
    /// conexión SQLite activa) en este proceso o en otro. Comprueba si
    /// <see cref="ProjectDuplicationService"/> puede tomar su instantánea
    /// exclusiva mientras SQLite mantiene la base abierta, si la copia publicada
    /// es verificable y si el fixture original queda intacto.
    ///
    /// El fixture se copia únicamente a un workspace temporal de la sonda; nunca
    /// se abre ni se escribe el archivo versionado de <c>SOPRO.Tests/TestData</c>.
    /// El resultado es por sistema operativo: Windows y Unix no comparten la
    /// semántica de sharing/locking del sistema de archivos.
    /// </summary>
    public static class OpenSourceDuplicationProbe
    {
        private const int HandshakeTimeoutMilliseconds = 30_000;
        private const int ActorExitTimeoutMilliseconds = 30_000;
        private const string ExclusiveSnapshotRejectionMarker = "No se pudo bloquear exclusivamente";

        public static int RunParent(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            var keepWorkspace = HasFlag(args, "--conservar-workspace");
            var workspace = new ProbeWorkspace(GetOption(args, "--workspace"));
            var fixturePath = GetOption(args, "--origen") ?? PocProjectController.FindDefaultFixturePath();

            try
            {
                Console.WriteLine("== Sonda de duplicación con la fuente abierta ==");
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
                Console.WriteLine(
                    "Hipótesis a contrastar: la instantánea de la duplicación usa handles "
                    + "FileShare.None; en Windows una conexión SQLite activa debería impedirla, "
                    + "mientras que en Unix el sharing de .NET podría no coordinar con los locks "
                    + "de SQLite y permitir copiar la fuente en caliente.");

                var fixtureHashBefore = PocProjectController.HashFileSha256(fixturePath);
                var fixtureSidecarsBefore = ListSidecars(fixturePath);
                Console.WriteLine($"Fixture original: {fixturePath}");
                Console.WriteLine($"SHA-256 original (antes): {fixtureHashBefore}");
                if (fixtureSidecarsBefore.Count > 0)
                {
                    Console.WriteLine(
                        "[ERROR INSTRUMENTACIÓN] El fixture ya tiene sidecars ("
                        + string.Join(", ", fixtureSidecarsBefore)
                        + "); no se toma una copia base confiable. "
                        + "Restaure el fixture versionado antes de correr la sonda.");
                    return 3;
                }

                var originDirectory = workspace.PathFor("origen-duplicacion");
                Directory.CreateDirectory(originDirectory);
                var sourcePath = Path.Combine(originDirectory, "proyecto-fuente-abierta.soproproj");
                File.Copy(fixturePath, sourcePath, overwrite: true);
                Console.WriteLine($"Fuente temporal (solo copia): {sourcePath}");
                Console.WriteLine($"SHA-256 fuente temporal al copiarla: {PocProjectController.HashFileSha256(sourcePath)}");

                Console.WriteLine();
                var sceneA = RunSceneA(workspace, sourcePath);
                Console.WriteLine();
                var sceneB = RunSceneB(workspace, sourcePath);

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

                if (!sceneA.Instrumented || !sceneB.Instrumented || !fixtureIntact)
                {
                    Console.WriteLine(
                        "[ERROR] La instrumentación no produjo un resultado concluyente; "
                        + "no se interpreta como bloqueo ni como permiso de duplicación.");
                    return 3;
                }

                var rechazoCoherente = !sceneA.Allowed && !sceneB.Allowed;
                if (rechazoCoherente)
                {
                    Console.WriteLine(
                        "[RECHAZADA EN ESTE OS] La duplicación fue rechazada en ambas escenas "
                        + "mientras la fuente estaba abierta. Bajo el diseño vigente de #282 el "
                        + "rechazo viene del candado del origen; es el resultado observado en esta "
                        + "plataforma; no valida Unix/macOS y el núcleo no se modificó desde esta sonda.");
                    return 0;
                }

                Console.WriteLine(
                    "[HALLAZGO CONTRA EL DISEÑO VIGENTE (#282)] La duplicación se publicó (o "
                    + "avanzó a otra validación) con la fuente abierta en otra sesión. Bajo el "
                    + "diseño vigente el candado del origen debería frenarla: reportar al núcleo. "
                    + "Esta sonda es histórica del diseño anterior; la verificación canónica del "
                    + "diseño nuevo es --probar-candado-actual.");
                var invalidDestination = sceneA.DestinationInvalid || sceneB.DestinationInvalid;
                if (invalidDestination)
                {
                    Console.WriteLine(
                        "[ALERTA ADICIONAL] Al menos una copia en caliente no pasó la "
                        + "verificación de integridad; revise el detalle de la escena.");
                }

                return 2;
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

            var start = Array.FindIndex(
                args,
                a => a.Equals("--actor-duplicacion", StringComparison.OrdinalIgnoreCase));
            if (start < 0 || args.Length < start + 5)
            {
                Console.Error.WriteLine(
                    "Uso interno: --actor-duplicacion <rol> <origen> <workspace-o-senales> <senales-o-etiqueta> [etiqueta]");
                return 3;
            }

            var role = args[start + 1];

            try
            {
                return role switch
                {
                    "dueno" => RunOwner(
                        args[start + 2],
                        args[start + 3],
                        args[start + 4]),
                    "duplicador" => RunDuplicator(
                        args[start + 2],
                        args[start + 3],
                        args[start + 4],
                        args[start + 5]),
                    _ => throw new ArgumentException($"Rol de actor desconocido: {role}")
                };
            }
            catch (Exception ex)
            {
                var signalsDirectory = role == "dueno" ? args[start + 3] : args[start + 4];
                var tag = role == "dueno" ? args[start + 4] : args[start + 5];
                ProbeSignals.TrySignal(
                    signalsDirectory,
                    tag + "-fatal",
                    $"{ex.GetType().Name}: {FirstLine(ex.Message)}");
                Console.Error.WriteLine(ex);
                return 5;
            }
        }

        private static int RunOwner(string sourcePath, string signalsDirectory, string tag)
        {
            var workspaceService = new ProjectWorkspaceService(
                Path.Combine(Path.GetDirectoryName(signalsDirectory)!, "ws-dueno", "sopro"),
                Path.Combine(Path.GetDirectoryName(signalsDirectory)!, "ws-dueno", "datos"));
            var lifecycle = new ProjectLifecycleService(
                workspaceService,
                new ProjectDbContextFactory(),
                productVersion: PocProjectController.ProductVersion);

            ProjectSession? session = null;
            IDbContextTransaction? transaction = null;

            try
            {
                session = lifecycle.OpenProject(sourcePath);
                session.Context.Database.OpenConnection();
                transaction = session.Context.Database.BeginTransaction();
                session.Context.Database.ExecuteSqlRaw(
                    "UPDATE Proyectos SET Descripcion = Descripcion || ''");

                ProbeSignals.Signal(
                    signalsDirectory,
                    tag + "-abierto",
                    $"pid={Environment.ProcessId}; lock={File.Exists(sourcePath + ".lock")}");
                ProbeSignals.Wait(signalsDirectory, tag + "-cerrar", HandshakeTimeoutMilliseconds);

                transaction.Rollback();
                transaction.Dispose();
                transaction = null;
                lifecycle.CloseProjectSession(session);
                session = null;

                ProbeSignals.Signal(signalsDirectory, tag + "-cerrado", "cerrado");
                return 0;
            }
            finally
            {
                transaction?.Dispose();
                session?.Dispose();
            }
        }

        private static int RunDuplicator(
            string sourcePath,
            string workspaceRoot,
            string signalsDirectory,
            string tag)
        {
            var workspaceService = new ProjectWorkspaceService(
                Path.Combine(workspaceRoot, "sopro"),
                Path.Combine(workspaceRoot, "datos"));
            var duplicationService = new ProjectDuplicationService(workspaceService);

            string payload;
            var snapshotPrepared = false;
            try
            {
                using var draft = duplicationService.PrepareDuplicate(sourcePath);
                snapshotPrepared = true;
                draft.Proyecto.Nombre = "Copia-Sonda-B-" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture);
                var destination = draft.Publish(draft.Proyecto);
                payload = "publicada\n" + destination;
            }
            catch (Exception ex) when (!snapshotPrepared && ex is InvalidOperationException or WorkspaceLockedException)
            {
                // InvalidOperationException: diseño anterior (instantánea exclusiva).
                // WorkspaceLockedException: diseño vigente de #282 (candado del origen).
                // Ambos son rechazos legítimos de la duplicación antes de copiar.
                payload = "rechazada\n" + ex.GetType().Name + "\n" + FirstLine(ex.Message);
            }
            catch (Exception ex)
            {
                payload = "error\n" + ex.GetType().Name + "\n" + FirstLine(ex.Message);
            }
            ProbeSignals.Signal(signalsDirectory, tag + "-result", payload);
            return 0;
        }

        private static SceneResult RunSceneA(ProbeWorkspace workspace, string sourcePath)
        {
            var signals = workspace.PathFor("senales-a");
            Directory.CreateDirectory(signals);
            const string tag = "dueno";

            ProbeActor? owner = null;
            var detail = new List<string>();
            var instrumented = true;
            var destinationInvalid = false;
            DuplicationOutcome? outcome = null;

            try
            {
                Console.WriteLine("-- Escena A: fuente abierta en OTRO proceso --");
                var hashBefore = PocProjectController.HashFileSha256(sourcePath);

                owner = new ProbeActor("--actor-duplicacion", "dueno", sourcePath, signals, tag);
                detail.Add("titular abre sesión: " + WaitForSignal(signals, tag, tag + "-abierto"));
                detail.Add($".lock presente: {File.Exists(sourcePath + ".lock")}");
                detail.Add($"sidecars con la fuente abierta: {FormatSidecars(sourcePath)}");

                outcome = DuplicateInThisProcess(workspace, sourcePath, "ws-a", "Copia-Sonda-A");
                destinationInvalid = outcome.Published && !outcome.DestinationVerified;
                if (!outcome.Published && !outcome.SnapshotBlocked && !outcome.AdvancedPastSnapshot)
                {
                    instrumented = false;
                }

                detail.Add(DescribeOutcome(outcome));

                ProbeSignals.Signal(signals, tag + "-cerrar");
                detail.Add("titular cierra: " + WaitForSignal(signals, tag, tag + "-cerrado"));
                instrumented &= CheckExit(owner, tag, detail);

                var hashAfter = PocProjectController.HashFileSha256(sourcePath);
                detail.Add(
                    string.Equals(hashBefore, hashAfter, StringComparison.OrdinalIgnoreCase)
                        ? "hash de la fuente temporal sin cambios tras la escena"
                        : $"hash de la fuente temporal CAMBIÓ ({hashBefore[..12]}… -> {hashAfter[..12]}…); "
                          + "es la copia de trabajo, no el fixture: SQLite puede checkpointar el WAL al cerrar");
            }
            catch (Exception ex)
            {
                instrumented = false;
                detail.Add("ERROR: " + ex.GetType().Name + ": " + FirstLine(ex.Message));
            }
            finally
            {
                ProbeSignals.TrySignal(signals, tag + "-cerrar");
                owner?.Dispose();
            }

            PrintDetail(detail);
            var publishedA = outcome is not null && outcome.Published;
            PrintSceneResult(instrumented, outcome?.FailureType, publishedA, "A");
            return new SceneResult(instrumented, publishedA, destinationInvalid, string.Join(" | ", detail));
        }

        private static SceneResult RunSceneB(ProbeWorkspace workspace, string sourcePath)
        {
            var signals = workspace.PathFor("senales-b");
            Directory.CreateDirectory(signals);
            const string tag = "duplicador";

            var ownerWorkspace = new ProjectWorkspaceService(
                workspace.PathFor("ws-b-dueno", "sopro"),
                workspace.PathFor("ws-b-dueno", "datos"));
            var lifecycle = new ProjectLifecycleService(
                ownerWorkspace,
                new ProjectDbContextFactory(),
                productVersion: PocProjectController.ProductVersion);

            ProjectSession? session = null;
            IDbContextTransaction? transaction = null;
            ProbeActor? duplicator = null;
            var detail = new List<string>();
            var instrumented = true;
            var destinationInvalid = false;
            var failureTypeB = string.Empty;
            var snapshotBlockedB = false;
            var publishedB = false;

            try
            {
                Console.WriteLine("-- Escena B: fuente abierta en ESTE proceso; copia en otro proceso --");
                var hashBefore = PocProjectController.HashFileSha256(sourcePath);

                session = lifecycle.OpenProject(sourcePath);
                session.Context.Database.OpenConnection();
                transaction = session.Context.Database.BeginTransaction();
                session.Context.Database.ExecuteSqlRaw(
                    "UPDATE Proyectos SET Descripcion = Descripcion || ''");

                detail.Add($".lock presente: {File.Exists(sourcePath + ".lock")}");
                detail.Add($"sidecars con la fuente abierta: {FormatSidecars(sourcePath)}");

                duplicator = new ProbeActor(
                    "--actor-duplicacion",
                    "duplicador",
                    sourcePath,
                    workspace.PathFor("ws-b-hijo"),
                    signals,
                    tag);

                var payload = WaitForSignal(signals, tag, tag + "-result");
                var parsed = ParseDuplicationResult(payload);
                detail.Add(parsed.Description);

                if (string.Equals(parsed.Kind, "publicada", StringComparison.Ordinal))
                {
                    publishedB = true;
                    if (!string.IsNullOrWhiteSpace(parsed.Value))
                    {
                        var check = VerifyDestination(parsed.Value);
                        destinationInvalid = !check.Ok;
                        detail.Add(
                            $"destino: quick_check={check.QuickCheck}, proyectos={check.ProjectCount}, "
                            + $"nombre=\"{check.ProjectName}\"");
                    }
                    else
                    {
                        destinationInvalid = true;
                        detail.Add("destino: la publicación no informó ruta.");
                    }
                }
                else if (string.Equals(parsed.Kind, "rechazada", StringComparison.Ordinal))
                {
                    // Clasificación por diseño: WorkspaceLockedException = candado del
                    // origen del diseño vigente #282 (rechazo correcto); la marca de
                    // instantánea exclusiva corresponde al diseño anterior.
                    var snapshotBlocked = parsed.Message.Contains(
                        ExclusiveSnapshotRejectionMarker,
                        StringComparison.OrdinalIgnoreCase);
                    var candadoOrigen = string.Equals(
                        parsed.Value,
                        nameof(WorkspaceLockedException),
                        StringComparison.Ordinal);
                    failureTypeB = parsed.Value;
                    snapshotBlockedB = snapshotBlocked;
                    publishedB = false;
                    if (candadoOrigen)
                    {
                        detail.Add(
                            "duplicación frenada por el candado del origen ANTES de copiar "
                            + "(diseño vigente #282).");
                    }
                    else if (snapshotBlocked)
                    {
                        detail.Add("la instantánea exclusiva frenó la copia (diseño anterior).");
                    }
                    else
                    {
                        detail.Add(
                            "la instantánea exclusiva NO frenó la copia; el rechazo posterior "
                            + "provino de otra validación.");
                    }
                }
                else
                {
                    instrumented = false;
                }

                instrumented &= CheckExit(duplicator, tag, detail);
            }
            catch (Exception ex)
            {
                instrumented = false;
                detail.Add("ERROR: " + ex.GetType().Name + ": " + FirstLine(ex.Message));
            }
            finally
            {
                try
                {
                    transaction?.Rollback();
                }
                catch
                {
                    // La transacción es de una copia temporal; la limpieza no debe ocultar el resultado.
                }

                transaction?.Dispose();
                session?.Dispose();
                duplicator?.Dispose();
            }

            PrintDetail(detail);
            var permitidaB = publishedB;
            PrintSceneResult(instrumented, failureTypeB, publishedB, "B");
            return new SceneResult(instrumented, permitidaB, destinationInvalid, string.Join(" | ", detail));
        }

        private static DuplicationOutcome DuplicateInThisProcess(
            ProbeWorkspace workspace,
            string sourcePath,
            string workspaceFolder,
            string copyName)
        {
            var workspaceService = new ProjectWorkspaceService(
                workspace.PathFor(workspaceFolder, "sopro"),
                workspace.PathFor(workspaceFolder, "datos"));
            var duplicationService = new ProjectDuplicationService(workspaceService);
            var snapshotPrepared = false;

            try
            {
                using var draft = duplicationService.PrepareDuplicate(sourcePath);
                snapshotPrepared = true;
                draft.Proyecto.Nombre = copyName;
                var destination = draft.Publish(draft.Proyecto);
                var check = VerifyDestination(destination);
                return new DuplicationOutcome(
                    Published: true,
                    DestinationPath: destination,
                    DestinationVerified: check.Ok,
                    FailureType: null,
                    FailureMessage: null,
                    Check: check,
                    SnapshotBlocked: false,
                    AdvancedPastSnapshot: false);
            }
            catch (Exception ex) when (!snapshotPrepared && ex is InvalidOperationException or WorkspaceLockedException)
            {
                // Ambos tipos son rechazos legítimos antes de copiar: la
                // InvalidOperationException corresponde al diseño anterior
                // (instantánea exclusiva) y la WorkspaceLockedException al diseño
                // vigente de #282 (candado del origen). En ambos casos la copia
                // quedó bloqueada antes de avanzar.
                var snapshotBlocked = (ex is InvalidOperationException && ex.Message.Contains(
                        ExclusiveSnapshotRejectionMarker,
                        StringComparison.OrdinalIgnoreCase))
                    || ex is WorkspaceLockedException;
                return new DuplicationOutcome(
                    Published: false,
                    DestinationPath: null,
                    DestinationVerified: false,
                    FailureType: ex.GetType().Name,
                    FailureMessage: FirstLine(ex.Message),
                    Check: null,
                    SnapshotBlocked: snapshotBlocked,
                    AdvancedPastSnapshot: !snapshotBlocked);
            }
            catch (Exception ex)
            {
                return new DuplicationOutcome(
                    Published: false,
                    DestinationPath: null,
                    DestinationVerified: false,
                    FailureType: "INESPERADO:" + ex.GetType().Name,
                    FailureMessage: FirstLine(ex.Message),
                    Check: null,
                    SnapshotBlocked: false,
                    AdvancedPastSnapshot: false);
            }
        }

        private static DestinationCheck VerifyDestination(string path)
        {
            try
            {
                using var context = new ProjectDbContextFactory().Create(path);
                var connection = context.Database.GetDbConnection();
                var wasOpen = connection.State == ConnectionState.Open;
                if (!wasOpen)
                {
                    connection.Open();
                }

                try
                {
                    using var quickCheckCommand = connection.CreateCommand();
                    quickCheckCommand.CommandText = "PRAGMA quick_check;";
                    var quickCheck = Convert.ToString(
                        quickCheckCommand.ExecuteScalar(),
                        CultureInfo.InvariantCulture) ?? "(sin resultado)";

                    using var countCommand = connection.CreateCommand();
                    countCommand.CommandText = "SELECT COUNT(*) FROM Proyectos;";
                    var projectCount = Convert.ToInt32(
                        countCommand.ExecuteScalar(),
                        CultureInfo.InvariantCulture);

                    var projectName = string.Empty;
                    if (projectCount > 0)
                    {
                        using var nameCommand = connection.CreateCommand();
                        nameCommand.CommandText = "SELECT Nombre FROM Proyectos LIMIT 1;";
                        projectName = Convert.ToString(
                            nameCommand.ExecuteScalar(),
                            CultureInfo.InvariantCulture) ?? string.Empty;
                    }

                    return new DestinationCheck(
                        string.Equals(quickCheck, "ok", StringComparison.OrdinalIgnoreCase),
                        quickCheck,
                        projectCount,
                        projectName);
                }
                finally
                {
                    if (!wasOpen)
                    {
                        connection.Close();
                    }
                }
            }
            catch (Exception ex)
            {
                return new DestinationCheck(
                    false,
                    "ERROR: " + ex.GetType().Name + ": " + FirstLine(ex.Message),
                    0,
                    string.Empty);
            }
        }

        private static ParsedDuplicationResult ParseDuplicationResult(string payload)
        {
            var lines = payload.Split('\n');
            var kind = lines[0].Trim();
            var value = lines.Length > 1 ? lines[1].Trim() : string.Empty;
            var message = lines.Length > 2 ? lines[2].Trim() : string.Empty;

            var description = kind switch
            {
                "publicada" => "duplicación PUBLICADA en " + value,
                "rechazada" => $"duplicación RECHAZADA: {value}: {message}",
                "error" => $"duplicación con ERROR: {value}: {message}",
                _ => "resultado no reconocido: " + payload
            };

            return new ParsedDuplicationResult(kind, value, message, description);
        }

        private static string DescribeOutcome(DuplicationOutcome outcome)
        {
            if (outcome.Published)
            {
                var check = outcome.Check!;
                return "duplicación PUBLICADA en " + outcome.DestinationPath
                    + $"; quick_check={check.QuickCheck}, proyectos={check.ProjectCount}, "
                    + $"nombre=\"{check.ProjectName}\"";
            }

            if (string.Equals(outcome.FailureType, nameof(WorkspaceLockedException), StringComparison.Ordinal))
            {
                return $"duplicación RECHAZADA por el candado del origen (diseño vigente #282): "
                    + $"{outcome.FailureMessage}";
            }

            if (outcome.SnapshotBlocked)
            {
                return $"duplicación RECHAZADA por la instantánea exclusiva: "
                    + $"{outcome.FailureType}: {outcome.FailureMessage}";
            }

            if (outcome.AdvancedPastSnapshot)
            {
                return "duplicación AVANZÓ PASANDO la instantánea exclusiva y falló después: "
                    + $"{outcome.FailureType}: {outcome.FailureMessage}";
            }

            return $"duplicación con ERROR INESPERADO: {outcome.FailureType}: {outcome.FailureMessage}";
        }

        private static void PrintSceneResult(bool instrumented, string failureType, bool published, string scene)
        {
            if (!instrumented)
            {
                Console.WriteLine($"   RESULTADO ESCENA {scene}: INSTRUMENTACIÓN INCOMPLETA");
            }
            else if (published)
            {
                // La sonda es histórica (diseño anterior). Bajo el diseño vigente de
                // #282 una publicación con la fuente abierta NO debe ocurrir: se
                // reporta como hallazgo para el núcleo, sin convertir esta sonda en
                // la validación del diseño nuevo (para eso está --probar-candado-actual).
                Console.WriteLine(
                    $"   RESULTADO ESCENA {scene}: PUBLICACIÓN CON FUENTE ABIERTA — HALLAZGO CONTRA EL "
                    + "DISEÑO VIGENTE (#282), escalar al núcleo.");
            }
            else if (string.Equals(failureType, nameof(WorkspaceLockedException), StringComparison.Ordinal))
            {
                Console.WriteLine(
                    $"   RESULTADO ESCENA {scene}: DUPLICACIÓN RECHAZADA POR EL CANDADO DEL ORIGEN "
                    + "(diseño vigente #282) — coherente.");
            }
            else
            {
                Console.WriteLine(
                    $"   RESULTADO ESCENA {scene}: DUPLICACIÓN RECHAZADA con la fuente abierta "
                    + $"({failureType}, diseño anterior) — coherente para ese diseño.");
            }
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

        private static string FormatSidecars(string path)
        {
            var sidecars = ListSidecars(path)
                .Select(sidecar => Path.GetFileName(sidecar))
                .ToList();
            return sidecars.Count == 0 ? "ninguno" : string.Join(", ", sidecars);
        }

        private static IReadOnlyList<string> ListSidecars(string path)
        {
            var suffixes = new[] { "-wal", "-shm", "-journal", ".lock" };
            return suffixes
                .Select(suffix => path + suffix)
                .Where(File.Exists)
                .ToList();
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
            bool Allowed,
            bool DestinationInvalid,
            string Detail);

        private sealed record DestinationCheck(
            bool Ok,
            string QuickCheck,
            int ProjectCount,
            string ProjectName);

        private sealed record DuplicationOutcome(
            bool Published,
            string? DestinationPath,
            bool DestinationVerified,
            string? FailureType,
            string? FailureMessage,
            DestinationCheck? Check,
            bool SnapshotBlocked,
            bool AdvancedPastSnapshot);

        private sealed record ParsedDuplicationResult(
            string Kind,
            string Value,
            string Message,
            string Description);
    }
}
