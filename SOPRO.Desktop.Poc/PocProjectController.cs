using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SOPRO.Application.Contracts;
using SOPRO.Application.Models;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Data.Factories;

namespace Sopro.DesktopPoc
{
    public sealed class PocEditResult
    {
        public PocEditResult(bool isCommitted, string status, string message, int? confirmedConceptId = null)
        {
            IsCommitted = isCommitted;
            Status = status;
            Message = message;
            ConfirmedConceptId = confirmedConceptId;
        }

        public bool IsCommitted { get; }
        public string Status { get; }
        public string Message { get; }
        public int? ConfirmedConceptId { get; }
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

    public sealed record PocApuOption(int MatrixId, string Clave, string Descripcion, string Unidad);

    public sealed class PocConceptReplacementPreview
    {
        internal PocConceptReplacementPreview(
            BudgetMatrixAssignmentCommand command,
            string sourceDescription,
            string targetDescription,
            string key,
            string action = "Reemplazar concepto",
            string effect = "Se reemplazarán los datos del destino con los del origen.",
            BudgetMatrixAssignmentBase? expectedMatrix = null,
            ProjectSession? sessionToken = null,
            int? expectedMatrixCount = null)
        {
            Command = command;
            PasteCommand = null;
            SourceDescription = sourceDescription;
            TargetDescription = targetDescription;
            Key = key;
            Action = action;
            Effect = effect;
            ExpectedMatrix = expectedMatrix;
            SessionToken = sessionToken;
            ExpectedMatrixCount = expectedMatrixCount;
        }

        internal PocConceptReplacementPreview(
            BudgetPasteCommand command,
            string sourceDescription,
            string targetDescription,
            string key,
            string action,
            string effect,
            BudgetMatrixAssignmentBase? expectedMatrix = null,
            ProjectSession? sessionToken = null,
            int? expectedMatrixCount = null)
        {
            Command = null;
            PasteCommand = command;
            SourceDescription = sourceDescription;
            TargetDescription = targetDescription;
            Key = key;
            Action = action;
            Effect = effect;
            ExpectedMatrix = expectedMatrix;
            SessionToken = sessionToken;
            ExpectedMatrixCount = expectedMatrixCount;
        }

        internal BudgetMatrixAssignmentCommand? Command { get; }
        internal BudgetPasteCommand? PasteCommand { get; }
        public string SourceDescription { get; }
        public string TargetDescription { get; }
        public string Key { get; }
        public string Action { get; }
        public string Effect { get; }
        internal BudgetMatrixAssignmentBase? ExpectedMatrix { get; }
        internal ProjectSession? SessionToken { get; }
        internal int? ExpectedMatrixCount { get; }
    }

    public sealed record PocApuComponent(
        string Tipo, string Clave, string Descripcion, string Unidad,
        decimal Cantidad, decimal Importe);

    public sealed record PocApuDetail(
        int MatrixId, string Clave, string Descripcion, string Unidad,
        decimal CostoDirecto, IReadOnlyList<PocApuComponent> Componentes);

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
        /// <summary>
        /// Parseo de cantidad con la cultura de la vista. Reglas (falla cerrado):
        /// acepta separador decimal de la cultura (maximo uno) y separadores de
        /// grupo SOLO correctamente ubicados: cada grupo despues del primero con
        /// exactamente tres digitos, y la parte decimal sin grupos; rechaza el
        /// separador mal ubicado (p. ej. "1,5" en es-MX o "1.5" en es-ES), los
        /// grupos mal formados ("12,34,5"), el exponente, la moneda y cualquier
        /// otro caracter. El decimal resultante viaja al comando del nucleo sin
        /// serializacion (fix #281): lo confirmado es lo persistido.
        /// </summary>
        public static bool TryParseCantidad(string? texto, out decimal cantidad, CultureInfo? cultura = null)
        {
            cantidad = 0m;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return false;
            }

            var formato = (cultura ?? CultureInfo.CurrentCulture).NumberFormat;
            var sepGrupo = formato.NumberGroupSeparator;
            var sepDecimal = formato.NumberDecimalSeparator;
            var candidato = texto.Trim();

            // Solo digitos, signo inicial y los dos separadores de la cultura;
            // rechaza exponente, moneda, parentesis y cualquier otro caracter.
            foreach (var caracter in candidato)
            {
                if (!char.IsDigit(caracter)
                    && caracter != sepGrupo[0]
                    && caracter != sepDecimal[0]
                    && caracter != '+'
                    && caracter != '-'
                )
                {
                    return false;
                }
            }

            // Partir en parte entera y decimal (maximo un separador decimal, sin
            // quedar al inicio ni al final).
            string parteEntera;
            string? parteDecimal;
            var indiceDecimal = candidato.IndexOf(sepDecimal, StringComparison.Ordinal);
            if (indiceDecimal < 0)
            {
                parteEntera = candidato;
                parteDecimal = null;
            }
            else
            {
                if (indiceDecimal == 0 || indiceDecimal > candidato.Length - sepDecimal.Length)
                {
                    return false;
                }

                parteEntera = candidato[..indiceDecimal];
                parteDecimal = candidato[(indiceDecimal + sepDecimal.Length)..];
            }

            // La parte entera no puede volver a contener el separador decimal.
            if (parteEntera.Contains(sepDecimal, StringComparison.Ordinal))
            {
                return false;
            }

            // Grupos correctamente ubicados: si hay separador de grupo, la parte
            // entera se divide y cada segmento tras el primero debe tener
            // exactamente tres digitos (el primero, uno a tres, con signo).
            if (parteEntera.Contains(sepGrupo, StringComparison.Ordinal))
            {
                var segmentos = parteEntera.Split(sepGrupo);
                if (segmentos.Length < 2
                    || segmentos[0].Length is < 1 or > 3
                    || segmentos.Skip(1).Any(s => s.Length != 3 || !s.All(char.IsDigit))
                    || segmentos[0].TrimStart('+', '-').Length == 0
                    || !segmentos[0].TrimStart('+', '-').All(char.IsDigit))
                {
                    return false;
                }
            }
            else if (parteEntera.TrimStart('+', '-').Length == 0
                || !parteEntera.TrimStart('+', '-').All(char.IsDigit))
            {
                return false;
            }

            // La parte decimal solo acepta digitos (sin grupos).
            if (parteDecimal is not null && !parteDecimal.All(char.IsDigit))
            {
                return false;
            }

            return decimal.TryParse(candidato, NumberStyles.Number & ~NumberStyles.AllowExponent, formato, out cantidad);
        }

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
        /// Carga canonica con la paridad visual de agrupadores aplicada sobre los
        /// displays: fuente de la vista para la grilla y para la fusion selectiva
        /// (RefrescarFilasPreservandoEstado).
        /// </summary>
        public IReadOnlyList<BudgetGridRowDisplay> LoadDisplays()
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesion abierta.");
            }

            using var context = _dbContextFactory.CreateReadOnly(CopyPath!);
            var proyecto = context.Proyectos.FirstOrDefault()
                ?? throw new InvalidOperationException("La copia no contiene un proyecto valido.");
            var state = BudgetLoadService.BuildLoadState(context, proyecto);
            AplicarTotalesVisualesAgrupadores(state, new MotorCalculoSopro(proyecto));

            return state.RowDisplays;
        }

        public IReadOnlyList<BudgetGridColumnDefinition> LoadColumnDefinitions()
        {
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            using var context = _dbContextFactory.CreateReadOnly(CopyPath!);
            var project = context.Proyectos.FirstOrDefault()
                ?? throw new InvalidOperationException("La copia no contiene un proyecto válido.");
            return BudgetLoadService.BuildLoadState(context, project).ColumnDefinitions;
        }

        public (IReadOnlyList<BudgetGridColumnDefinition> Definitions,
            IReadOnlyList<BudgetColumnSnapshot> Configuration) LoadColumnView()
        {
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            using var context = _dbContextFactory.CreateReadOnly(CopyPath!);
            var project = context.Proyectos.FirstOrDefault()
                ?? throw new InvalidOperationException("La copia no contiene un proyecto válido.");
            var state = BudgetLoadService.BuildLoadState(context, project);
            var configuration = BudgetColumnConfigurationService.LoadColumns(
                    _dbContextFactory, Session.DatabasePath!, Session.Project.Id)
                .OrderBy(column => column.Orden).ThenBy(column => column.Id).ToArray();
            return (state.ColumnDefinitions, configuration);
        }

        public IReadOnlyList<BudgetColumnSnapshot> LoadColumnConfiguration()
        {
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            return BudgetColumnConfigurationService.LoadColumns(
                    _dbContextFactory, Session.DatabasePath!, Session.Project.Id)
                .OrderBy(column => column.Orden)
                .ThenBy(column => column.Id)
                .ToArray();
        }

        public BudgetColumnConfigurationResult UpdateColumnOrder(
            IReadOnlyList<BudgetColumnSnapshot> expected,
            IReadOnlyList<BudgetColumnOrderEntry> entries)
        {
            ArgumentNullException.ThrowIfNull(expected);
            ArgumentNullException.ThrowIfNull(entries);
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            return BudgetColumnConfigurationService.UpdateOrderIfUnchanged(
                _dbContextFactory, Session.DatabasePath!, Session.Project.Id, expected, entries);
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

        /// <summary>
        /// Alta explícita de un único concepto vacío al final. No reintenta: si el
        /// resultado no confirma, la copia debe recargarse antes de continuar.
        /// </summary>
        public PocEditResult AddConceptAtEnd()
        {
            if (Session is null)
            {
                throw new InvalidOperationException("No hay sesión abierta.");
            }

            var command = new BudgetTypeChangeCommand(
                Session.Project.Id, null, null, "Concepto", string.Empty, string.Empty, string.Empty);
            try
            {
                var result = BudgetPersistenceService.ExecuteTypeChangeCommand(
                    _dbContextFactory, Session.DatabasePath!, command);
                return new PocEditResult(
                    result.IsCommitted, result.Status.ToString(),
                    result.Message ?? result.Diagnostic ?? string.Empty,
                    result.IsCommitted ? result.Confirmed?.Concept.ConceptId : null);
            }
            catch (Exception ex)
            {
                return new PocEditResult(false, "OutcomeUnknown", ex.Message);
            }
        }

        public PocEditResult AssignApuByKey(PocBudgetRow row, string proposedKey)
            => ChangeConceptKey(row, proposedKey);

        public PocEditResult ChangeConceptKey(PocBudgetRow row, string proposedKey, bool explicitApuSelection = false)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            var key = proposedKey?.Trim() ?? string.Empty;
            if (key.Length == 0)
                return new PocEditResult(false, "Rejected", "La clave no puede quedar vacía.");
            if (row.Tipo != "Concepto" || row.Concepto.EsAgrupador)
                return new PocEditResult(false, "Rejected", "Solo se puede cambiar la clave de un concepto.");

            using var context = _dbContextFactory.CreateReadOnly(Session.DatabasePath!);
            var project = context.Proyectos.FirstOrDefault(p => p.Id == Session.Project.Id);
            var target = context.ConceptosPresupuesto.FirstOrDefault(c =>
                c.Id == row.ConceptId && c.ProyectoId == Session.Project.Id);
            if (project is null || target is null)
                return new PocEditResult(false, "Conflict", "El proyecto o concepto ya no existe; recarga la grilla.");

            var ordered = context.ConceptosPresupuesto.Where(c => c.ProyectoId == project.Id)
                .OrderBy(c => c.Orden).ThenBy(c => c.Id).ToList();
            var otherRows = ordered.Where(c => c.Id != target.Id
                && string.Equals(c.Clave.Trim(), key, StringComparison.OrdinalIgnoreCase)).ToList();
            var matrices = context.Matrices.Where(m => m.ProyectoId == project.Id)
                .AsEnumerable()
                .Where(m => string.Equals(m.Clave.Trim(), key, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matrices.Count > 1)
                return new PocEditResult(false, "Rejected", "La clave es ambigua en el catálogo; no se modificó nada.");
            if (matrices.Count == 1 && matrices[0].Tipo != SOPRO.Core.Entities.TipoMatriz.APU)
                return new PocEditResult(false, "Rejected", "La clave corresponde a una matriz que no es APU.");

            if (otherRows.Count > 0)
            {
                if (otherRows.Count != 1 || otherRows[0].EsAgrupador
                    || otherRows[0].MatrizId is not int sourceMatrixId
                    || context.Matrices.FirstOrDefault(m => m.Id == sourceMatrixId
                        && m.ProyectoId == project.Id)?.Tipo != SOPRO.Core.Entities.TipoMatriz.APU
                    || (matrices.Count == 1 && matrices[0].Id != sourceMatrixId))
                    return new PocEditResult(false, "Rejected",
                        "La clave ya está ocupada por una fila incompatible o ambigua; no se modificó nada.");
                return new PocEditResult(false, "DuplicateConfirmationRequired",
                    $"La clave ya pertenece a «{otherRows[0].Descripcion}»; confirmar copiará ese concepto.");
            }

            if (matrices.Count == 0)
            {
                var command = new BudgetPasteCommand(
                    project.Id,
                    BudgetProjectCalculationBase.FromProyecto(project),
                    new[]
                    {
                        new BudgetPasteRowCommand(
                            target.Id,
                            BudgetConceptAssignmentBase.FromConcepto(target),
                            key, null, null, null, BudgetPasteKeyTarget.None)
                    });
                return ExecuteKeyOnlyCommand(command);
            }

            var matrix = matrices[0];
            if (target.MatrizId == matrix.Id)
            {
                if (string.Equals(target.Clave.Trim(), key, StringComparison.Ordinal))
                    return new PocEditResult(true, "NoOp", "La clave y la matriz ya están asignadas.");
                if (explicitApuSelection)
                {
                    var keyOnly = new BudgetPasteCommand(
                        project.Id, BudgetProjectCalculationBase.FromProyecto(project),
                        new[]
                        {
                            new BudgetPasteRowCommand(target.Id, BudgetConceptAssignmentBase.FromConcepto(target),
                                key, null, null, null, BudgetPasteKeyTarget.None)
                        });
                    return ExecuteKeyOnlyCommand(keyOnly);
                }
                return new PocEditResult(false, "SameMatrixConfirmationRequired",
                    "La clave pertenece a la matriz ya asignada. Confirmar cambiará solo la clave y conservará los demás datos.");
            }

            if (!explicitApuSelection)
                return new PocEditResult(false, "ApuConfirmationRequired",
                    $"La clave corresponde a «{matrix.Descripcion}». Confirmar cambiará la clave y asignará esa APU.");

            return ExecuteMatrixAssignment(target, project, matrix, key);
        }

        private PocEditResult ExecuteKeyOnlyCommand(BudgetPasteCommand command)
        {
            try
            {
                var result = BudgetPersistenceService.ExecutePasteCommand(
                    _dbContextFactory, Session!.DatabasePath!, command);
                return new PocEditResult(result.IsCommitted, result.Status.ToString(),
                    result.Message ?? result.Diagnostic ?? string.Empty,
                    result.IsCommitted ? command.Rows[0].ConceptId : null);
            }
            catch (Exception ex)
            {
                return new PocEditResult(false, "OutcomeUnknown", ex.Message);
            }
        }

        private PocEditResult ExecuteMatrixAssignment(
            SOPRO.Core.Entities.ConceptoPresupuesto target,
            SOPRO.Core.Entities.Proyecto project,
            SOPRO.Core.Entities.Matriz matrix,
            string key)
        {
            var command = BudgetMatrixAssignmentCommand.ForExistingRow(
                project.Id, target.Id,
                BudgetProjectCalculationBase.FromProyecto(project),
                BudgetConceptAssignmentBase.FromConcepto(target),
                BudgetAssignmentTarget.ForMatrix(matrix.Id, BudgetMatrixAssignmentBase.FromMatriz(matrix)),
                key, null, null, target.Cantidad > 0m ? target.Cantidad : 1m);
            try
            {
                var result = BudgetPersistenceService.ExecuteMatrixAssignmentCommand(
                    _dbContextFactory, Session!.DatabasePath!, command);
                return new PocEditResult(result.IsCommitted, result.Status.ToString(),
                    result.Message ?? result.Diagnostic ?? string.Empty,
                    result.IsCommitted ? result.Confirmed?.Concept.ConceptId : null);
            }
            catch (Exception ex)
            {
                return new PocEditResult(false, "OutcomeUnknown", ex.Message);
            }
        }

        public PocConceptReplacementPreview PrepareApuKeyConfirmation(PocBudgetRow destination, string proposedKey)
        {
            if (Session is null) throw new InvalidOperationException("No hay sesión abierta.");
            using var context = _dbContextFactory.CreateReadOnly(Session.DatabasePath!);
            var project = context.Proyectos.First(p => p.Id == Session.Project.Id);
            var target = context.ConceptosPresupuesto.First(c =>
                c.Id == destination.ConceptId && c.ProyectoId == project.Id);
            var key = proposedKey.Trim();
            var matrices = context.Matrices.Where(m => m.ProyectoId == project.Id)
                .AsEnumerable()
                .Where(m => string.Equals(m.Clave.Trim(), key, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matrices.Count != 1 || matrices[0].Tipo != SOPRO.Core.Entities.TipoMatriz.APU)
                throw new InvalidOperationException("La matriz ya no es única ni válida; recarga antes de continuar.");
            var matrix = matrices[0];
            if (target.MatrizId == matrix.Id)
            {
                var command = new BudgetPasteCommand(
                    project.Id, BudgetProjectCalculationBase.FromProyecto(project),
                    new[]
                    {
                        new BudgetPasteRowCommand(target.Id, BudgetConceptAssignmentBase.FromConcepto(target),
                            key, null, null, null, BudgetPasteKeyTarget.None)
                    });
                return new PocConceptReplacementPreview(command, matrix.Descripcion, target.Descripcion, key,
                    "Solo cambiar clave", "Se conservarán la matriz y los demás datos.",
                    BudgetMatrixAssignmentBase.FromMatriz(matrix), Session, expectedMatrixCount: 1);
            }

            var matrixCommand = BuildMatrixAssignmentCommand(target, project, matrix, key);
            return new PocConceptReplacementPreview(matrixCommand, matrix.Descripcion, target.Descripcion, key,
                "Asignar APU", "Se actualizarán descripción, unidad, precios e importe desde la APU; "
                + "la cantidad actual se conservará.",
                BudgetMatrixAssignmentBase.FromMatriz(matrix), Session, expectedMatrixCount: 1);
        }

        private static BudgetMatrixAssignmentCommand BuildMatrixAssignmentCommand(
            SOPRO.Core.Entities.ConceptoPresupuesto target,
            SOPRO.Core.Entities.Proyecto project,
            SOPRO.Core.Entities.Matriz matrix,
            string key)
            => BudgetMatrixAssignmentCommand.ForExistingRow(
                project.Id, target.Id,
                BudgetProjectCalculationBase.FromProyecto(project),
                BudgetConceptAssignmentBase.FromConcepto(target),
                BudgetAssignmentTarget.ForMatrix(matrix.Id, BudgetMatrixAssignmentBase.FromMatriz(matrix)),
                key, null, null, target.Cantidad > 0m ? target.Cantidad : 1m);

        public PocConceptReplacementPreview PrepareDuplicateConceptReplacement(
            PocBudgetRow destination,
            string proposedKey)
        {
            ArgumentNullException.ThrowIfNull(destination);
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            if (destination.Tipo != "Concepto" || destination.Concepto.EsAgrupador)
                throw new InvalidOperationException("El destino debe ser un concepto.");

            var key = proposedKey?.Trim() ?? string.Empty;
            if (key.Length == 0)
                throw new InvalidOperationException("La clave no puede estar vacía.");

            using var context = _dbContextFactory.CreateReadOnly(Session.DatabasePath!);
            var project = context.Proyectos.FirstOrDefault(p => p.Id == Session.Project.Id)
                ?? throw new InvalidOperationException("El proyecto ya no existe; recarga la sesión.");
            var ordered = context.ConceptosPresupuesto.Where(c => c.ProyectoId == project.Id)
                .OrderBy(c => c.Orden).ThenBy(c => c.Id).ToList();
            var target = ordered.FirstOrDefault(c => c.Id == destination.ConceptId)
                ?? throw new InvalidOperationException("El concepto destino ya no existe; recarga la grilla.");
            var rows = ordered.Select((concept, index) => new BudgetConceptKeyRowSnapshot
            {
                RowIndex = index,
                Key = concept.Clave,
                Description = concept.Descripcion,
                Concept = concept
            }).ToList();
            var targetIndex = rows.FindIndex(row => row.Concept?.Id == target.Id);
            var resolution = BudgetConceptAssignmentService.ResolveByKey(
                context, project, targetIndex, key, target, target.Cantidad.ToString(CultureInfo.CurrentCulture), rows);
            var source = resolution.SourceConcept;
            if (!resolution.HasAssignment || !resolution.RequiresConfirmation
                || source is null || source.Id <= 0 || source.Id == target.Id)
                throw new InvalidOperationException("La clave no resuelve un reemplazo duplicado confirmable.");
            var matchingMatrices = context.Matrices.Where(m => m.ProyectoId == project.Id)
                .AsEnumerable()
                .Where(m => string.Equals(m.Clave.Trim(), key, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (matchingMatrices.Count > 1
                || (matchingMatrices.Count == 1
                    && (matchingMatrices[0].Tipo != SOPRO.Core.Entities.TipoMatriz.APU
                        || source.MatrizId != matchingMatrices[0].Id)))
                throw new InvalidOperationException(
                    "El origen duplicado no coincide con una APU inequívoca; no se puede reemplazar de forma segura.");
            if (source.MatrizId is not int sourceMatrixId
                || source.Cantidad <= 0m
                || context.Matrices.FirstOrDefault(m => m.Id == sourceMatrixId
                    && m.ProyectoId == project.Id)?.Tipo != SOPRO.Core.Entities.TipoMatriz.APU)
                throw new InvalidOperationException(
                    "El concepto origen no tiene una matriz APU válida y cantidad positiva; no se puede reemplazar de forma segura.");

            var command = BudgetMatrixAssignmentCommand.ForExistingRow(
                project.Id,
                target.Id,
                BudgetProjectCalculationBase.FromProyecto(project),
                BudgetConceptAssignmentBase.FromConcepto(target),
                BudgetAssignmentTarget.ForSourceConcept(BudgetPasteSourceConceptSnapshot.FromConcepto(source)),
                key,
                null,
                null,
                source.Cantidad);
            return new PocConceptReplacementPreview(
                command, source.Descripcion ?? string.Empty, target.Descripcion ?? string.Empty, key,
                effect: "Se copiarán la descripción, unidad, matriz APU, cantidad, precios e importe del origen al destino. "
                    + "Los totales de agrupadores se recalcularán.",
                expectedMatrix: matchingMatrices.Count == 1
                    ? BudgetMatrixAssignmentBase.FromMatriz(matchingMatrices[0])
                    : null,
                sessionToken: Session,
                expectedMatrixCount: matchingMatrices.Count);
        }

        public PocEditResult ConfirmDuplicateConceptReplacement(PocConceptReplacementPreview preview)
        {
            ArgumentNullException.ThrowIfNull(preview);
            if (Session is null || !IsSameSession(preview.SessionToken, Session))
                return new PocEditResult(false, "Conflict", "La sesión cambió desde la confirmación; recarga y vuelve a intentar.");
            try
            {
                var validation = ValidateKeyConfirmationStillCurrent(preview);
                if (validation is not null)
                    return validation;
                if (preview.PasteCommand is not null)
                {
                    return ExecuteKeyOnlyCommand(preview.PasteCommand);
                }
                var result = BudgetPersistenceService.ExecuteMatrixAssignmentCommand(
                    _dbContextFactory, Session.DatabasePath!,
                    preview.Command ?? throw new InvalidOperationException("La confirmación no contiene un comando."));
                return new PocEditResult(result.IsCommitted, result.Status.ToString(),
                    result.Message ?? result.Diagnostic ?? string.Empty,
                    result.IsCommitted ? result.Confirmed?.Concept.ConceptId : null);
            }
            catch (Exception ex)
            {
                return new PocEditResult(false, "OutcomeUnknown", ex.Message);
            }
        }

        private PocEditResult? ValidateKeyConfirmationStillCurrent(PocConceptReplacementPreview preview)
        {
            using var context = _dbContextFactory.CreateReadOnly(Session!.DatabasePath!);
            var projectId = preview.PasteCommand?.ProjectId ?? preview.Command?.ProjectId;
            if (projectId is null || projectId != Session.Project.Id)
                return new PocEditResult(false, "Conflict", "El proyecto cambió desde la confirmación.");

            var commandTargetId = preview.PasteCommand?.Rows.Single().ConceptId
                ?? preview.Command?.ConceptId;
            if (commandTargetId is null)
                return new PocEditResult(false, "Conflict", "No se pudo identificar el destino de la confirmación.");
            var rowsWithKey = context.ConceptosPresupuesto
                .Where(c => c.ProyectoId == projectId.Value)
                .AsEnumerable()
                .Where(c => string.Equals(c.Clave.Trim(), preview.Key.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToList();
            var expectedSourceId = preview.Command?.Target.Kind == BudgetAssignmentTargetKind.SourceConcept
                ? preview.Command.Target.SourceConcept?.ConceptId
                : null;
            if (rowsWithKey.Any(row => row.Id != commandTargetId.Value
                    && row.Id != expectedSourceId)
                || (expectedSourceId.HasValue
                    && rowsWithKey.Count(row => row.Id != commandTargetId.Value) != 1))
                return new PocEditResult(false, "Conflict",
                    "La clave ahora coincide con otra fila distinta de la confirmada; no se escribió nada.");

            if (preview.ExpectedMatrixCount is int expectedCount)
            {
                var matrixMatches = context.Matrices
                    .Where(m => m.ProyectoId == projectId.Value)
                    .AsEnumerable()
                    .Where(m => string.Equals(m.Clave.Trim(), preview.Key.Trim(), StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (matrixMatches.Count != expectedCount)
                    return new PocEditResult(false, "Conflict",
                        "El catálogo de matrices cambió desde la confirmación; recarga antes de continuar.");
            }
            if (preview.ExpectedMatrix is { } expectedMatrix)
            {
                var matrix = context.Matrices.FirstOrDefault(m => m.Id == expectedMatrix.MatrixId
                    && m.ProyectoId == expectedMatrix.ProjectId);
                if (matrix is null)
                    return new PocEditResult(false, "Conflict",
                        "La matriz cambió desde la confirmación; recarga antes de continuar.");
                if (!string.Equals(matrix.Clave, expectedMatrix.Clave, StringComparison.Ordinal)
                    || !string.Equals(matrix.Descripcion, expectedMatrix.Descripcion, StringComparison.Ordinal)
                    || !string.Equals(matrix.Unidad, expectedMatrix.Unidad, StringComparison.Ordinal)
                    || matrix.Tipo != expectedMatrix.Tipo
                    || matrix.CostoDirecto != expectedMatrix.CostoDirecto)
                    return new PocEditResult(false, "Conflict",
                        "La matriz cambió desde la confirmación; recarga antes de continuar.");
            }
            return null;
        }

        public PocEditResult ConfirmKeyChange(PocConceptReplacementPreview preview)
            => ConfirmDuplicateConceptReplacement(preview);

        public IReadOnlyList<PocApuOption> LoadAssignableApus(PocBudgetRow destination)
        {
            ArgumentNullException.ThrowIfNull(destination);
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            if (destination.Tipo != "Concepto" || destination.Concepto.EsAgrupador)
                return Array.Empty<PocApuOption>();

            using var context = _dbContextFactory.CreateReadOnly(Session.DatabasePath!);
            var project = context.Proyectos.FirstOrDefault(p => p.Id == Session.Project.Id);
            var current = context.ConceptosPresupuesto.FirstOrDefault(c =>
                c.Id == destination.ConceptId && c.ProyectoId == Session.Project.Id);
            if (project is null || current is null)
                return Array.Empty<PocApuOption>();

            var ordered = context.ConceptosPresupuesto.Where(c => c.ProyectoId == project.Id)
                .OrderBy(c => c.Orden).ThenBy(c => c.Id).ToList();
            var rows = ordered.Select((concept, index) => new BudgetConceptKeyRowSnapshot
            {
                RowIndex = index,
                Key = concept.Clave,
                Description = concept.Descripcion,
                Concept = concept
            }).ToList();
            var currentIndex = rows.FindIndex(r => r.Concept?.Id == current.Id);
            var matrices = context.Matrices.Where(m => m.ProyectoId == project.Id).ToList();
            var apus = matrices
                .GroupBy(m => m.Clave.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1)
                .Select(group => group.Single())
                .Where(matrix => matrix.Tipo == SOPRO.Core.Entities.TipoMatriz.APU);

            return apus
                .Where(matrix => !string.IsNullOrWhiteSpace(matrix.Clave))
                .Where(matrix =>
                {
                    var resolution = BudgetConceptAssignmentService.ResolveByKey(
                        context, project, currentIndex, matrix.Clave, current, destination.Cantidad, rows);
                    return resolution.HasAssignment
                        && !resolution.IsInvalidMatrixTypeSelection
                        && resolution.SourceRowIndex < 0
                        && resolution.SourceConcept is null
                        && resolution.Draft?.MatrizId == matrix.Id;
                })
                .OrderBy(matrix => matrix.Clave, StringComparer.OrdinalIgnoreCase)
                .Select(matrix => new PocApuOption(
                    matrix.Id, matrix.Clave, matrix.Descripcion ?? string.Empty, matrix.Unidad ?? string.Empty))
                .ToList();
        }

        public static bool IsSameSession(ProjectSession? expected, ProjectSession? current)
            => expected is not null && ReferenceEquals(expected, current);

        public IReadOnlyList<PocApuDetail> LoadApuDetails(ProjectSession? expectedSession = null)
        {
            var session = expectedSession ?? Session;
            if (session is null || !IsSameSession(session, Session))
                throw new InvalidOperationException("Abre una sesión de proyecto para consultar matrices APU.");

            using var context = _dbContextFactory.CreateReadOnly(session.DatabasePath!);
            var matrices = context.Matrices.AsNoTracking()
                .Where(m => m.ProyectoId == session.Project.Id && m.Tipo == SOPRO.Core.Entities.TipoMatriz.APU)
                .Include(m => m.Componentes)
                    .ThenInclude(c => c.Material)
                .Include(m => m.Componentes)
                    .ThenInclude(c => c.ManoDeObra)
                .Include(m => m.Componentes)
                    .ThenInclude(c => c.Maquinaria)
                .Include(m => m.Componentes)
                    .ThenInclude(c => c.Herramienta)
                .Include(m => m.Componentes)
                    .ThenInclude(c => c.Auxiliar)
                .OrderBy(m => m.Clave)
                .ToList();

            var details = matrices.Select(matrix => new PocApuDetail(
                matrix.Id,
                matrix.Clave ?? string.Empty,
                matrix.Descripcion ?? string.Empty,
                matrix.Unidad ?? string.Empty,
                matrix.CostoDirecto,
                matrix.Componentes.OrderBy(component => component.Orden).Select(component =>
                {
                    var (type, key, description, unit) = component.TipoComponente switch
                    {
                        SOPRO.Core.Entities.TipoComponenteMatriz.Material => ("Material", component.Material?.Clave, component.Material?.Descripcion, component.Material?.Unidad),
                        SOPRO.Core.Entities.TipoComponenteMatriz.ManoDeObra => ("Mano de obra", component.ManoDeObra?.Clave, component.ManoDeObra?.Descripcion, "jor"),
                        SOPRO.Core.Entities.TipoComponenteMatriz.Maquinaria => ("Maquinaria", component.Maquinaria?.Clave, component.Maquinaria?.Descripcion, "hora"),
                        SOPRO.Core.Entities.TipoComponenteMatriz.Herramienta => ("Herramienta", component.Herramienta?.Clave, component.Herramienta?.Descripcion, component.Herramienta?.Unidad ?? "%"),
                        SOPRO.Core.Entities.TipoComponenteMatriz.Auxiliar => ("Auxiliar", component.Auxiliar?.Clave, component.Auxiliar?.Descripcion, component.Auxiliar?.Unidad),
                        _ => ("Desconocido", null, null, null)
                    };
                    return new PocApuComponent(
                        type,
                        key ?? "(referencia no disponible)",
                        description ?? "(referencia no disponible)",
                        unit ?? string.Empty,
                        component.Cantidad,
                        component.Importe);
                }).ToList())).ToList();

            if (!IsSameSession(session, Session))
                throw new InvalidOperationException("La sesión cambió durante la consulta APU; descarta el resultado y vuelve a intentarlo.");

            return details;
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

        public PocEditResult EditAggregatorType(PocBudgetRow row, string proposedType)
        {
            ArgumentNullException.ThrowIfNull(row);
            if (Session is null)
                throw new InvalidOperationException("No hay sesión abierta.");
            var allowedTypes = new HashSet<string>(StringComparer.Ordinal)
                { "Capitulo", "Subcapitulo", "Nivel 1", "Nivel 2", "Nivel 3" };
            if (!allowedTypes.Contains(proposedType))
                return new PocEditResult(false, "Rejected", "Selecciona un tipo de agrupador válido.");
            if (!row.Concepto.EsAgrupador || row.Tipo == "Concepto")
                return new PocEditResult(false, "Rejected",
                    "El tipo solo se puede cambiar entre agrupadores; los conceptos no se convierten.");
            var session = Session;
            var projectId = session.Project.Id;
            var command = new BudgetTypeChangeCommand(
                projectId,
                row.ConceptId,
                BudgetConceptTypeBase.FromConcepto(row.Concepto),
                proposedType,
                string.Empty,
                string.Empty,
                string.Empty);
            try
            {
                var result = BudgetPersistenceService.ExecuteTypeChangeCommand(
                    _dbContextFactory, session.DatabasePath!, command);
                if (!ReferenceEquals(Session, session) || Session.Project.Id != projectId)
                    return new PocEditResult(false, "Conflict",
                        "La sesión cambió durante la operación; recarga el presupuesto.");
                return new PocEditResult(result.IsCommitted, result.Status.ToString(),
                    result.Message ?? result.Diagnostic ?? string.Empty,
                    result.IsCommitted ? result.Confirmed?.Concept.ConceptId : null);
            }
            catch (Exception ex)
            {
                return new PocEditResult(false, "OutcomeUnknown", ex.Message);
            }
        }

        public PocEditResult PasteTextColumn(
            IReadOnlyList<PocBudgetRow> rows,
            int startRowIndex,
            string columnInternalName,
            string clipboardText)
        {
            ArgumentNullException.ThrowIfNull(rows);
            if (Session is null) throw new InvalidOperationException("No hay sesión abierta.");
            if (columnInternalName is not ("Descripcion" or "Unidad"))
                return new PocEditResult(false, "Rejected", "El pegado solo admite una columna: Descripción o Unidad.");

            var plan = BudgetClipboardPasteService.BuildPlan(columnInternalName, clipboardText);
            if (!plan.IsValid) return new PocEditResult(false, "Rejected", plan.ErrorMessage);
            if (plan.Rows.Any(r => r.ValuesByColumn.Count != 1
                || !r.ValuesByColumn.ContainsKey(columnInternalName)))
                return new PocEditResult(false, "Rejected", "Pega una sola columna de texto (sin tabuladores). No se modificó nada.");

            var targets = new Dictionary<int, BudgetClipboardPasteTarget?>();
            foreach (var pasteRow in plan.Rows)
            {
                var index = startRowIndex + pasteRow.RowOffset;
                if (index < 0 || index >= rows.Count)
                    continue;
                var row = rows[index];
                targets[index] = new BudgetClipboardPasteTarget(
                    index, row.Tipo, row.Clave, row.Cantidad, row.Concepto);
            }

            var operations = BudgetClipboardPasteService.BuildOperations(plan, startRowIndex, targets);
            if (!operations.IsValid) return new PocEditResult(false, "Rejected", operations.ErrorMessage);
            if (operations.SkippedCells != 0 || operations.Operations.Count != plan.Rows.Count)
                return new PocEditResult(false, "Rejected", "El bloque contiene filas incompatibles o valores omitidos. No se modificó nada.");

            foreach (var operation in operations.Operations)
            {
                var value = columnInternalName == "Descripcion" ? operation.Descripcion : operation.Unidad;
                var original = plan.Rows.Single(r => r.RowOffset == operation.RowIndex - startRowIndex)
                    .ValuesByColumn[columnInternalName];
                if (value != original)
                    return new PocEditResult(false, "Rejected",
                        $"El pegado fue rechazado porque la normalización alteraría el texto de {columnInternalName}. No se modificó nada.");
                if (value!.Length == 0 && columnInternalName == "Unidad")
                    return new PocEditResult(false, "Rejected", "No se puede vaciar la Unidad mediante pegado. No se modificó nada.");
            }

            var commands = operations.Operations.Select(operation =>
                new BudgetPasteRowCommand(
                    operation.Target.Concept!.Id,
                    BudgetConceptAssignmentBase.FromConcepto(operation.Target.Concept),
                    null,
                    operation.Descripcion,
                    operation.Unidad,
                    null,
                    BudgetPasteKeyTarget.None)).ToList();

            var result = BudgetPersistenceService.ExecutePasteCommand(
                _dbContextFactory,
                Session.DatabasePath!,
                new BudgetPasteCommand(
                    Session.Project.Id,
                    BudgetProjectCalculationBase.FromProyecto(Session.Project),
                    commands));
            return new PocEditResult(result.IsCommitted, result.Status.ToString(), result.Message ?? result.Diagnostic ?? string.Empty);
        }

        public PocEditResult PasteQuantityColumn(
            IReadOnlyList<PocBudgetRow> rows,
            int startRowIndex,
            string clipboardText,
            CultureInfo? culture = null)
        {
            ArgumentNullException.ThrowIfNull(rows);
            if (Session is null) throw new InvalidOperationException("No hay sesión abierta.");
            if (startRowIndex < 0)
                return new PocEditResult(false, "Rejected", "Selecciona una fila válida. No se modificó nada.");
            if (string.IsNullOrEmpty(clipboardText) || clipboardText.Contains('\t'))
                return new PocEditResult(false, "Rejected",
                    "El pegado de Cantidad admite una sola columna y no admite celdas vacías. No se modificó nada.");

            var plan = BudgetClipboardPasteService.BuildPlan("Cantidad", clipboardText);
            if (!plan.IsValid)
                return new PocEditResult(false, "Rejected", plan.ErrorMessage + " No se modificó nada.");
            if (plan.Rows.Any(row => row.ValuesByColumn.Count != 1
                || !row.ValuesByColumn.ContainsKey("Cantidad")))
                return new PocEditResult(false, "Rejected",
                    "El pegado de Cantidad admite una sola columna, sin tabs. No se modificó nada.");

            var parsedByRow = new Dictionary<int, decimal>();
            foreach (var pasteRow in plan.Rows)
            {
                var raw = pasteRow.ValuesByColumn["Cantidad"];
                if (!TryParseCantidad(raw, out var cantidad, culture) || cantidad <= 0m)
                    return new PocEditResult(false, "Rejected",
                        $"Cantidad inválida en la fila {pasteRow.RowOffset + 1} del bloque: \"{raw}\". "
                        + "Usa el formato numérico de la cultura actual y valores mayores que cero. No se modificó nada.");

                var targetIndex = startRowIndex + pasteRow.RowOffset;
                if (targetIndex < 0 || targetIndex >= rows.Count)
                    return new PocEditResult(false, "Rejected",
                        $"La fila destino {targetIndex + 1} no existe. No se modificó nada.");
                if (!rows[targetIndex].EditableCantidad)
                    return new PocEditResult(false, "Rejected",
                        $"La fila {targetIndex + 1} es agrupador o no tiene matriz editable. No se modificó nada.");

                parsedByRow.Add(pasteRow.RowOffset, cantidad);
            }

            var targets = new Dictionary<int, BudgetClipboardPasteTarget?>();
            foreach (var pasteRow in plan.Rows)
            {
                var index = startRowIndex + pasteRow.RowOffset;
                var row = rows[index];
                targets[index] = new BudgetClipboardPasteTarget(
                    index, row.Tipo, row.Clave, row.Cantidad, row.Concepto);
            }

            // BuildOperations valida destinos y restricciones canónicas, pero su
            // cantidad normalizada no se usa: el decimal del comando proviene
            // exclusivamente de TryParseCantidad con la cultura de esta vista.
            var operations = BudgetClipboardPasteService.BuildOperations(plan, startRowIndex, targets);
            if (!operations.IsValid)
                return new PocEditResult(false, "Rejected", operations.ErrorMessage + " No se modificó nada.");
            if (operations.SkippedCells != 0 || operations.Operations.Count != plan.Rows.Count)
                return new PocEditResult(false, "Rejected",
                    "El bloque contiene destinos incompatibles u operaciones omitidas. No se modificó nada.");

            var commands = operations.Operations.Select(operation =>
                new BudgetPasteRowCommand(
                    operation.Target.Concept!.Id,
                    BudgetConceptAssignmentBase.FromConcepto(operation.Target.Concept),
                    null,
                    null,
                    null,
                    parsedByRow[operation.RowIndex - startRowIndex],
                    BudgetPasteKeyTarget.None)).ToList();

            var result = BudgetPersistenceService.ExecutePasteCommand(
                _dbContextFactory,
                Session.DatabasePath!,
                new BudgetPasteCommand(
                    Session.Project.Id,
                    BudgetProjectCalculationBase.FromProyecto(Session.Project),
                    commands));
            return new PocEditResult(
                result.IsCommitted,
                result.Status.ToString(),
                result.Message ?? result.Diagnostic ?? string.Empty);
        }

        public PocEditResult PasteEditableBlock(
            IReadOnlyList<PocBudgetRow> rows,
            int startRowIndex,
            string startColumnInternalName,
            string clipboardText,
            CultureInfo? culture = null,
            IReadOnlyList<string>? columnOrder = null)
        {
            ArgumentNullException.ThrowIfNull(rows);
            if (Session is null) throw new InvalidOperationException("No hay sesión abierta.");

            string[] effectiveColumnOrder = columnOrder?.ToArray() ?? startColumnInternalName switch
            {
                "Descripcion" => new[] { "Descripcion", "Unidad", "Cantidad" },
                "Unidad" => new[] { "Unidad", "Cantidad" },
                "Cantidad" => new[] { "Cantidad" },
                _ => Array.Empty<string>()
            };
            if (effectiveColumnOrder.Length == 0
                || !string.Equals(effectiveColumnOrder[0], startColumnInternalName, StringComparison.Ordinal))
                return new PocEditResult(false, "Rejected", "El pegado no admite Clave ni columnas no editables.");

            var plan = BudgetClipboardPasteService.BuildStrictPlan(
                startColumnInternalName, clipboardText, effectiveColumnOrder);
            if (!plan.IsValid)
                return new PocEditResult(false, "Rejected", plan.ErrorMessage + " No se modificó nada.");

            var targets = new Dictionary<int, BudgetClipboardPasteTarget?>();
            foreach (var pasteRow in plan.Rows)
            {
                int index = startRowIndex + pasteRow.RowOffset;
                if (index < 0 || index >= rows.Count)
                    return new PocEditResult(false, "Rejected", $"La fila destino {index + 1} no existe. No se modificó nada.");
                var row = rows[index];
                if (pasteRow.ValuesByColumn.ContainsKey("Cantidad") && !row.EditableCantidad)
                    return new PocEditResult(false, "Rejected",
                        $"La fila {index + 1} no tiene una Cantidad editable. No se modificó nada.");
                targets[index] = new BudgetClipboardPasteTarget(index, row.Tipo, row.Clave, row.Cantidad, row.Concepto);
            }

            var operations = BudgetClipboardPasteService.BuildStrictOperations(
                plan, startRowIndex, targets, effectiveColumnOrder, culture ?? CultureInfo.CurrentCulture);
            if (!operations.IsValid)
                return new PocEditResult(false, "Rejected", operations.ErrorMessage + " No se modificó nada.");

            var commands = operations.Operations.Select(operation =>
                new BudgetPasteRowCommand(
                    operation.Target.Concept!.Id,
                    BudgetConceptAssignmentBase.FromConcepto(operation.Target.Concept),
                    null,
                    operation.Descripcion,
                    operation.Unidad,
                    operation.Cantidad,
                    BudgetPasteKeyTarget.None)).ToList();
            var result = BudgetPersistenceService.ExecutePasteCommand(
                _dbContextFactory,
                Session.DatabasePath!,
                new BudgetPasteCommand(
                    Session.Project.Id,
                    BudgetProjectCalculationBase.FromProyecto(Session.Project),
                    commands));
            return new PocEditResult(
                result.IsCommitted, result.Status.ToString(), result.Message ?? result.Diagnostic ?? string.Empty);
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
