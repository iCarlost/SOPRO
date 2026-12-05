using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Arranque de subprocesos de las sondas diagnósticas. Usa el mismo
    /// ejecutable de la PoC; si se inició con el host <c>dotnet</c>, antepone el
    /// ensamblado de entrada para que los argumentos lleguen al programa.
    /// </summary>
    internal static class ProbeProcess
    {
        public static Process Start(params string[] arguments)
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                throw new InvalidOperationException(
                    "No se pudo localizar el ejecutable de la PoC para iniciar un actor de la sonda.");
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var entryAssembly = Assembly.GetEntryAssembly()?.Location;
                if (string.IsNullOrWhiteSpace(entryAssembly))
                {
                    throw new InvalidOperationException(
                        "El host es 'dotnet' pero no se pudo resolver el ensamblado de entrada de la PoC.");
                }

                startInfo.ArgumentList.Add(entryAssembly);
            }

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            return Process.Start(startInfo)
                ?? throw new InvalidOperationException("El actor de la sonda no se pudo iniciar.");
        }
    }

    /// <summary>
    /// Actor (proceso separado) con lectura asíncrona de salida para que un
    /// mensaje de error largo nunca bloquee al orquestador. Al liberarlo se
    /// elimina el árbol de procesos si todavía está vivo.
    /// </summary>
    internal sealed class ProbeActor : IDisposable
    {
        private readonly Process _process;
        private readonly Task<string> _stdout;
        private readonly Task<string> _stderr;

        public ProbeActor(params string[] arguments)
        {
            _process = ProbeProcess.Start(arguments);
            _stdout = _process.StandardOutput.ReadToEndAsync();
            _stderr = _process.StandardError.ReadToEndAsync();
        }

        public int Id => _process.Id;

        public string StdOut => _stdout.IsCompletedSuccessfully ? _stdout.Result.Trim() : string.Empty;

        public string StdErr => _stderr.IsCompletedSuccessfully ? _stderr.Result.Trim() : string.Empty;

        public int WaitExit(int timeoutMilliseconds)
        {
            if (!_process.WaitForExit(timeoutMilliseconds))
            {
                throw new TimeoutException(
                    $"El actor {_process.Id} no terminó en {timeoutMilliseconds} ms.");
            }

            try
            {
                Task.WaitAll(new Task[] { _stdout, _stderr }, 5_000);
            }
            catch (AggregateException)
            {
                // La salida es diagnóstica: no debe ocultar el código de salida.
            }

            return _process.ExitCode;
        }

        public void Kill()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Best-effort: la limpieza no debe reemplazar el resultado de la sonda.
            }
        }

        public void Dispose()
        {
            Kill();
            _process.Dispose();
        }
    }

    /// <summary>
    /// Detecta el interruptor que desactiva el bloqueo de archivos emulado en
    /// Unix. Si está activo, <c>FileShare.None</c> deja de coordinar incluso entre
    /// procesos .NET y la corrida no es representativa del comportamiento normal.
    /// </summary>
    internal static class ProbeRuntime
    {
        public static bool IsFileLockingDisabled()
        {
            if (AppContext.TryGetSwitch("System.IO.DisableFileLocking", out var disabled) && disabled)
            {
                return true;
            }

            var value = Environment.GetEnvironmentVariable("DOTNET_SYSTEM_IO_DISABLEFILELOCKING");
            return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Handshake entre procesos por archivos de señal. Se escribe a un temporal
    /// y se renombra para que el receptor nunca lea un contenido parcial.
    /// </summary>
    internal static class ProbeSignals
    {
        public static void Signal(string directory, string name, string payload = "ok")
        {
            Directory.CreateDirectory(directory);
            var target = Path.Combine(directory, name);
            var temporary = target + ".tmp-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temporary, payload, Encoding.UTF8);
            File.Move(temporary, target, overwrite: true);
        }

        public static (string Name, string Payload) WaitAny(
            string directory,
            IReadOnlyList<string> names,
            int timeoutMilliseconds)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.ElapsedMilliseconds < timeoutMilliseconds)
            {
                foreach (var name in names)
                {
                    var path = Path.Combine(directory, name);
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    try
                    {
                        return (name, File.ReadAllText(path).Trim());
                    }
                    catch (IOException)
                    {
                        // El renombrado atómico evita contenido parcial; si el
                        // archivo cambia justo ahora, se reintenta en el ciclo.
                    }
                }

                Thread.Sleep(20);
            }

            throw new TimeoutException(
                $"Sin señal de la sonda ({string.Join(", ", names)}) en {timeoutMilliseconds} ms. "
                + $"Carpeta de señales: {directory}");
        }

        public static string Wait(string directory, string name, int timeoutMilliseconds)
            => WaitAny(directory, new[] { name }, timeoutMilliseconds).Payload;

        public static void TrySignal(string directory, string name, string payload = "ok")
        {
            try
            {
                Signal(directory, name, payload);
            }
            catch
            {
                // Solo se usa en rutas de limpieza.
            }
        }
    }

    /// <summary>
    /// Carpeta de trabajo de una corrida. Sin <c>--workspace</c> crea una carpeta
    /// propia bajo el temporal del sistema y la elimina al terminar. Con una ruta
    /// explícita crea una subcarpeta única y NO borra nada del usuario.
    /// </summary>
    internal sealed class ProbeWorkspace
    {
        private readonly bool _requestedRoot;

        public ProbeWorkspace(string? requestedRoot)
        {
            _requestedRoot = !string.IsNullOrWhiteSpace(requestedRoot);
            var runId = $"{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..8]}";

            if (_requestedRoot)
            {
                Root = Path.Combine(Path.GetFullPath(requestedRoot!), "sonda-" + runId);
            }
            else
            {
                Root = Path.Combine(Path.GetTempPath(), "SOPRO-PoC-Diagnostico", runId);
            }

            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string PathFor(params string[] segments)
        {
            var parts = new string[segments.Length + 1];
            parts[0] = Root;
            Array.Copy(segments, 0, parts, 1, segments.Length);
            return Path.Combine(parts);
        }

        public void Cleanup(bool keep)
        {
            if (_requestedRoot)
            {
                Console.WriteLine(
                    $"Workspace indicado por el usuario (no se elimina): {Root}");
                return;
            }

            if (keep)
            {
                Console.WriteLine($"Workspace conservado (--conservar-workspace): {Root}");
                return;
            }

            try
            {
                Directory.Delete(Root, recursive: true);
                Console.WriteLine($"Workspace temporal eliminado: {Root}");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"[AVISO] No se pudo eliminar el workspace temporal {Root}: "
                    + $"{ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
