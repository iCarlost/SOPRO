using SOPRO.Application.Contracts;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Sonda de bloqueo entre procesos: corre en un subproceso separado e intenta
    /// abrir el proyecto indicado con el ciclo de vida existente. Códigos de
    /// salida: 0 = apertura rechazada por el candado (esperado), 1 = la apertura
    /// NO fue rechazada (violación real entre procesos), 3 = error no esperado.
    /// El resultado válido se obtiene ejecutando la sonda en cada sistema
    /// operativo; no se extrapola entre plataformas.
    /// </summary>
    public static class LockProbe
    {
        public static int Run(string projectPath)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
            {
                Console.WriteLine("ERROR: ruta de proyecto inexistente o vacía.");
                return 3;
            }

            var lifecycle = new ProjectLifecycleService(
                new ProjectWorkspaceService(),
                new ProjectDbContextFactory(),
                productVersion: PocProjectController.ProductVersion);

            try
            {
                using var session = lifecycle.OpenProject(projectPath);
                Console.WriteLine("APERTURA-NO-RECHAZADA");
                return 1;
            }
            catch (WorkspaceLockedException ex)
            {
                Console.WriteLine("RECHAZADA: " + ex.Message.Split('\n')[0].Trim());
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR: {ex.GetType().Name}: {ex.Message.Split('\n')[0].Trim()}");
                return 3;
            }
        }
    }
}
