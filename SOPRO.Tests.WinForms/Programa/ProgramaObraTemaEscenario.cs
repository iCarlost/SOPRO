using System;
using System.Collections.Generic;
using System.ComponentModel;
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
using SOPRO.Application.DTOs.Programacion;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Models;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Escenario de los tests de tema del Programa de Obra (issue #227): proyecto
/// SQLite temporal, paleta activa por preset, título editable/overlay de
/// celda/rol persistidos y restauración del estado global del proceso (paleta y
/// proyecto actual de <see cref="FormatoHelper"/>).
///
/// El formulario se construye REAL pero NO se muestra y NO dispara su
/// <c>Load</c>: el Load lee/escribe el layout en <c>%LOCALAPPDATA%</c> y
/// reconstruye el programa. El constructor crea las filas por defecto de
/// configuración de columnas, así que las capturas baseline se toman DESPUÉS de
/// construirlo. Los handlers de combo/selección se suspenden con
/// <c>_cargando</c>.
///
/// El lane de producto puede no estar fusionado todavía: las costuras del tema se
/// localizan por reflexión (mismo patrón que el escenario de Presupuesto) y los
/// tests quedan <c>Inconclusive</c> si no existen; nunca se simula el tema.
/// </summary>
internal sealed class ProgramaObraTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaProgramaObra",
        "AplicarTemaFormulario",
    };

    private static readonly string[] NombresMetodoTemaGrids =
    {
        "AplicarTemaGrids",
        "AplicarTemaGrid",
        "AplicarTemaAGrids",
        "AplicarTemaGrillas",
    };

    private static readonly string[] NombresMetodoColorFondoEncabezado =
    {
        "ColorFondoEncabezadoTema",
        "ColorFondoEncabezado",
        "ColorEncabezadoFondoTema",
    };

    private static readonly string[] NombresMetodoColorFuenteEncabezado =
    {
        "ColorFuenteEncabezadoTema",
        "ColorFuenteEncabezado",
        "ColorEncabezadoFuenteTema",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public ProgramaObraTemaEscenario(
        SoproTemaPreset preset,
        Action<SOPROContext, int>? preparar = null)
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_programa_obra_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        SOPROContext? contexto = null;
        FormProgramaObra? form = null;
        try
        {
            LayoutAntes = CapturarLayout();

            DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
            contexto = new SOPROContext(DbPath);
            Contexto = contexto;
            Contexto.Database.EnsureDeleted();
            Contexto.Database.EnsureCreated();

            Proyecto = CrearProyecto(Contexto);

            // Título editable con valores propios: el helper lo aplica al label;
            // el tema no debe poseerlo ni repintarlo.
            new ConfiguracionTituloReporteService(Contexto).Guardar(
                Proyecto.Id,
                ReportTitleModuleKeys.ProgramaObra,
                "PROGRAMA EDITABLE",
                "Consolas",
                20f,
                negrita: true,
                cursiva: true,
                "#FFCC00");

            // Overlay de celda y estilos de rol: el tema no debe tocarlos.
            SembrarFormatoPersistido(Contexto, Proyecto.Id);

            preparar?.Invoke(Contexto, Proyecto.Id);
            Contexto.ChangeTracker.Clear();

            form = new FormProgramaObra(Contexto, Proyecto);
            Form = form;

            // Sin Load no hay carga real: se suspenden las solicitudes diferidas
            // (selección/detalle/Gantt) durante toda la vida del escenario.
            EstablecerCampo("_cargando", true);
            EstablecerCampo("_layoutPersistenceReady", false);
            EstablecerCampo("_aplicandoLayoutPersistido", false);
        }
        catch
        {
            form?.Dispose();
            contexto?.Dispose();
            SoproTheme.InitializePalette(_presetPrevio);
            RestaurarProyectoGlobalFormato(_proyectoGlobalPrevio);
            throw;
        }
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormProgramaObra Form { get; }

    public string LayoutAntes { get; }

    public DataGridView GridActividades => Form.GridPrincipal;

    public DataGridView GridPeriodos => (DataGridView)Buscar("dgvPeriodos");

    public DataGridView GridDistribucion => (DataGridView)Buscar("dgvDistribucion");

    public DataGridView GridDependencias => (DataGridView)Buscar("dgvDependencias");

    public DataGridView GridCurvaS
        => (DataGridView)(LeerCampo("_dgvCurvaS")
           ?? throw new AssertFailedException("No se encontró _dgvCurvaS."));

    public IReadOnlyList<DataGridView> Grids
        => new[] { GridActividades, GridPeriodos, GridDistribucion, GridDependencias, GridCurvaS };

    public Panel PanelTop => (Panel)Buscar("panelTop");

    public ToolStrip Toolbar => (ToolStrip)Buscar("toolPrograma");

    public Label LblTitulo => (Label)Buscar("lblTitulo");

    public Label LblSubtitulo => (Label)Buscar("lblSubtitulo");

    public Label LblEstado => (Label)Buscar("lblEstado");

    public SplitContainer SplitPrincipal => (SplitContainer)Buscar("splitPrincipal");

    public SplitContainer SplitActividadesGantt => (SplitContainer)Buscar("splitActividadesGantt");

    public TabControl TabPrograma => (TabControl)Buscar("tabPrograma");

    public Label LblCurvaResumen
        => (Label)(LeerCampo("_lblCurvaResumen")
           ?? throw new AssertFailedException("No se encontró _lblCurvaResumen."));

    public GanttTimelineControl Gantt
        => (GanttTimelineControl)(LeerCampo("_ganttControl")
           ?? throw new AssertFailedException("No se encontró _ganttControl."));

    public ToolStripComboBox ComboTipoPeriodo => Combo("cmbTipoPeriodo");

    public ToolStripComboBox ComboVistaCurva => Combo("cmbVistaCurva");

    public ToolStripComboBox ComboPieGantt => Combo("cmbPieGantt");

    public ToolStripComboBox ComboEtiquetaSegmentoGantt => Combo("cmbEtiquetaSegmentoGantt");

    public IReadOnlyList<ToolStripComboBox> Combos
        => new[] { ComboTipoPeriodo, ComboVistaCurva, ComboPieGantt, ComboEtiquetaSegmentoGantt };

    public IReadOnlyList<ChromeFlotanteHost> Hosts
        => Form.Controls.OfType<ChromeFlotanteHost>().ToList();

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    public Button? BotonEditarTitulo()
        => Form.Controls.Find(
                "btnEditarTituloReporte_" + ReportTitleModuleKeys.ProgramaObra,
                searchAllChildren: true)
            .OfType<Button>()
            .FirstOrDefault();

    // ═════════════════════════ Costuras del tema ═════════════════════════

    public static bool TemaDisponible => MetodoTema() != null;

    public static bool TemaGridsDisponible => MetodoTemaGrids() != null || MetodoTema() != null;

    public static bool EncabezadoTemaDisponible
        => MetodoColorFondoEncabezado() != null && MetodoColorFuenteEncabezado() != null;

    public static MethodInfo? MetodoTema()
        => BuscarMetodo(typeof(FormProgramaObra), NombresMetodoTema);

    public static MethodInfo? MetodoTemaGrids()
        => BuscarMetodo(typeof(FormProgramaObra), NombresMetodoTemaGrids);

    public static MethodInfo? MetodoColorFondoEncabezado()
        => BuscarMetodo(typeof(FormProgramaObra), NombresMetodoColorFondoEncabezado);

    public static MethodInfo? MetodoColorFuenteEncabezado()
        => BuscarMetodo(typeof(FormProgramaObra), NombresMetodoColorFuenteEncabezado);

    /// <summary>Aplica chrome y rejilla con la ruta real del producto.</summary>
    public void AplicarTema()
    {
        MethodInfo metodo = MetodoTema()
            ?? throw new AssertInconclusiveException(
                "El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Invocar(metodo);

        MethodInfo? grids = MetodoTemaGrids();
        if (grids != null)
            Invocar(grids);
    }

    /// <summary>Aplica sólo el chrome de rejilla (o el tema completo si es la única costura).</summary>
    public void AplicarTemaGrids()
    {
        MethodInfo? grids = MetodoTemaGrids();
        if (grids != null)
        {
            Invocar(grids);
            return;
        }

        AplicarTema();
    }

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static Color ColorFondoEncabezadoTema(string? colorHtml)
        => (Color)InvocarEstatico(
            MetodoColorFondoEncabezado()
                ?? throw new AssertInconclusiveException(
                    "El lane de producto todavía no expone ColorFondoEncabezadoTema()."),
            colorHtml)!;

    public static Color ColorFuenteEncabezadoTema(string? colorHtml)
        => (Color)InvocarEstatico(
            MetodoColorFuenteEncabezado()
                ?? throw new AssertInconclusiveException(
                    "El lane de producto todavía no expone ColorFuenteEncabezadoTema()."),
            colorHtml)!;

    // ═════════════════════════ Costuras existentes ═════════════════════════

    public void AplicarConfiguracionColumnas() => Invocar("AplicarConfiguracionColumnas");

    public void ReconfigurarCurvaS() => Invocar("ConfigurarGridCurvaS");

    public void AplicarVistaCurvaS() => Invocar("AplicarVistaCurvaS");

    public object? CapturarSnapshotReporte()
        => Invocar("ConstruirSnapshotProgramaObra", "Programa de Obra tema");

    /// <summary>
    /// Publica filas sintéticas Resumen/Actividad en el grid REAL y ejecuta el
    /// formateo de filas del producto. No carga programa ni toca la base.
    /// </summary>
    public void PrepararFilasActividades()
    {
        var filas = new BindingList<ActivityGridRowDto>
        {
            new()
            {
                Id = 1,
                Clave = "A-01",
                Descripcion = "Agrupador de tema",
                EsResumen = true,
                Nivel = 0,
                Orden = 1,
            },
            new()
            {
                Id = 2,
                Clave = "A-02",
                Descripcion = "Actividad de tema",
                EsResumen = false,
                Nivel = 1,
                Orden = 2,
            },
        };

        EstablecerCampo("_actividades", filas);
        GridActividades.DataSource = filas;
        Invocar("FormatearGridActividades");
    }

    /// <summary>
    /// Prepara la Curva S viva (filas + resumen) y deja la vista financiera
    /// seleccionada, SIN disparar Load ni persistencia de layout.
    /// </summary>
    public void PrepararCurvaS(bool soloFinanciera = true)
    {
        var filas = new BindingList<CurvaSRowDto>
        {
            CrearFilaCurva(1, "Ene", porcentajeFisico: 25m, porcentajeFinanciero: 20m),
            CrearFilaCurva(2, "Feb", porcentajeFisico: 60m, porcentajeFinanciero: 55m),
        };

        EstablecerCampo("_curvaS", filas);
        LblCurvaResumen.Text = "Curva S tema: 2 periodos, físico 60, financiero 55.";

        if (soloFinanciera)
            ComboVistaCurva.ComboBox.SelectedIndex = 1; // Financiera

        // La vista/persistencia no corre por el handler (está suspendida).
        Invocar("ConfigurarGridCurvaS");

        if (soloFinanciera)
            Invocar("AplicarVistaCurvaS");
    }

    public static CurvaSRowDto CrearFilaCurva(
        int numero,
        string etiqueta,
        decimal porcentajeFisico,
        decimal porcentajeFinanciero)
        => new()
        {
            NumeroPeriodo = numero,
            Etiqueta = etiqueta,
            FechaInicio = new DateTime(2026, numero, 1),
            FechaFin = new DateTime(2026, numero, 28),
            CantidadPeriodo = 10m * numero,
            CantidadAcumulada = 10m * numero,
            PorcentajeFisicoPeriodo = porcentajeFisico,
            PorcentajeFisicoAcumulado = porcentajeFisico,
            ImportePeriodo = 100m * numero,
            ImporteAcumulado = 100m * numero,
            PorcentajePeriodo = porcentajeFinanciero,
            PorcentajeAcumulado = porcentajeFinanciero,
        };

    // ═════════════════════════ Capturas de estado ═════════════════════════

    public IReadOnlyDictionary<string, EstadoColumnaPrograma> CapturarColumnas()
        => GridActividades.Columns.Cast<DataGridViewColumn>().ToDictionary(
            c => c.Name,
            c => new EstadoColumnaPrograma(
                c.Name,
                (c.Tag as ColumnaProgramaObra)?.NombreInterno,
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
                c.DefaultCellStyle.WrapMode,
                FirmaTag(c.Tag)));

    public static string CapturarCuerpoGrid(DataGridView grid)
        => JsonSerializer.Serialize(new
        {
            grid.SelectionMode,
            grid.MultiSelect,
            grid.EditMode,
            grid.RowHeadersVisible,
            grid.RowHeadersWidth,
            grid.RowTemplate.Height,
            grid.BackgroundColor,
            DefaultCellStyle = FirmaEstilo(grid.DefaultCellStyle),
            AlternatingRowsDefaultCellStyle = FirmaEstilo(grid.AlternatingRowsDefaultCellStyle),
        });

    public string CapturarCombosEstructurales()
        => JsonSerializer.Serialize(Combos.Select(c => new
        {
            c.Name,
            Items = c.ComboBox.Items.Cast<object?>().Select(i => i?.ToString()).ToList(),
            c.ComboBox.SelectedIndex,
            SelectedItem = c.ComboBox.SelectedItem?.ToString(),
            SelectedValue = c.ComboBox.SelectedValue?.ToString(),
            c.ComboBox.Visible,
            c.ComboBox.Enabled,
            DropDownStyle = c.ComboBox.DropDownStyle.ToString(),
        }));

    public string CapturarEstado()
        => JsonSerializer.Serialize(new
        {
            LblEstado.Text,
            BorderStyle = LblEstado.BorderStyle.ToString(),
            LblEstado.Dock,
            LblEstado.Bounds,
            LblEstado.Padding,
            TextAlign = LblEstado.TextAlign.ToString(),
            LblEstado.AutoSize,
            LblEstado.MinimumSize,
            LblEstado.MaximumSize,
        });

    public string CapturarTitulo()
    {
        Button? boton = BotonEditarTitulo();
        return JsonSerializer.Serialize(new
        {
            LblTitulo.Text,
            Font = FirmaFuente(LblTitulo.Font),
            ForeColor = LblTitulo.ForeColor.ToArgb(),
            BackColor = LblTitulo.BackColor.ToArgb(),
            LblTitulo.Bounds,
            Boton = boton?.Name,
            BotonPadre = boton?.Parent?.Name,
            BotonForeColor = boton?.ForeColor.ToArgb(),
            BotonBackColor = boton?.BackColor.ToArgb(),
            BotonBounds = boton?.Bounds,
            Botones = Form.Controls.Find(
                    "btnEditarTituloReporte_" + ReportTitleModuleKeys.ProgramaObra,
                    searchAllChildren: true)
                .OfType<Button>()
                .Count(),
        });
    }

    public string CapturarGantt()
        => JsonSerializer.Serialize(new
        {
            TimelineCellWidth = Gantt.TimelineCellWidth,
            FooterDisplayMode = Gantt.FooterDisplayMode.ToString(),
            SegmentLabelPosition = Gantt.SegmentLabelPosition.ToString(),
            Gantt.SelectedActivityId,
            VisualSettings = new
            {
                Gantt.VisualSettings.FontFamilyName,
                Fuente = Gantt.VisualSettings.FontStyle.ToString(),
                Texto = Gantt.VisualSettings.TextColor.ToArgb(),
                Contorno = Gantt.VisualSettings.OutlineColor.ToArgb(),
                Barra = Gantt.VisualSettings.NormalBarColor.ToArgb(),
                Critica = Gantt.VisualSettings.CriticalBarColor.ToArgb(),
                Resumen = Gantt.VisualSettings.SummaryBarColor.ToArgb(),
            },
            SplitPrincipal = SplitPrincipal.SplitterDistance,
            SplitPrincipalPanel2Collapsed = SplitPrincipal.Panel2Collapsed,
            SplitPrincipalPanel2Height = SplitPrincipal.Panel2.Height,
            SplitActividades = SplitActividadesGantt.SplitterDistance,
            SplitActividadesPanel2Width = SplitActividadesGantt.Panel2.Width,
            TabSeleccionada = TabPrograma.SelectedIndex,
            FormClientSize = Form.ClientSize,
            Layout = CapturarLayout(),
        });

    public string CapturarCurvaS()
        => JsonSerializer.Serialize(new
        {
            Columnas = GridCurvaS.Columns.Cast<DataGridViewColumn>()
                .Select(c => new { c.Name, c.Visible, c.Width })
                .ToList(),
            Filas = ((IEnumerable<CurvaSRowDto>)(LeerCampo("_curvaS") ?? Array.Empty<CurvaSRowDto>()))
                .Select(f => new
                {
                    f.NumeroPeriodo,
                    f.Etiqueta,
                    f.FechaInicio,
                    f.FechaFin,
                    f.CantidadPeriodo,
                    f.CantidadAcumulada,
                    f.PorcentajeFisicoPeriodo,
                    f.PorcentajeFisicoAcumulado,
                    f.ImportePeriodo,
                    f.ImporteAcumulado,
                    f.PorcentajePeriodo,
                    f.PorcentajeAcumulado,
                })
                .ToList(),
            Resumen = LblCurvaResumen.Text,
            ChartSize = LeerCampo("_picCurvaS") is Control chart ? chart.Size : Size.Empty,
        });

    public string CapturarSolicitudesDiferidas()
        => JsonSerializer.Serialize(new
        {
            Cargando = (bool)LeerCampo("_cargando")!,
            CargandoColumnas = (bool)LeerCampo("_cargandoColumnas")!,
            LayoutPersistenceReady = (bool)LeerCampo("_layoutPersistenceReady")!,
            AplicandoLayoutPersistido = (bool)LeerCampo("_aplicandoLayoutPersistido")!,
            CurvaSRedrawPending = (bool)LeerCampo("_curvaSRedrawPending")!,
            DetalleSeleccionRefreshPending = (bool)LeerCampo("_detalleSeleccionRefreshPending")!,
            VisualProgramRefreshPending = (bool)LeerCampo("_visualProgramRefreshPending")!,
            DetalleSeleccionDeferred = (bool)LeerCampo("_detalleSeleccionDeferred")!,
        });

    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var columnas = lectura.ColumnasProgramaObra.AsNoTracking()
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
                c.FormatoNumerico,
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

        var estilosFila = lectura.ConfiguracionesEstiloFilaReporte.AsNoTracking()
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

        var titulos = lectura.ConfiguracionesTituloReporte.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Modulo,
                c.TextoTitulo,
                c.NombreFuente,
                c.TamanoFuente,
                c.Negrita,
                c.Cursiva,
                c.ColorTexto,
            })
            .ToList();

        var proyecto = lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => new
            {
                p.Id,
                p.Nombre,
                p.DecimalesCantidad,
                p.DecimalesImporte,
                p.DecimalesPorcentaje,
                p.FechaModificacion,
            })
            .Single();

        return JsonSerializer.Serialize(new
        {
            Proyecto = proyecto,
            Columnas = columnas,
            Celdas = celdas,
            EstilosFila = estilosFila,
            Titulos = titulos,
        });
    }

    public static string CapturarLayout()
    {
        string path = RutaLayout();
        if (!File.Exists(path))
            return "<ausente>";

        var info = new FileInfo(path);
        byte[] contenido = File.ReadAllBytes(path);
        return $"{info.Length}|{info.LastWriteTimeUtc.Ticks}|{Convert.ToHexString(SHA256.HashData(contenido))}";
    }

    // ═════════════════════════ Siembra ═════════════════════════

    public static void SembrarFormatoPersistido(SOPROContext ctx, int proyectoId)
    {
        var formato = new FormatoReporteService(ctx);
        formato.UpsertCelda(
            proyectoId,
            FormProgramaObra.FormatoTipoReporte,
            FormProgramaObra.FormatoVista,
            "ACT:7",
            "colImporte",
            new ReportStyleOverlay(
                Negrita: true,
                ColorFondo: "#112233",
                ColorFuente: "#DDEEFF",
                Wrap: true));

        formato.UpsertEstiloFila(
            proyectoId,
            FormProgramaObra.FormatoTipoReporte,
            RolFilaReporte.Resumen,
            new ReportStyleOverlay(ColorFondo: "#EEDDCC", Negrita: true, Cursiva: true));

        formato.UpsertEstiloFila(
            proyectoId,
            FormProgramaObra.FormatoTipoReporte,
            RolFilaReporte.Concepto,
            new ReportStyleOverlay(ColorFondo: "#FEFEFE", Negrita: false));
    }

    public static void AgregarColumnas(
        SOPROContext ctx,
        int proyectoId,
        params ColumnaProgramaObra[] columnas)
    {
        foreach (ColumnaProgramaObra columna in columnas)
        {
            columna.ProyectoId = proyectoId;
            ctx.ColumnasProgramaObra.Add(columna);
        }

        ctx.SaveChanges();
    }

    /// <summary>
    /// Configuración real de actividades con columnas visibles/ocultas, orden,
    /// ancho, texto, fuente, alineación, wrap y colores centinela/explícitos/casi.
    /// </summary>
    public static void SembrarColumnasMixtas(SOPROContext ctx, int proyectoId)
    {
        var columnas = ColumnasProgramaObraHelper.ColumnasPredeterminadas(proyectoId);

        Configurar(columnas, "colOrden",
            nombre: "Orden tema",
            visible: true,
            orden: 2,
            ancho: 61,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Centro,
            nombreFuente: "Consolas",
            tamanoFuente: 11,
            negrita: true,
            cursiva: true,
            wrap: true);

        Configurar(columnas, "colClave",
            nombre: "Clave tema",
            visible: true,
            orden: 1,
            ancho: 111,
            colorFondo: "#336699",
            colorFuente: "#FFEEDD",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colDescripcion",
            nombre: "Descripción tema",
            visible: true,
            orden: 3,
            ancho: 241,
            colorFondo: "#FFFEFE",
            colorFuente: "#010101",
            alineacion: AlineacionColumna.Izquierda,
            nombreFuente: "Arial",
            tamanoFuente: 10,
            negrita: false,
            cursiva: false,
            wrap: true);

        Configurar(columnas, "colUnidad",
            nombre: "Unidad tema",
            visible: false,
            orden: 4,
            ancho: 71,
            colorFondo: "#551122",
            colorFuente: "#AABBCC",
            alineacion: AlineacionColumna.Centro,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colPredecesora",
            nombre: "Predecesora tema",
            visible: false,
            orden: 5,
            ancho: 141,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Izquierda,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colCantidad",
            nombre: "Cantidad tema",
            visible: true,
            orden: 6,
            ancho: 91,
            colorFondo: "#123456",
            colorFuente: "#FEDCBA",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colFechaInicio",
            nombre: "Inicio tema",
            visible: true,
            orden: 7,
            ancho: 96,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Centro,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colFechaFin",
            nombre: "Fin tema",
            visible: true,
            orden: 8,
            ancho: 96,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Centro,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colDuracionDias",
            nombre: "Días tema",
            visible: true,
            orden: 9,
            ancho: 91,
            colorFondo: "#FFFEFE",
            colorFuente: "#010101",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colRendimientoDiario",
            nombre: "Rendimiento tema",
            visible: false,
            orden: 10,
            ancho: 96,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colFrentes",
            nombre: "Frentes tema",
            visible: true,
            orden: 11,
            ancho: 71,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colPrecioUnitario",
            nombre: "P.U. tema",
            visible: true,
            orden: 12,
            ancho: 91,
            colorFondo: "#336699",
            colorFuente: "#FFEEDD",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colImporte",
            nombre: "Importe tema",
            visible: true,
            orden: 13,
            ancho: 106,
            colorFondo: "#FFFFFF",
            colorFuente: "#000000",
            alineacion: AlineacionColumna.Derecha,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        Configurar(columnas, "colRutaCritica",
            nombre: "Crítica tema",
            visible: true,
            orden: 14,
            ancho: 71,
            colorFondo: "#551122",
            colorFuente: "#AABBCC",
            alineacion: AlineacionColumna.Centro,
            nombreFuente: "Segoe UI",
            tamanoFuente: 9,
            negrita: false,
            cursiva: false,
            wrap: false);

        AgregarColumnas(ctx, proyectoId, columnas.ToArray());
    }

    public static void SembrarColumnasTodasOcultas(SOPROContext ctx, int proyectoId)
    {
        var columnas = ColumnasProgramaObraHelper.ColumnasPredeterminadas(proyectoId);
        foreach (ColumnaProgramaObra columna in columnas)
            columna.Visible = false;

        AgregarColumnas(ctx, proyectoId, columnas.ToArray());
    }

    private static void Configurar(
        List<ColumnaProgramaObra> columnas,
        string nombreInterno,
        string nombre,
        bool visible,
        int orden,
        int ancho,
        string colorFondo,
        string colorFuente,
        AlineacionColumna alineacion,
        string nombreFuente,
        int tamanoFuente,
        bool negrita,
        bool cursiva,
        bool wrap)
    {
        ColumnaProgramaObra columna = columnas.Single(c => c.NombreInterno == nombreInterno);
        columna.Nombre = nombre;
        columna.Visible = visible;
        columna.Orden = orden;
        columna.AnchoColumna = ancho;
        columna.ColorFondo = colorFondo;
        columna.ColorFuente = colorFuente;
        columna.Alineacion = alineacion;
        columna.NombreFuente = nombreFuente;
        columna.TamanoFuente = tamanoFuente;
        columna.Negrita = negrita;
        columna.Cursiva = cursiva;
        columna.WrapTexto = wrap;
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private ToolStripComboBox Combo(string nombre)
        => Toolbar.Items[nombre] as ToolStripComboBox
           ?? throw new AssertFailedException($"No se encontró el combo '{nombre}'.");

    private static MethodInfo? BuscarMetodo(Type tipo, IEnumerable<string> nombres)
    {
        foreach (string nombre in nombres)
        {
            MethodInfo? metodo = tipo.GetMethod(
                nombre,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            if (metodo != null)
                return metodo;
        }

        return null;
    }

    private object? Invocar(MethodInfo metodo, params object?[]? argumentos)
    {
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

    private static object? InvocarEstatico(MethodInfo metodo, params object?[]? argumentos)
    {
        try
        {
            return metodo.Invoke(null, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private object? Invocar(string nombre, params object?[]? argumentos)
    {
        MethodInfo metodo = typeof(FormProgramaObra).GetMethod(
                nombre,
                BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException($"No se encontró el método {nombre}.");

        return Invocar(metodo, argumentos);
    }

    private object? LeerCampo(string nombre)
        => Campo(nombre).GetValue(Form);

    private void EstablecerCampo(string nombre, object? valor)
        => Campo(nombre).SetValue(Form, valor);

    private static FieldInfo Campo(string nombre)
        => typeof(FormProgramaObra).GetField(
               nombre,
               BindingFlags.Instance | BindingFlags.NonPublic)
           ?? throw new AssertFailedException($"No se encontró el campo {nombre}.");

    private static string RutaLayout()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SOPRO",
            "form-programa-obra-layout.json");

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
            Nombre = "Proyecto tema programa de obra",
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

    private static string FirmaTag(object? tag)
        => tag is ColumnaProgramaObra c
            ? JsonSerializer.Serialize(new
            {
                c.Id,
                c.ProyectoId,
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
                c.FormatoNumerico,
                c.FechaModificacion,
            })
            : tag?.GetType().FullName ?? "<null>";

    private void DesuscribirEventoDecimales()
    {
        FieldInfo? campo = typeof(FormDatosProyecto).GetField(
            "DecimalesActualizados",
            BindingFlags.Static | BindingFlags.NonPublic);
        MethodInfo? metodo = typeof(FormProgramaObra).GetMethod(
            "OnDecimalesActualizados",
            BindingFlags.Instance | BindingFlags.NonPublic);

        if (campo == null || metodo == null) return;

        if (campo.GetValue(null) is EventHandler actual)
        {
            EventHandler manejador = (EventHandler)Delegate.CreateDelegate(
                typeof(EventHandler), Form, metodo);
            campo.SetValue(null, Delegate.Remove(actual, manejador));
        }
    }

    public void Dispose()
    {
        DesuscribirEventoDecimales();

        try
        {
            Form.Close();
        }
        catch
        {
        }

        Form.Dispose();
        Contexto.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);
        RestaurarProyectoGlobalFormato(_proyectoGlobalPrevio);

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

internal sealed record EstadoColumnaPrograma(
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
    DataGridViewTriState BodyWrap,
    string Tag);
