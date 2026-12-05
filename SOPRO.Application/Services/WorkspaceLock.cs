using System.IO;

namespace SOPRO.Application.Services
{
    /// <summary>
    /// Candado exclusivo de workspace (decisión N4): un archivo .lock junto a la
    /// base de datos, retenido con FileShare.None mientras la sesión está abierta.
    /// Impide que dos instancias (o dos ventanas) editen el mismo proyecto a la vez.
    ///
    /// El candado es el handle abierto, no la existencia del archivo. Al liberar
    /// se cierra el handle pero el .lock se conserva: borrarlo después de cerrar
    /// abriría una carrera liberar→borrar en Unix (otra instancia puede adquirir
    /// el candado entre ambos pasos y un tercero crear un archivo nuevo). Un .lock
    /// sobrante de una sesión abortada no bloquea la siguiente apertura. El
    /// archivo puede persistir incluso después de eliminar el proyecto: esa
    /// limpieza no se hace desde Dispose para no reintroducir la carrera.
    ///
    /// Alcance: solo coordina procesos de esta versión que usen también
    /// <see cref="WorkspaceLock"/> sobre archivos locales. No protege frente a
    /// procesos no cooperativos, sistemas de archivos remotos/sincronizados ni
    /// versiones anteriores que borren el .lock al liberarlo. En Unix no se admite
    /// la convivencia simultánea con esas versiones: su Dispose puede eliminar el
    /// archivo mientras esta versión lo retiene y romper la exclusión.
    /// </summary>
    public interface IWorkspaceLock : IDisposable
    {
        string LockFilePath { get; }
    }

    public sealed class WorkspaceLock : IWorkspaceLock
    {
        private readonly FileStream? _stream;
        private readonly string _lockFilePath;

        private WorkspaceLock(string lockFilePath, FileStream stream)
        {
            _lockFilePath = lockFilePath;
            _stream = stream;
        }

        public string LockFilePath => _lockFilePath;

        /// <summary>
        /// Abre (o reutiliza) el .lock del proyecto en modo exclusivo. El archivo
        /// se conserva al liberar; solo lo usa como handle de exclusión.
        /// </summary>
        /// <exception cref="WorkspaceLockedException">
        /// Otra sesión o instancia de esta versión retiene el candado.
        /// </exception>
        /// <exception cref="IOException">
        /// El directorio no existe o no admite la creación del .lock.
        /// </exception>
        /// <exception cref="UnauthorizedAccessException">
        /// El directorio del origen no es escribible (por ejemplo, un origen de
        /// solo lectura): no es posible crear el .lock junto al proyecto.
        /// </exception>
        public static IWorkspaceLock Acquire(string databasePath)
        {
            var lockPath = databasePath + ".lock";
            try
            {
                var stream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return new WorkspaceLock(lockPath, stream);
            }
            catch (IOException ex) when (ex is not DirectoryNotFoundException)
            {
                // Violación de uso compartido: otra sesión/instancia retiene el candado.
                throw new WorkspaceLockedException(lockPath);
            }
        }

        public void Dispose()
        {
            // Solo se libera el handle. El .lock permanece en disco a propósito:
            // borrarlo aquí reintroduce la carrera liberar→borrar entre procesos.
            _stream?.Dispose();
        }
    }

    /// <summary>
    /// El proyecto ya está abierto en una ventana o instancia de SOPRO.
    /// </summary>
    public sealed class WorkspaceLockedException : IOException
    {
        public WorkspaceLockedException(string lockFilePath)
            : base(
                "El proyecto ya está abierto en una ventana o instancia de SOPRO.\n"
                + $"Para continuar, ciérralo allí primero. (Archivo de bloqueo: {lockFilePath})")
        {
        }
    }
}