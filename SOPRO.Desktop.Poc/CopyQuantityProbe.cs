using Microsoft.EntityFrameworkCore;
using SOPRO.Core.Entities;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    /// <summary>
    /// Lectura de solo verificación: imprime la cantidad del primer concepto
    /// editable de una copia con la cultura invariante, para que scripts de
    /// automatización de la GUI (interacción real) comprueben lo que quedó en la
    /// base tras confirmar o cancelar una edición. No abre sesión ni toma
    /// candado; solo lee.
    /// </summary>
    public static class CopyQuantityProbe
    {
        public static int Run(string projectPath)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            if (string.IsNullOrWhiteSpace(projectPath) || !File.Exists(projectPath))
            {
                Console.WriteLine("ERROR: ruta de copia inexistente o vacía.");
                return 3;
            }

            try
            {
                using var context = new ProjectDbContextFactory().CreateReadOnly(projectPath);
                var proyecto = context.Proyectos.FirstOrDefault()
                    ?? throw new InvalidOperationException("La copia no contiene un proyecto válido.");
                var conceptos = context.ConceptosPresupuesto
                    .Where(c => c.ProyectoId == proyecto.Id
                        && !c.EsAgrupador
                        && c.MatrizId != null)
                    .OrderBy(c => c.Orden)
                    .ToList();

                foreach (var concepto in conceptos)
                {
                    Console.WriteLine(
                        $"FILA clave={concepto.Clave}; "
                        + $"cantidad={concepto.Cantidad.ToString(System.Globalization.CultureInfo.InvariantCulture)}; "
                        + $"unidad={concepto.Unidad}; "
                        + $"descripcion={concepto.Descripcion}");
                }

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
