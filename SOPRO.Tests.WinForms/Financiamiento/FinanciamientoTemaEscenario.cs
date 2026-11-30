using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Financiamiento;

/// <summary>
/// Escenario compartido de los tests de tema de Financiamiento (issue #219):
/// proyecto SQLite temporal, paleta activa por preset y restauración del
/// estado global del proceso (paleta y proyecto actual de
/// <see cref="FormatoHelper"/>). Construye el formulario real y dispara su
/// <c>Load</c>, porque ahí se cargan parámetros persistidos, el estado
/// «sin programa», las filas del flujo y la configuración de columnas.
///
/// El formulario se muestra FUERA DE PANTALLA (posición manual, coordenadas
/// negativas y sin presencia en la barra de tareas) y se mantiene visible: no
/// se llama a <c>Hide()</c> porque los tests necesitan el estado <c>Visible</c>
/// real de los controles hijos (p. ej. <c>lblSinPrograma</c>). El Load ya corrió
/// y el layout sigue vivo para inspeccionar el chrome y el grid.
/// </summary>
internal sealed class FinanciamientoTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";
    private const string TipoFormato = "Financiamiento";
    private const string VistaFormato = "";

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public FinanciamientoTemaEscenario(SoproTemaPreset preset, bool sembrarTitulo = false)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_financiamiento_tema_{preset}_{Guid.NewGuid():N}");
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

        Form = new FormFinanciamiento(Contexto, Proyecto);
        Form.StartPosition = FormStartPosition.Manual;
        Form.Location = new System.Drawing.Point(-32000, -32000);
        Form.ShowInTaskbar = false;
        Form.Show();
        System.Windows.Forms.Application.DoEvents();
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormFinanciamiento Form { get; }

    /// <summary>Reaplica el tema del chrome/controles sin pasar por el Load.</summary>
    public void AplicarTema() => Form.AplicarTema();

    /// <summary>Reaplica el chrome de rejilla (fondo, líneas y encabezado).</summary>
    public void AplicarTemaGrid() => Form.AplicarTemaGrid();

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    public ToolStripItem BuscarItem(string nombre)
        => ((ToolStrip)Buscar("panelToolbar")).Items.Find(nombre, searchAllChildren: true).Single();

    public ToolStripItem BuscarStatusItem(string nombre)
        => ((StatusStrip)Buscar("statusStrip")).Items.Find(nombre, searchAllChildren: true).Single();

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

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static Proyecto CrearProyecto(SOPROContext ctx)
    {
        Proyecto proyecto = new()
        {
            Nombre = "Proyecto tema financiamiento",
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
                ReportTitleModuleKeys.Financiamiento,
                "Financiamiento propio del usuario",
                "Segoe UI",
                18f,
                negrita: true,
                cursiva: false,
                "#FEDCBA");
        }

        ConfiguracionFinanciamiento config = new()
        {
            ProyectoId = proyectoId,
            TasaTIIE = 12.5m,
            PuntosAdicionales = 2.5m,
            PorcentajeAnticipo = 25m,
            PeriodosAmortizacionAnticipo = 1,
            DesfaseCobro = 2,
            BaseCalculo = "Acumulable",
            InteresesNegativos = 1234.56m,
            InteresesPositivos = 78.9m,
            FinanciamientoNeto = -1155.66m,
            PorcentajeCalculado = 3.45678m,
            FechaCalculo = new DateTime(2026, 2, 3, 4, 5, 0),
        };
        ctx.ConfiguracionesFinanciamiento.Add(config);
        ctx.SaveChanges();

        // Filas persistidas suficientes para ejercitar ambos colores de fila
        // (saldo negativo/positivo) y ambos intereses (DarkRed/DarkGreen).
        ctx.FilasFlujoCajaFinanciamiento.AddRange(
            CrearFila(config.Id, 1, -500m, -12.34m),
            CrearFila(config.Id, 2, 500m, 15.67m),
            CrearFila(config.Id, 3, -250m, -5m),
            CrearFila(config.Id, 4, 250m, 8m),
            CrearFila(config.Id, 5, -250m, 8m));
        ctx.SaveChanges();

        ColumnasFinanciamientoHelper.CrearColumnasPredeterminadas(ctx, proyectoId);
        foreach (ColumnaFinanciamiento columna in ctx.ColumnasFinanciamiento
                     .Where(c => c.ProyectoId == proyectoId)
                     .ToList())
        {
            switch (columna.NombreInterno)
            {
                case "colCD":
                    columna.Nombre = "CD personalizado";
                    columna.ColorFondo = "#123456";
                    columna.ColorFuente = "#FEDCBA";
                    columna.Negrita = true;
                    columna.AnchoColumna = 123;
                    break;
                case "colInicio":
                    columna.Nombre = "Inicio personalizado";
                    columna.AnchoColumna = 77;
                    break;
                case "colTasa":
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
            "PER:1",
            "colCD",
            new ReportStyleOverlay(Negrita: true, ColorFondo: "#FF00AA"));
        ctx.SaveChanges();
    }

    private static FilaFlujoCajaFinanciamiento CrearFila(
        int configuracionId,
        int numeroPeriodo,
        decimal saldoAcumulado,
        decimal interesPeriodo)
        => new()
        {
            ConfiguracionFinanciamientoId = configuracionId,
            NumeroPeriodo = numeroPeriodo,
            Etiqueta = $"P{numeroPeriodo}",
            FechaInicio = new DateTime(2026, 1, 1).AddDays((numeroPeriodo - 1) * 7),
            FechaFin = new DateTime(2026, 1, 7).AddDays((numeroPeriodo - 1) * 7),
            Egresos = 1000m,
            AnticipoRecibido = numeroPeriodo == 1 ? 300m : 0m,
            EstimacionCobrada = numeroPeriodo > 1 ? 900m : 0m,
            AmortizacionAnticipo = numeroPeriodo == 1 ? 100m : 0m,
            FlujoNeto = saldoAcumulado - (numeroPeriodo == 1 ? -500m : 0m),
            SaldoAcumulado = saldoAcumulado,
            DiasPeriodo = 7,
            InteresPeriodo = interesPeriodo,
        };
}
