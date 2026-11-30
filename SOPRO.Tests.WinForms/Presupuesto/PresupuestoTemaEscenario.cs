using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Escenario compartido de los tests de tema de Presupuesto (issue #223):
/// proyecto SQLite temporal, paleta activa por preset, título editable con
/// valores propios, overlay de celda y override de rol persistidos antes de
/// construir el formulario real.
///
/// NO muestra la ventana: <see cref="Form.CreateControl"/> + layout ejecutan el
/// constructor completo (incluido el tema) sin abrir una ventana visible ni un
/// diálogo modal. Restaura la paleta del proceso y el proyecto global de
/// <see cref="FormatoHelper"/> al liberar.
/// </summary>
internal sealed class PresupuestoTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    public const string TituloPersonalizado = "PRESUPUESTO EDITABLE";
    public const string FuenteTituloPersonalizada = "Consolas";
    public const float TamanoTituloPersonalizado = 20f;
    public const string ColorTituloPersonalizado = "#FFCC00";

    public const string ColumnaCeldaOverlay = "Importe";
    public const string ColorRolConcepto = "#EEDDCC";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaPresupuesto",
        "AplicarTemaFormulario",
    };

    private static readonly string[] NombresMetodoTemaGrids =
    {
        "AplicarTemaGrids",
        "AplicarTemaGrid",
        "AplicarTemaAGrids",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public PresupuestoTemaEscenario(
        SoproTemaPreset preset,
        bool configurarTitulo = true,
        Action<SOPROContext, int>? preparar = null)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_presupuesto_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto, $"Proyecto tema presupuesto {preset}");
        Concepto = AgregarConcepto(Contexto, Proyecto.Id);
        ClaveFilaOverlay = ClaveFilaReporte.Concepto(Concepto.Id);

        if (configurarTitulo)
        {
            new ConfiguracionTituloReporteService(Contexto).Guardar(
                Proyecto.Id,
                ReportTitleModuleKeys.Presupuesto,
                TituloPersonalizado,
                FuenteTituloPersonalizada,
                TamanoTituloPersonalizado,
                negrita: true,
                cursiva: true,
                ColorTituloPersonalizado);
        }

        // Overlay de celda y override semántico de rol: los consume la cascada
        // de formato del grid; el tema no debe tocarlos.
        var formato = new FormatoReporteService(Contexto);
        formato.UpsertCelda(
            Proyecto.Id,
            FormPresupuesto.FormatoTipoReporte,
            FormPresupuesto.FormatoVistaPresupuesto,
            ClaveFilaOverlay,
            ColumnaCeldaOverlay,
            new SOPRO.Application.Models.Reporting.ReportColumns.ReportStyleOverlay(
                Negrita: true,
                ColorFondo: "#112233",
                ColorFuente: "#DDEEFF",
                Wrap: true));
        formato.UpsertEstiloFila(
            Proyecto.Id,
            FormPresupuesto.FormatoTipoReporte,
            RolFilaReporte.Concepto,
            new SOPRO.Application.Models.Reporting.ReportColumns.ReportStyleOverlay(
                ColorFondo: ColorRolConcepto,
                Cursiva: true));

        preparar?.Invoke(Contexto, Proyecto.Id);
        Contexto.ChangeTracker.Clear();

        var workspace = new ProjectWorkspaceService(
            Path.Combine(_root, "sopro"), Path.Combine(_root, "local"));
        Form = new FormPresupuesto(Contexto, Proyecto, workspace);
        Form.CreateControl();
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public ConceptoPresupuesto Concepto { get; }

    public string ClaveFilaOverlay { get; }

    public string DbPath { get; }

    public FormPresupuesto Form { get; }

    public DataGridView Grid => Form.GridPrincipal;

    public Control PanelTop => BuscarRequerido("panelTop");

    public Control PanelToolbar => BuscarRequerido("panelToolbar");

    public Control WorkspaceToolbar => BuscarRequerido("workspaceToolbar");

    public Control Status => BuscarRequerido("statusStrip");

    public Control Split => Form.SplitWorkspace;

    public Control PanelMatrices => BuscarRequerido("panelMatrices");

    public Label LblTitulo => (Label)BuscarRequerido("lblTitulo");

    public Label LblProyecto => (Label)BuscarRequerido("lblProyecto");

    public ToolStripButton BtnCerrar => ((ToolStrip)PanelToolbar).Items
        .OfType<ToolStripButton>()
        .Single(i => string.Equals(i.Name, "btnCerrar", StringComparison.Ordinal));

    public Control? Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault();

    public Control BuscarRequerido(string nombre)
        => Buscar(nombre) ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    public static bool TemaDisponible => MetodoTema() != null;

    /// <summary>
    /// Invoca la ruta pública/privada real del tema. Si el lane de producto aún
    /// no expone el método, el test queda Inconclusive (no se simula el tema).
    /// </summary>
    public void AplicarTema()
    {
        MethodInfo metodo = MetodoTema()
            ?? throw new AssertInconclusiveException(
                "El lane de producto todavía no expone AplicarTema() en FormPresupuesto.");

        Invocar(metodo);

        MethodInfo? grids = MetodoTemaGrids();
        if (grids != null)
            Invocar(grids);
    }

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static MethodInfo? MetodoTema()
        => BuscarMetodo(NombresMetodoTema);

    public static MethodInfo? MetodoTemaGrids()
        => BuscarMetodo(NombresMetodoTemaGrids);

    private static MethodInfo? BuscarMetodo(IEnumerable<string> nombres)
    {
        foreach (string nombre in nombres)
        {
            MethodInfo? metodo = typeof(FormPresupuesto).GetMethod(
                nombre,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            if (metodo != null)
                return metodo;
        }

        return null;
    }

    private void Invocar(MethodInfo metodo)
    {
        try
        {
            metodo.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ═════════════════════════ Capturas de estado ═════════════════════════

    public IReadOnlyList<EstadoColumnaGrid> CapturarColumnas()
        => Grid.Columns.Cast<DataGridViewColumn>()
            .Select(c => new EstadoColumnaGrid(
                c.Name,
                FirmaColumna(c),
                c.Tag,
                c.Tag?.GetType().FullName))
            .ToList();

    private static string FirmaColumna(DataGridViewColumn c)
        => JsonSerializer.Serialize(new
        {
            c.Name,
            c.HeaderText,
            c.Visible,
            c.Width,
            c.DisplayIndex,
            c.ReadOnly,
            c.Frozen,
            c.MinimumWidth,
            SortMode = c.SortMode.ToString(),
            AutoSizeMode = c.AutoSizeMode.ToString(),
            Tipo = c.GetType().FullName,
            ValueType = c.ValueType?.FullName,
            CellTemplate = c.CellTemplate?.GetType().FullName,
            DefaultCellStyle = FirmaEstilo(c.DefaultCellStyle),
            HeaderCellStyle = FirmaEstilo(c.HeaderCell.Style),
            Tag = FirmaTag(c.Tag),
        });

    private static string FirmaEstilo(DataGridViewCellStyle estilo)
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

    private static string? FirmaFuente(Font? fuente)
        => fuente == null ? null : $"{fuente.Name}|{fuente.Size}|{fuente.Style}|{fuente.GdiCharSet}";

    private static int? Argb(Color color)
        => color.IsEmpty ? null : color.ToArgb();

    private static string FirmaTag(object? tag)
        => tag switch
        {
            ColumnaPersonalizada c => JsonSerializer.Serialize(new
            {
                c.Id,
                c.ProyectoId,
                c.Nombre,
                c.NombreInterno,
                c.TipoColumna,
                c.TipoDato,
                c.Formula,
                c.Visible,
                c.Imprimible,
                c.AnchoColumna,
                c.Orden,
                c.Totalizar,
                c.CondicionTotalizacion,
                c.FormatoNumerico,
                c.FormatoFecha,
                c.Alineacion,
                c.NombreFuente,
                c.TamanoFuente,
                c.ColorFuente,
                c.ColorFondo,
                c.Negrita,
                c.Cursiva,
                c.WrapTexto,
                c.AlineacionVertical,
                c.FechaCreacion,
                c.FechaModificacion,
            }),
            null => "<null>",
            _ => tag.GetType().FullName ?? "<desconocido>",
        };

    /// <summary>
    /// Snapshot lógico de la base: columnas, formatos de celda, estilos de rol,
    /// configuración de título y valores económicos de los conceptos. Se lee con
    /// un contexto NUEVO para no depender del tracker del formulario.
    /// </summary>
    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var columnas = lectura.ColumnasPersonalizadas.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Nombre,
                c.NombreInterno,
                c.TipoColumna,
                c.TipoDato,
                c.Formula,
                c.Visible,
                c.Imprimible,
                c.AnchoColumna,
                c.Orden,
                c.Totalizar,
                c.CondicionTotalizacion,
                c.FormatoNumerico,
                c.FormatoFecha,
                c.Alineacion,
                c.NombreFuente,
                c.TamanoFuente,
                c.ColorFuente,
                c.ColorFondo,
                c.Negrita,
                c.Cursiva,
                c.WrapTexto,
                c.AlineacionVertical,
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

        var conceptos = lectura.ConceptosPresupuesto.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Clave,
                c.Descripcion,
                c.Unidad,
                c.Nivel,
                c.EsAgrupador,
                c.Orden,
                c.Cantidad,
                c.PrecioUnitario,
                c.ImporteTotal,
                c.FechaModificacion,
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
            Conceptos = conceptos,
        });
    }

    public string CapturarTitulo()
    {
        Button? boton = Form.Controls.Find(
                "btnEditarTituloReporte_" + ReportTitleModuleKeys.Presupuesto,
                searchAllChildren: true)
            .OfType<Button>()
            .FirstOrDefault();

        return JsonSerializer.Serialize(new
        {
            LblTitulo.Text,
            Font = FirmaFuente(LblTitulo.Font),
            ForeColor = LblTitulo.ForeColor.ToArgb(),
            BackColor = LblTitulo.BackColor.ToArgb(),
            Boton = boton?.Name,
            BotonPadre = boton?.Parent?.Name,
            BotonForeColor = boton?.ForeColor.ToArgb(),
            BotonBackColor = boton?.BackColor.ToArgb(),
            BotonesEdicion = Form.Controls.Find(
                    "btnEditarTituloReporte_" + ReportTitleModuleKeys.Presupuesto,
                    searchAllChildren: true)
                .OfType<Button>()
                .Count(),
        });
    }

    public Button? BotonEditarTitulo()
        => Form.Controls.Find(
                "btnEditarTituloReporte_" + ReportTitleModuleKeys.Presupuesto,
                searchAllChildren: true)
            .OfType<Button>()
            .FirstOrDefault();

    /// <summary>
    /// Estado del CUERPO del grid que el tema no debe tocar: selección/edición,
    /// alturas de fila, zebra y estilos base de celda.
    /// </summary>
    public string CapturarCuerpoGrid()
    {
        DataGridViewRow? primeraFila = Grid.Rows.Count > 0 ? Grid.Rows[0] : null;

        return JsonSerializer.Serialize(new
        {
            Grid.SelectionMode,
            Grid.EditMode,
            Grid.MultiSelect,
            Grid.AutoSizeRowsMode,
            Grid.RowTemplate.Height,
            DefaultCellStyle = FirmaEstilo(Grid.DefaultCellStyle),
            AlternatingRowsDefaultCellStyle = FirmaEstilo(Grid.AlternatingRowsDefaultCellStyle),
            Actual = Grid.CurrentCell == null
                ? null
                : new
                {
                    Grid.CurrentCell.RowIndex,
                    Grid.CurrentCell.ColumnIndex,
                    Columna = Grid.CurrentCell.OwningColumn?.Name,
                },
            PrimeraFila = primeraFila == null
                ? null
                : new { primeraFila.Height, primeraFila.Visible },
        });
    }

    public string CapturarToolbarsYWorkspace()
    {
        var toolbars = new[] { PanelToolbar, WorkspaceToolbar }
            .OfType<ToolStrip>()
            .Select(t => new
            {
                t.Name,
                t.Dock,
                t.GripStyle,
                t.LayoutStyle,
                Items = t.Items.OfType<ToolStripItem>()
                    .Select(i => new
                    {
                        i.Name,
                        i.Text,
                        i.Enabled,
                        i.Visible,
                        i.Available,
                        Checked = i switch
                        {
                            ToolStripButton boton => boton.Checked,
                            ToolStripMenuItem menu => menu.Checked,
                            _ => false,
                        },
                        Font = FirmaFuente(i.Font),
                    })
                    .ToList(),
            })
            .ToList();

        return JsonSerializer.Serialize(new
        {
            Toolbars = toolbars,
            PosicionWorkspace = Form.PosicionWorkspaceActual,
            SplitterDistance = Form.SplitWorkspace.SplitterDistance,
            Panel2Collapsed = Form.SplitWorkspace.Panel2Collapsed,
        });
    }

    public string CapturarGeometria()
    {
        static object Firma(Control c) => new
        {
            c.Name,
            c.Dock,
            c.Bounds,
            c.Padding,
            c.Margin,
        };

        return JsonSerializer.Serialize(new
        {
            Form = new { Form.ClientSize, Form.Padding, Form.WindowState },
            Split = Firma(Form.SplitWorkspace),
            PanelTopHost = Form.PanelTopHost == null ? null : Firma(Form.PanelTopHost),
            PanelToolbarHost = Form.PanelToolbarHost == null ? null : Firma(Form.PanelToolbarHost),
            WorkspaceToolbarHost = Form.WorkspaceToolbarHost == null ? null : Firma(Form.WorkspaceToolbarHost),
            PanelTop = Firma(PanelTop),
            PanelToolbar = Firma(PanelToolbar),
            WorkspaceToolbar = Firma(WorkspaceToolbar),
            Grid = Firma(Grid),
            Status = Firma(Status),
            PanelMatrices = Firma(PanelMatrices),
        });
    }

    /// <summary>
    /// Estilo de encabezado que EFECTIVAMENTE hereda una columna, incluidas las
    /// ocultas y las recreadas tras una recarga.
    /// </summary>
    public static DataGridViewCellStyle EstiloEncabezadoHeredado(DataGridViewColumn columna)
        => columna.HeaderCell.InheritedStyle;

    public void Dispose()
    {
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

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static void RestaurarProyectoGlobalFormato(Proyecto? proyecto)
        => typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, proyecto);

    private static Proyecto CrearProyecto(SOPROContext ctx, string nombre)
    {
        Proyecto proyecto = new()
        {
            Nombre = nombre,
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

    private static ConceptoPresupuesto AgregarConcepto(SOPROContext ctx, int proyectoId)
    {
        var concepto = new ConceptoPresupuesto
        {
            ProyectoId = proyectoId,
            Clave = "C-001",
            Descripcion = "Concepto de prueba de tema",
            Unidad = "m2",
            Nivel = 1,
            EsAgrupador = false,
            Orden = 1,
            Cantidad = 10.123m,
            PrecioUnitario = 100.5487m,
            ImporteTotal = 1017.8000m,
            FechaCreacion = new DateTime(2026, 1, 1),
            FechaModificacion = new DateTime(2026, 1, 1),
        };
        ctx.ConceptosPresupuesto.Add(concepto);
        ctx.SaveChanges();
        return concepto;
    }

}

internal sealed record EstadoColumnaGrid(
    string Nombre,
    string Firma,
    object? Tag,
    string? TipoTag);
