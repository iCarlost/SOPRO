using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Programacion.Insumos;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Models;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Escenario de los tests de tema de Programa de Insumos (issue #225): proyecto
/// SQLite temporal, paleta activa por preset y restauración del estado global
/// del proceso (paleta y proyecto actual de <see cref="FormatoHelper"/>).
///
/// El formulario se construye REAL pero NO se muestra y NO dispara su
/// <c>Load</c>: el Load lee/escribe el layout en <c>%LOCALAPPDATA%</c> y
/// reconstruye el programa. Para ejercitar el grid vivo se invocan por
/// reflexión las MISMAS costuras privadas que corre la carga
/// (<c>ConstruirGrid</c> + <c>AplicarConfiguracionColumnas</c>) sobre un DTO
/// sintético. Los cambios de combo y de ancho se hacen con la persistencia
/// suspendida para no tocar la base ni el layout del usuario.
/// </summary>
internal sealed class ProgramaInsumosTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";
    private const string NombreEnumVista = "VistaProgramaInsumos";

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoPrevio;

    public ProgramaInsumosTemaEscenario(
        SoproTemaPreset preset,
        Action<SOPROContext, int>? preparar = null)
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_programa_insumos_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        SOPROContext? contexto = null;
        FormProgramaInsumos? form = null;
        try
        {
            LayoutAntes = CapturarLayout();

            DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
            contexto = new SOPROContext(DbPath);
            Contexto = contexto;
            Contexto.Database.EnsureDeleted();
            Contexto.Database.EnsureCreated();

            Proyecto = CrearProyecto(Contexto);
            preparar?.Invoke(Contexto, Proyecto.Id);
            Contexto.ChangeTracker.Clear();

            form = new FormProgramaInsumos(Contexto, Proyecto);
            Form = form;

            // Sin Load no hay carga real: se suspenden las solicitudes diferidas
            // (selección/recarga/Gantt) durante toda la vida del escenario.
            EstablecerCampo("_cargando", true);
        }
        catch
        {
            form?.Dispose();
            contexto?.Dispose();
            SoproTheme.InitializePalette(_presetPrevio);
            RestaurarProyectoGlobalFormato(_proyectoPrevio);
            throw;
        }
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormProgramaInsumos Form { get; }

    public string LayoutAntes { get; }

    public DataGridView Grid => Form.GridPrincipal;

    public DataGridViewColumn Columna(string nombre)
        => Grid.Columns[nombre]
           ?? throw new AssertFailedException($"No se encontró la columna '{nombre}'.");

    public Panel PanelTop => (Panel)Buscar("panelTop");

    public ToolStrip Toolbar => (ToolStrip)Buscar("toolStripTop");

    public StatusStrip Status => (StatusStrip)Buscar("statusStrip1");

    public SplitContainer Split => (SplitContainer)Buscar("splitPrincipal");

    public Panel PanelGantt => (Panel)Buscar("panelGantt");

    public Label LblTitulo => (Label)Buscar("lblTitulo");

    public Label LblSubtitulo => (Label)Buscar("lblSubtitulo");

    public Label LblResumen => (Label)Buscar("lblResumen");

    public ToolStripComboBox ComboTipo
        => Toolbar.Items["cboTipo"] as ToolStripComboBox
           ?? throw new AssertFailedException("No se encontró cboTipo.");

    public ToolStripComboBox ComboVista
        => Toolbar.Items["cboVista"] as ToolStripComboBox
           ?? throw new AssertFailedException("No se encontró cboVista.");

    public GanttTimelineControl Gantt
        => (GanttTimelineControl)LeerCampo("_ganttControl")!;

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    public void AplicarTema() => Form.AplicarTema();

    public void AplicarTemaGrid() => Form.AplicarTemaGrid();

    /// <summary>Reaplica chrome y rejilla dos veces: el tema debe ser idempotente.</summary>
    public void AplicarTemaDosVeces()
    {
        Form.AplicarTema();
        Form.AplicarTemaGrid();
        Form.AplicarTema();
        Form.AplicarTemaGrid();
    }

    /// <summary>
    /// Deja los filtros con items y una selección conocida. El handler privado
    /// de selección está suspendido (<c>_cargando</c>), así que no recarga.
    /// </summary>
    public void PrepararFiltrosSeleccion()
    {
        var tipo = ComboTipo.ComboBox;
        tipo.Items.Clear();
        tipo.Items.AddRange(new object[] { "Materiales", "Maquinaria", "ManoDeObra" });
        tipo.SelectedIndex = 1;

        var vista = ComboVista.ComboBox;
        vista.Items.Clear();
        vista.Items.AddRange(new object[] { "Cantidades", "Importes", "Mixto" });
        vista.SelectedIndex = 2;
    }

    public static ProgramaInsumosResultDto CrearDto(params int[] periodoIds)
    {
        var dto = new ProgramaInsumosResultDto
        {
            NombrePrograma = "Programa de insumos de tema",
            Tipo = ProgramaInsumoTipo.Materiales,
        };

        for (int i = 0; i < periodoIds.Length; i++)
        {
            dto.Periodos.Add(new ProgramaInsumoPeriodoDto
            {
                PeriodoId = periodoIds[i],
                Orden = i + 1,
                Etiqueta = $"P{i + 1:00}",
            });
        }

        var fila = new ProgramaInsumoRowDto
        {
            InsumoId = 7,
            Clave = "MAT-01",
            Descripcion = "Cemento de tema",
            Unidad = "kg",
            FechaInicio = new DateTime(2026, 1, 2),
            FechaFin = new DateTime(2026, 2, 20),
            DondeSeUsa = "APU-01",
            PrecioUnitario = 12.5m,
            Rendimiento = 3.2m,
            Total = 100m,
            ImporteTotal = 1250m,
        };

        foreach (int periodoId in periodoIds)
        {
            fila.CantidadesPorPeriodo[periodoId] = 10m;
            fila.AcumuladosPorPeriodo[periodoId] = 20m;
            fila.ImportesPorPeriodo[periodoId] = 125m;
            fila.ImportesAcumuladosPorPeriodo[periodoId] = 250m;
        }

        dto.Rows.Add(fila);
        return dto;
    }

    public static ColumnaProgramaInsumos Columna(
        string nombreInterno,
        string? nombre = null,
        bool visible = true,
        int orden = 0,
        int ancho = 100,
        string colorFondo = "#FFFFFF",
        string colorFuente = "#000000",
        AlineacionColumna alineacion = AlineacionColumna.Izquierda,
        int alineacionVertical = 1,
        string nombreFuente = "Segoe UI",
        int tamanoFuente = 9,
        bool negrita = false,
        bool cursiva = false,
        bool wrap = false)
        => new()
        {
            Nombre = nombre ?? nombreInterno,
            NombreInterno = nombreInterno,
            Visible = visible,
            Orden = orden,
            AnchoColumna = ancho,
            ColorFondo = colorFondo,
            ColorFuente = colorFuente,
            Alineacion = alineacion,
            AlineacionVertical = alineacionVertical,
            NombreFuente = nombreFuente,
            TamanoFuente = tamanoFuente,
            Negrita = negrita,
            Cursiva = cursiva,
            WrapTexto = wrap,
        };

    public static void AgregarColumnas(
        SOPROContext ctx,
        int proyectoId,
        params ColumnaProgramaInsumos[] columnas)
    {
        foreach (ColumnaProgramaInsumos columna in columnas)
        {
            columna.ProyectoId = proyectoId;
            ctx.ColumnasProgramaInsumos.Add(columna);
        }

        ctx.SaveChanges();
    }

    /// <summary>
    /// Reconstruye el grid con el DTO sintético y aplica la configuración
    /// persistida, igual que la carga real (ConstruirGrid → AplicarConfiguracionColumnas).
    /// </summary>
    public void Construir(
        ProgramaInsumosResultDto dto,
        ProgramaInsumoTipo tipo = ProgramaInsumoTipo.Materiales,
        string vista = "Cantidades")
    {
        SeleccionarVista(vista);
        Invocar("ConstruirGrid", dto, tipo);

        var configuracion = ColumnasProgramaInsumosHelper.ObtenerColumnas(Contexto, Proyecto.Id);
        EstablecerCampo("_columnasConfig", configuracion);
        Invocar("AplicarConfiguracionColumnas");
    }

    /// <summary>Ejecuta cambios manuales de columnas sin disparar persistencia ni recargas.</summary>
    public void SinPersistirColumnas(Action accion)
    {
        bool columnasPrevio = (bool)LeerCampo("_cargandoColumnas")!;
        bool splitterPrevio = (bool)LeerCampo("_splitterTrackingSuspended")!;
        EstablecerCampo("_cargandoColumnas", true);
        EstablecerCampo("_splitterTrackingSuspended", true);
        try
        {
            accion();
        }
        finally
        {
            EstablecerCampo("_cargandoColumnas", columnasPrevio);
            EstablecerCampo("_splitterTrackingSuspended", splitterPrevio);
        }
    }

    // ═════════════════════════ Capturas de estado ═════════════════════════

    public IReadOnlyDictionary<string, EstadoColumna> CapturarColumnas()
        => Grid.Columns.Cast<DataGridViewColumn>().ToDictionary(
            c => c.Name,
            c => new EstadoColumna(
                c.Name,
                (c.Tag as ColumnaProgramaInsumos)?.NombreInterno,
                c.HeaderText,
                c.Visible,
                c.Width,
                c.DisplayIndex,
                Argb(c.HeaderCell.Style.BackColor),
                Argb(c.HeaderCell.Style.ForeColor),
                FirmaFuente(c.HeaderCell.Style.Font),
                c.HeaderCell.Style.Alignment,
                c.HeaderCell.Style.WrapMode,
                Argb(c.DefaultCellStyle.BackColor),
                Argb(c.DefaultCellStyle.ForeColor),
                FirmaFuente(c.DefaultCellStyle.Font),
                c.DefaultCellStyle.Alignment,
                c.DefaultCellStyle.WrapMode));

    public string CapturarCuerpoGrid()
        => JsonSerializer.Serialize(new
        {
            Grid.SelectionMode,
            Grid.MultiSelect,
            Grid.EditMode,
            Grid.RowHeadersVisible,
            Grid.RowTemplate.Height,
            Grid.BackgroundColor,
            DefaultCellStyle = FirmaEstilo(Grid.DefaultCellStyle),
            AlternatingRowsDefaultCellStyle = FirmaEstilo(Grid.AlternatingRowsDefaultCellStyle),
        });

    public string CapturarTitulo()
    {
        var boton = BotonEditarTitulo();
        return JsonSerializer.Serialize(new
        {
            LblTitulo.Text,
            Font = FirmaFuente(LblTitulo.Font),
            ForeColor = Argb(LblTitulo.ForeColor),
            BackColor = Argb(LblTitulo.BackColor),
            Boton = boton?.Name,
            BotonPadre = boton?.Parent?.Name,
            BotonForeColor = Argb(boton?.ForeColor),
            BotonBackColor = Argb(boton?.BackColor),
            Botones = Form.Controls.Find(
                    "btnEditarTituloReporte_" + ReportTitleModuleKeys.ProgramaInsumos,
                    searchAllChildren: true)
                .OfType<Button>()
                .Count(),
        });
    }

    public Button? BotonEditarTitulo()
        => Form.Controls.Find(
                "btnEditarTituloReporte_" + ReportTitleModuleKeys.ProgramaInsumos,
                searchAllChildren: true)
            .OfType<Button>()
            .FirstOrDefault();

    public string CapturarGantt()
        => JsonSerializer.Serialize(new
        {
            TimelineCellWidth = Gantt.TimelineCellWidth,
            VisualSettings = new
            {
                Gantt.VisualSettings.FontFamilyName,
                Fuente = Gantt.VisualSettings.FontStyle.ToString(),
                Texto = Argb(Gantt.VisualSettings.TextColor),
                Contorno = Argb(Gantt.VisualSettings.OutlineColor),
                Barra = Argb(Gantt.VisualSettings.NormalBarColor),
                Critica = Argb(Gantt.VisualSettings.CriticalBarColor),
                Resumen = Argb(Gantt.VisualSettings.SummaryBarColor),
            },
            Gantt.SelectedActivityId,
            SplitterDistance = Split.SplitterDistance,
            Panel2Width = Split.Panel2.Width,
            PanelGanttPadre = PanelGantt.Parent?.Name,
            PanelGanttBackColor = Argb(PanelGantt.BackColor),
            LayoutPersistenceReady = (bool)LeerCampo("_layoutPersistenceReady")!,
            Layout = CapturarLayout(),
        });

    public static string CapturarLayout()
    {
        string path = RutaLayout();
        if (!File.Exists(path))
            return "<ausente>";

        var info = new FileInfo(path);
        byte[] contenido = File.ReadAllBytes(path);
        return $"{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Convert.ToHexString(SHA256.HashData(contenido))}";
    }

    /// <summary>Snapshot lógico de la base leído con un contexto NUEVO (sin tracker).</summary>
    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var columnas = lectura.ColumnasProgramaInsumos.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Nombre,
                c.NombreInterno,
                c.Visible,
                c.Orden,
                c.AnchoColumna,
                c.Alineacion,
                c.AlineacionVertical,
                c.NombreFuente,
                c.TamanoFuente,
                c.ColorFuente,
                c.ColorFondo,
                c.Negrita,
                c.Cursiva,
                c.WrapTexto,
                c.FechaModificacion,
            })
            .ToList();

        var celdas = lectura.FormatosCeldaReporte.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.TipoReporte,
                c.ClaveVista,
                c.ClaveFila,
                c.NombreColumna,
                c.Fuente,
                c.TamanoFuente,
                c.Negrita,
                c.Cursiva,
                c.ColorFuente,
                c.ColorFondo,
                c.AlineacionHorizontal,
                c.AlineacionVertical,
                c.Wrap,
                c.FormatoNumerico,
                c.FechaModificacion,
            })
            .ToList();

        var estilos = lectura.ConfiguracionesEstiloFilaReporte.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.TipoReporte,
                c.RolFila,
                c.Fuente,
                c.TamanoFuente,
                c.Negrita,
                c.Cursiva,
                c.ColorFuente,
                c.ColorFondo,
                c.AlineacionHorizontal,
                c.AlineacionVertical,
                c.Wrap,
                c.FormatoNumerico,
                c.FechaModificacion,
            })
            .ToList();

        return JsonSerializer.Serialize(new { Columnas = columnas, Celdas = celdas, Estilos = estilos });
    }

    public string CapturarSolicitudesDiferidas()
        => JsonSerializer.Serialize(new
        {
            Cargando = (bool)LeerCampo("_cargando")!,
            CargandoColumnas = (bool)LeerCampo("_cargandoColumnas")!,
            LayoutPersistenceReady = (bool)LeerCampo("_layoutPersistenceReady")!,
            ProgramaReloadPending = (bool)LeerCampo("_programaReloadPending")!,
            VisualRefreshPending = (bool)LeerCampo("_visualRefreshPending")!,
        });

    // ═════════════════════════ Infraestructura ═════════════════════════

    private void SeleccionarVista(string nombre)
    {
        var combo = ComboVista.ComboBox;
        var enumType = typeof(FormProgramaInsumos).GetNestedType(
            NombreEnumVista,
            BindingFlags.NonPublic)
            ?? throw new AssertFailedException($"No se encontró el enum {NombreEnumVista}.");

        combo.Items.Clear();
        foreach (object valor in Enum.GetValues(enumType))
            combo.Items.Add(valor);

        combo.SelectedItem = Enum.Parse(enumType, nombre);
    }

    private object? LeerCampo(string nombre)
        => Campo(nombre).GetValue(Form);

    private void EstablecerCampo(string nombre, object? valor)
        => Campo(nombre).SetValue(Form, valor);

    private static FieldInfo Campo(string nombre)
        => typeof(FormProgramaInsumos).GetField(
               nombre,
               BindingFlags.Instance | BindingFlags.NonPublic)
           ?? throw new AssertFailedException($"No se encontró el campo {nombre}.");

    private object? Invocar(string nombre, params object?[] argumentos)
    {
        MethodInfo metodo = typeof(FormProgramaInsumos).GetMethod(
            nombre,
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException($"No se encontró el método {nombre}.");

        try
        {
            return metodo.Invoke(Form, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static string RutaLayout()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SOPRO",
            "form-programa-insumos-layout.json");

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static void RestaurarProyectoGlobalFormato(Proyecto? proyecto)
        => typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, proyecto);

    private static Proyecto CrearProyecto(SOPROContext ctx)
    {
        Proyecto proyecto = new()
        {
            Nombre = "Proyecto tema programa de insumos",
            Descripcion = string.Empty,
            Ubicacion = string.Empty,
            Convocante = string.Empty,
            Contratista = string.Empty,
            ApoderadoLegal = string.Empty,
            FechaInicio = new DateTime(2026, 1, 1),
            FechaTermino = new DateTime(2026, 1, 31),
            PlazoEjecucion = 31,
            PorcentajeIndirectosCentral = 0m,
            PorcentajeIndirectosCampo = 0m,
            PorcentajeFinanciamiento = 0m,
            PorcentajeUtilidad = 0m,
            PorcentajeCargosAdicionales = 0m,
            PorcentajeIVA = 0m,
            DecimalesCantidad = 2,
            DecimalesImporte = 2,
            DecimalesPorcentaje = 4,
            FechaCreacion = new DateTime(2026, 1, 1),
            FechaModificacion = new DateTime(2026, 1, 1),
        };
        ctx.Proyectos.Add(proyecto);
        ctx.SaveChanges();
        return proyecto;
    }

    public static int? Argb(Color? color)
        => color is null || color.Value.IsEmpty ? null : color.Value.ToArgb();

    public static string? FirmaFuente(Font? fuente)
        => fuente == null ? null : $"{fuente.Name}|{fuente.Size}|{fuente.Style}|{fuente.GdiCharSet}";

    public static string FirmaEstilo(DataGridViewCellStyle estilo)
        => JsonSerializer.Serialize(new
        {
            BackColor = Argb(estilo.BackColor),
            ForeColor = Argb(estilo.ForeColor),
            SelectionBackColor = Argb(estilo.SelectionBackColor),
            SelectionForeColor = Argb(estilo.SelectionForeColor),
            Font = FirmaFuente(estilo.Font),
            Format = estilo.Format,
            Alignment = estilo.Alignment.ToString(),
            WrapMode = estilo.WrapMode.ToString(),
            Padding = estilo.Padding.ToString(),
        });

    public void Dispose()
    {
        Form.Dispose();
        Contexto.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);
        RestaurarProyectoGlobalFormato(_proyectoPrevio);

        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                if (Directory.Exists(_root))
                    Directory.Delete(_root, recursive: true);
                return;
            }
            catch (IOException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
        }
    }
}

internal sealed record EstadoColumna(
    string Nombre,
    string? Configuracion,
    string HeaderText,
    bool Visible,
    int Ancho,
    int DisplayIndex,
    int? HeaderBackColor,
    int? HeaderForeColor,
    string? HeaderFont,
    DataGridViewContentAlignment HeaderAlignment,
    DataGridViewTriState HeaderWrap,
    int? BodyBackColor,
    int? BodyForeColor,
    string? BodyFont,
    DataGridViewContentAlignment BodyAlignment,
    DataGridViewTriState BodyWrap);
