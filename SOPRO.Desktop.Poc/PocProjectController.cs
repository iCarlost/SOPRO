using System.Globalization;
using System.Security.Cryptography;
using SOPRO.Application.Contracts;
using SOPRO.Application.Models;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    public sealed class PocEditResult
    {
        public PocEditResult(bool isCommitted, string status, string message)
        {
            IsCommitted = isCommitted;
            Status = status;
            Message = message;
        }

        public bool IsCommitted { get; }
        public string Status { get; }
        public string Message { get; }
    }

    public sealed class PocSessionSnapshot
    {
        public PocSessionSnapshot(
            string copyPath,
            string projectName,
            string projectLocation,
            string projectStartDate,
            string projectIva,
            int rowCount,
            int editableRowCount,
            string schemaVersion)
        {
            CopyPath = copyPath;
            ProjectName = projectName;
            ProjectLocation = projectLocation;
            ProjectStartDate = projectStartDate;
            ProjectIva = projectIva;
            RowCount = rowCount;
            EditableRowCount = editableRowCount;
            SchemaVersion = schemaVersion;
        }

        public string CopyPath { get; }
        public string ProjectName { get; }
        public string ProjectLocation { get; }
        public string ProjectStartDate { get; }
        public string ProjectIva { get; }
        public int RowCount { get; }
        public int EditableRowCount { get; }
        public string SchemaVersion { get; }
    }

    /// <summary>
    /// Orquesta el ciclo de vida de la PoC con los servicios existentes de
    /// Application: duplicación (copia segura), ciclo de vida de proyecto
    /// (apertura con candado y migración) y comandos de escritura ADR-0001.
    /// La PoC no agrega persistencia propia ni guarda mediante el contexto de sesión.
    /// </summary>
    public sealed class PocProjectController
    {
        public const string ProductVersion = "1.25.0-poc";
        public const string FixtureTestDataFolder = "TestData";
        public const string FixtureFileName = "proyecto-sintetico-vial-demo.db";

        private readonly ProjectWorkspaceService _workspaceService;
        private readonly ProjectDuplicationService _duplicationService;
        private readonly ProjectLifecycleService _lifecycleService;
        private readonly IProjectDbContextFactory _dbContextFactory = new ProjectDbContextFactory();

        public PocProjectController() : this(new ProjectWorkspaceService())
        {
        }

        public PocProjectController(ProjectWorkspaceService workspaceService)
        {
            _workspaceService = workspaceService;
            _duplicationService = new ProjectDuplicationService(_workspaceService);
            _lifecycleService = new ProjectLifecycleService(
                _workspaceService,
                _dbContextFactory,
                productVersion: ProductVersion);
        }

        public ProjectSession? Session { get; private set; }
        public string? CopyPath { get; private set; }
        public string? SourcePath { get; private set; }
        public bool IsSessionOpen => Session is not null;

        public static string HashFileSha256(string filePath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            using var stream = File.OpenRead(filePath);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }

        public static string? TryFindDefaultFixturePath()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && directory is not null; i++)
            {
                var candidate = Path.Combine(
                    directory.FullName,
                    "SOPRO.Tests",
                    FixtureTestDataFolder,
                    FixtureFileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            return null;
        }

        public static string FindDefaultFixturePath()
            => TryFindDefaultFixturePath()
                ?? throw new FileNotFoundException(
                    $"No se encontró el proyecto sintético de prueba "
                    + $"({FixtureTestDataFolder}/{FixtureFileName}) "
                    + "a partir de " + AppContext.BaseDirectory);

        /// <summary>
        /// Protección del fixture predeterminado: si el origen elegido ES el
        /// fixture rastreado del repositorio, devuelve una copia temporal desde la
        /// cual duplicar (el diseño vigente toma el candado del origen y dejaría
        /// un .lock junto al archivo versionado). Los proyectos que el usuario
        /// elige NO se copian silenciosamente: se duplican en su lugar y el .lock
        /// de origen aparece junto a ellos, por diseño y documentado. La copia va en un
        /// DIRECTORIO ÚNICO por preparación (Guid) y nunca sobrescribe una ruta existente:
        /// evita colisiones entre instancias y el uso de rutas potencialmente ocupadas.
        /// </summary>
        public string PrepararOrigenTemporal(string sourcePath)
        {
            var rutaCompleta = Path.GetFullPath(sourcePath);
            var fixture = TryFindDefaultFixturePath();
            if (fixture is null
                || !string.Equals(rutaCompleta, fixture, StringComparison.OrdinalIgnoreCase))
            {
                return rutaCompleta;
            }

            var destinoDirectorio = Path.Combine(
                Path.GetTempPath(),
                "SOPRO-PoC",
                "origen-trabajo",
                Guid.NewGuid().ToString("N"));
            var destino = Path.Combine(destinoDirectorio, Path.GetFileName(rutaCompleta));
            Directory.CreateDirectory(destinoDirectorio);
            File.Copy(rutaCompleta, destino, overwrite: false);
            return destino;
        }

        public PocSessionSnapshot PrepareCopyAndOpen(string sourcePath, string copyName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
            ArgumentException.ThrowIfNullOrWhiteSpace(copyName);

            if (IsSessionOpen)
            {
                throw new InvalidOperationException(
                    "Ya hay una sesión abierta; ciérrala antes de preparar otra copia.");
            }

            using var draft = _duplicationService.PrepareDuplicate(sourcePath);
            draft.Proyecto.Nombre = copyName;
            var publishedPath = draft.Publish(draft.Proyecto);

            SourcePath = Path.GetFullPath(sourcePath);
            try
            {
                Session = _lifecycleService.OpenProject(publishedPath);
            }
            catch
            {
                // Si la apertura falla, la copia recién publicada sería un archivo
                // huérfano en el workspace: se elimina antes de propagar el error.
                // Si ni siquiera se puede eliminar, la ruta queda expuesta en
                // CopyPath para limpieza manual; no se oculta nada.
                CopyPath = publishedPath;
                try
                {
                    _workspaceService.DeleteProjectFile(publishedPath);
                    CopyPath = null;
                }
                catch
                {
                    // La ruta queda en CopyPath para limpieza manual; el error
                    // original de apertura es el que se propaga.
                }

                throw;
            }

            CopyPath = publishedPath;
            return LoadSnapshot();
        }

        /// <summary>
        /// Parseo de cantidad sin ambigüedad de cultura: se permiten separador
        /// decimal, signo y espacios de la cultura indicada (por omisión la
        /// actual), pero NUNCA separadores de grupo ni exponente. Con eso "1,5" y
        /// "1.5" no pueden reinterpretarse como magnitudes distintas en ninguna
        /// cultura: o parsea sin ambigüedad o falla cerrado sin escribir nada. La
        /// visualización canónica incluye separadores de grupo para valores
        /// grandes, así que esa edición inline se rechaza con mensaje en lugar de
        /// corromperse.
        /// </summary>
        public static bool TryParseCantidad(string? texto, out decimal cantidad, CultureInfo? cultura = null)
        {
            cantidad = 0m;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return false;
            }

            var formato = (cultura ?? CultureInfo.CurrentCulture).NumberFormat;

            const NumberStyles estilosSinGrupo = NumberStyles.AllowLeadingWhite
                | NumberStyles.AllowTrailingWhite
                | NumberStyles.AllowLeadingSign
                | NumberStyles.AllowDecimalPoint;

            var grupo = formato.NumberGroupSeparator;
            if (grupo.Length > 0 && texto.Contains(grupo, StringComparison.Ordinal))
            {
                return false;
            }

            return decimal.TryParse(texto, estilosSinGrupo, formato, out cantidad);
        }

        /// <summary>
        /// Validación de texto propuesto en la grilla de la PoC (descripción y
        /// unidad): rechaza vacío o solo espacios (fallo cerrado, no se guarda
        /// nada). Es una regla del prototipo para evitar limpiezas accidentales de
        /// la celda; la ruta de persistencia es la misma de siempre y el resto
        /// del comportamiento de cálculo no cambia.
        /// </summary>
        public static bool TextoPropuestoValido(string? texto)
            => !string.IsNullOrWhiteSpace(texto);

        public PocSessionSnapshot LoadSnapshot()
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            using var context = _dbContextFactory.CreateReadOnly(CopyPath!);
            var proyecto = context.Proyectos.FirstOrDefault()
                ?? throw new InvalidOperationException("La copia no contiene un proyecto válido.");
            var state = BudgetLoadService.BuildLoadState(context, proyecto);
            var editableRows = state.RowDisplays
                .Count(d => !d.Concepto.EsAgrupador && d.Concepto.MatrizId.HasValue);

            var motor = new MotorCalculoSopro(proyecto);
            return new PocSessionSnapshot(
                CopyPath!,
                proyecto.Nombre,
                proyecto.Ubicacion,
                proyecto.FechaInicio.ToString("dd/MM/yyyy", CultureInfo.CurrentCulture),
                motor.FormatPorcentaje(proyecto.PorcentajeIVA),
                state.RowDisplays.Count,
                editableRows,
                SOPRO.Application.Services.SchemaManager.VersionActual);
        }

        public IReadOnlyList<PocBudgetRow> LoadRows()
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            using var context = _dbContextFactory.CreateReadOnly(CopyPath!);
            var proyecto = context.Proyectos.FirstOrDefault()
                ?? throw new InvalidOperationException("La copia no contiene un proyecto válido.");
            var state = BudgetLoadService.BuildLoadState(context, proyecto);
            AplicarTotalesVisualesAgrupadores(state, new MotorCalculoSopro(proyecto));

            return state.RowDisplays
                .Select(d => new PocBudgetRow(d))
                .ToList();
        }

        /// <summary>
        /// Paridad visual con la versión estable: BudgetLoadService presenta el
        /// CostoDirectoTotal persistido de los agrupadores, mientras WinForms
        /// recalcula las sumas visibles al cargar con
        /// BudgetHierarchyService.CalculateAggregatorTotals sobre los importes
        /// visibles de los conceptos hoja (RecalcularTodosLosTotales con
        /// sincronizarEntidades: false). Aquí se replica ese cálculo de pantalla:
        /// usa el servicio canónico y la precisión del proyecto, solo modifica el
        /// diccionario de visualización del estado cargado y NUNCA toca entidades
        /// ni la base; los importes hoja son los mismos que muestra la grilla.
        /// </summary>
        private static void AplicarTotalesVisualesAgrupadores(BudgetGridLoadState state, MotorCalculoSopro motor)
        {
            var filas = new List<BudgetHierarchyRow>();
            for (var i = 0; i < state.RowDisplays.Count; i++)
            {
                var display = state.RowDisplays[i];
                var esConcepto = !display.Concepto.EsAgrupador;
                var tipoTexto = display.ValuesByInternalName.TryGetValue("Tipo", out var tipo)
                    ? tipo?.ToString() ?? string.Empty
                    : string.Empty;

                filas.Add(new BudgetHierarchyRow
                {
                    RowIndex = i,
                    Tipo = esConcepto ? "Concepto" : tipoTexto,
                    Importe = esConcepto ? ImporteVisibleDeConcepto(display) : 0m,
                    HasContent = true,
                    IsConcept = esConcepto
                });
            }

            var totales = BudgetHierarchyService.CalculateAggregatorTotals(filas);
            foreach (var par in totales)
            {
                state.RowDisplays[par.Key].ValuesByInternalName["Importe"] = motor.FormatImporte(par.Value);
            }
        }

        /// <summary>
        /// Interpreta el importe visible de un concepto hoja con la cultura en que
        /// la grilla lo formateó (motor.FormatImporte usa CurrentCulture; el parseo
        /// es el inverso exacto de ese formato). Un importe ausente o no
        /// interpretable falla explícitamente con la fila identificada: la suma de
        /// agrupadores NUNCA sustituye un valor ilegible por cero en silencio.
        /// </summary>
        internal static decimal ImporteVisibleDeConcepto(
            BudgetGridRowDisplay display,
            CultureInfo? cultura = null)
        {
            var formato = cultura ?? CultureInfo.CurrentCulture;
            var texto = display.ValuesByInternalName.TryGetValue("Importe", out var valor)
                ? valor?.ToString()
                : null;

            if (string.IsNullOrWhiteSpace(texto)
                || !decimal.TryParse(texto, NumberStyles.Currency, formato, out var importe))
            {
                throw new InvalidOperationException(
                    "No se pudo interpretar el importe visible del concepto "
                    + $"\"{display.Concepto.Clave}\" ({display.Concepto.Descripcion}) con la cultura "
                    + $"{formato.Name}: \"{texto ?? "(ausente)"}\". La suma visual de agrupadores no "
                    + "sustituye un importe ilegible por cero; revise la carga de la grilla.");
            }

            return importe;
        }

        public PocEditResult EditQuantity(PocBudgetRow row, decimal proposedQuantity)
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            var proyecto = Session.Project;
            var command = new BudgetQuantityEditCommand(
                proyecto.Id,
                row.Concepto.Id,
                BudgetProjectCalculationBase.FromProyecto(proyecto),
                BudgetConceptQuantityBase.FromConcepto(row.Concepto),
                proposedQuantity);

            var result = BudgetPersistenceService.ExecuteQuantityEditCommand(
                _dbContextFactory,
                Session.DatabasePath!,
                command);

            return new PocEditResult(result.IsCommitted, result.Status.ToString(), result.Message ?? string.Empty);
        }

        public PocEditResult EditCampoTexto(PocBudgetRow row, BudgetTextEditField campo, string proposedValue)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            var valorEsperado = campo switch
            {
                BudgetTextEditField.Descripcion => row.Descripcion,
                BudgetTextEditField.Unidad => row.Unidad,
                BudgetTextEditField.Observaciones => row.Concepto.Notas ?? string.Empty,
                _ => throw new ArgumentOutOfRangeException(nameof(campo))
            };

            var proyecto = Session.Project;
            var command = new BudgetTextEditCommand(
                proyecto.Id,
                row.Concepto.Id,
                campo,
                valorEsperado,
                proposedValue);

            var result = BudgetPersistenceService.ExecuteTextEditCommand(
                _dbContextFactory,
                Session.DatabasePath!,
                command);

            return new PocEditResult(result.IsCommitted, result.Status.ToString(), result.Message ?? string.Empty);
        }

        /// <summary>
        /// Sonda de candado EN ESTE MISMO PROCESO: intenta una segunda apertura de
        /// la copia mientras la sesión retiene el candado. En Windows esto
        /// corresponde a dos ventanas de la misma aplicación. NO es una prueba
        /// entre procesos: en Unix la semántica de FileShare de .NET es por
        /// proceso y esta sonda puede dar un falso negativo; la verificación
        /// real entre procesos es el subproceso de SelfCheckRunner y su
        /// resultado debe ejecutarse en cada sistema operativo.
        /// Devuelve el mensaje de rechazo si ocurrió, o null si la apertura no
        /// fue rechazada (semántica de bloqueo rota).
        /// </summary>
        public string? TrySecondOpenExpectingLockRejection()
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            try
            {
                using var probe = _lifecycleService.OpenProject(CopyPath!);
                return null;
            }
            catch (WorkspaceLockedException ex)
            {
                return ex.Message;
            }
        }

        public void CloseSession()
        {
            _lifecycleService.CloseProjectSession(Session);
            Session = null;
        }

        /// <summary>
        /// Verificación de liberación REAL tras cerrar la sesión: re-adquiere el
        /// candado de la copia con WorkspaceLock.Acquire y lo libera. El diseño
        /// vigente puede conservar el archivo .lock después de liberar; lo que
        /// valida el ciclo es que el handle pueda tomarse de nuevo, no la
        /// ausencia del archivo.
        /// </summary>
        public string VerificarReadquisicionCandado()
        {
            if (IsSessionOpen)
            {
                throw new InvalidOperationException("La sesión sigue abierta; ciérrala antes de verificar el candado.");
            }

            if (CopyPath is null)
            {
                throw new InvalidOperationException("No hay copia publicada.");
            }

            using var candado = WorkspaceLock.Acquire(CopyPath);
            return $"Readquisición exitosa tras el cierre ({Path.GetFileName(candado.LockFilePath)}); "
                + "el candado puede tomarse de nuevo, con o sin archivo .lock persistente.";
        }

        public PocSessionSnapshot ReopenCopy()
        {
            if (CopyPath is null)
            {
                throw new InvalidOperationException("No hay copia publicada que reabrir.");
            }

            if (IsSessionOpen)
            {
                throw new InvalidOperationException("La sesión ya está abierta.");
            }

            Session = _lifecycleService.OpenProject(CopyPath);
            return LoadSnapshot();
        }

        public bool DeleteCopy()
        {
            if (IsSessionOpen)
            {
                throw new InvalidOperationException("Cierra la sesión antes de eliminar la copia.");
            }

            if (CopyPath is null || !File.Exists(CopyPath))
            {
                return false;
            }

            var deleted = _workspaceService.DeleteProjectFile(CopyPath);
            if (deleted)
            {
                CopyPath = null;
            }

            return deleted;
        }
    }
}
