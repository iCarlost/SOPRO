using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Explosion;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Explosion;

/// <summary>
/// Escenario compartido de los tests de tema de Explosión de Insumos
/// (issue #221): proyecto SQLite temporal, paleta activa por preset y
/// restauración del estado global del proceso (paleta y proyecto actual de
/// <see cref="FormatoHelper"/>).
///
/// El formulario se construye REAL pero NO se muestra y NO dispara su
/// <c>Load</c>: el Load configura el grid y genera la explosión, y sin
/// conceptos abre un MessageBox modal. Para probar el grid vivo se invoca por
/// reflexión el método privado <c>ConfigurarGrid</c> (el mismo que corre en
/// Load), de modo que no se ensancha la API del producto sólo para tests.
/// </summary>
internal sealed class ExplosionTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";
    private const string TipoFormato = "Explosion";
    private const string VistaFormato = "";

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public ExplosionTemaEscenario(SoproTemaPreset preset, bool sembrarTitulo = false)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_explosion_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto);
        SembrarEstado(Contexto, Proyecto.Id, sembrarTitulo);
        Contexto.ChangeTracker.Clear();

        // Sin Show(): el constructor crea el helper del título y el host del
        // header; el Load (grid + explosión) queda fuera del alcance del test.
        Form = new FormExplosionInsumos(Contexto, Proyecto.Id);
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormExplosionInsumos Form { get; }

    public DataGridView Grid => (DataGridView)Buscar("dgvExplosion");

    /// <summary>Invoca el método privado de configuración del grid (costura de Load).</summary>
    public void ConfigurarGrid() => InvocarMetodo("ConfigurarGrid");

    /// <summary>Carga los overlays persistidos en el mapa en memoria del formulario.</summary>
    public void CargarOverlaysFormato() => Form.CargarOverlaysFormato();

    /// <summary>Reaplica el tema del chrome/controles sin pasar por el Load.</summary>
    public void AplicarTema() => Form.AplicarTema();

    /// <summary>Reaplica el chrome de rejilla (fondo, líneas y encabezado).</summary>
    public void AplicarTemaGrid() => Form.AplicarTemaGrid();

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    /// <summary>
    /// Deja el filtro con items y una selección sin disparar
    /// <c>GenerarExplosion</c> (el handler privado se desengancha antes de
    /// tocar Items/SelectedIndex). No llama al Load.
    /// </summary>
    public void PrepararFiltro(string[] items, int seleccionado)
    {
        var combo = (ComboBox)Buscar("cmbFiltro");
        DesengancharFiltro(combo);
        combo.Items.Clear();
        combo.Items.AddRange(items);
        combo.SelectedIndex = seleccionado;
    }

    /// <summary>
    /// Siembra filas con el MISMO servicio del formulario: roles semánticos,
    /// identidad estable y estilos por celda reales. No ejecuta el cálculo.
    /// </summary>
    public void SembrarFilasSemanticas()
    {
        var filas = new List<ExplosionRowDisplay>
        {
            new() { Kind = ExplosionRowKind.Encabezado, Descripcion = "MATERIALES" },
            new() { Kind = ExplosionRowKind.Detalle, Clave = "MAT-01", Descripcion = "Cemento" },
            new() { Kind = ExplosionRowKind.Total, Descripcion = "TOTAL MATERIALES" },
            new() { Kind = ExplosionRowKind.TotalGeneral, Descripcion = "TOTAL DEL REPORTE" },
            new() { Kind = ExplosionRowKind.Referencia, Descripcion = "Costo Directo (Presupuesto)" },
        };

        var servicio = new ExplosionGridRenderService();
        Grid.Rows.AddRange(servicio.BuildRows(Grid, filas));
    }

    public void Dispose()
    {
        Form.Dispose();
        Contexto.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);
        typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, _proyectoGlobalPrevio);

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

    private void InvocarMetodo(string nombre)
    {
        MethodInfo? metodo = Form.GetType().GetMethod(
            nombre,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);

        if (metodo is null)
        {
            throw new AssertFailedException(
                $"No existe {nameof(FormExplosionInsumos)}.{nombre}; el test no puede preparar el grid sin el Load.");
        }

        try
        {
            metodo.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new AssertFailedException(
                $"{nombre} lanzó {ex.InnerException.GetType().Name}: {ex.InnerException.Message}",
                ex.InnerException);
        }
    }

    private void DesengancharFiltro(ComboBox combo)
    {
        MethodInfo? metodo = typeof(FormExplosionInsumos).GetMethod(
            "cmbFiltro_SelectedIndexChanged",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(metodo,
            "El handler del filtro cambió de nombre: el test no puede preparar la selección sin disparar el cálculo.");

        var handler = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), Form, metodo);
        combo.SelectedIndexChanged -= handler;
    }

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static Proyecto CrearProyecto(SOPROContext ctx)
    {
        Proyecto proyecto = new()
        {
            Nombre = "Proyecto tema explosión",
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
            ModoCalculoPorcentajes = "Acumulable",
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

    private static void SembrarEstado(SOPROContext ctx, int proyectoId, bool sembrarTitulo)
    {
        if (sembrarTitulo)
        {
            new ConfiguracionTituloReporteService(ctx).Guardar(
                proyectoId,
                ReportTitleModuleKeys.ExplosionInsumos,
                "Explosión propia del usuario",
                "Segoe UI",
                17f,
                negrita: true,
                cursiva: false,
                "#FEDCBA");
        }

        // Columnas persistidas con metadatos y estilos personalizados: el tema
        // NO debe reescribirlos. La columna dummy la agrega ConfigurarGrid.
        ColumnasExplosionHelper.CrearColumnasPredeterminadas(ctx, proyectoId);
        foreach (ColumnaExplosion columna in ctx.ColumnasExplosion
                     .Where(c => c.ProyectoId == proyectoId)
                     .ToList())
        {
            switch (columna.NombreInterno)
            {
                case "Clave":
                    columna.Nombre = "Clave personalizada";
                    columna.ColorFondo = "#123456";
                    columna.ColorFuente = "#FEDCBA";
                    columna.Negrita = true;
                    columna.AnchoColumna = 111;
                    break;
                case "Descripcion":
                    columna.AnchoColumna = 222;
                    break;
                case "Unidad":
                    columna.Visible = false;
                    columna.AnchoColumna = 66;
                    break;
            }

            columna.FechaModificacion = new DateTime(2026, 2, 3);
        }
        ctx.SaveChanges();

        new FormatoReporteService(ctx).UpsertCelda(
            proyectoId,
            TipoFormato,
            VistaFormato,
            "D:MATERIALES:MAT-01",
            "ImporteTotal",
            new ReportStyleOverlay(ColorFondo: "#FF00AA"));
        ctx.SaveChanges();
    }
}
