using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.FSR;

/// <summary>
/// Escenario compartido de los tests de tema de FSR (issue #217): proyecto
/// SQLite temporal, paleta activa por preset y restauración del estado global
/// del proceso (paleta y proyecto actual de <see cref="FormatoHelper"/>).
///
/// Construye el <see cref="FormFSR"/> real: su constructor aplica el tema
/// ANTES de hospedar el chrome y ANTES de enganchar
/// <c>EditableReportTitleHelper</c>. No se llama a <c>Show()</c>: el Load no
/// es necesario para validar pintura, y el formulario sigue vivo (control
/// creado y layout ejecutado).
/// </summary>
internal sealed class FsrTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public FsrTemaEscenario(SoproTemaPreset preset, Action<SOPROContext, int>? preparar = null)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_fsr_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto);
        preparar?.Invoke(Contexto, Proyecto.Id);
        Contexto.ChangeTracker.Clear();

        Form = new FormFSR(Contexto, Proyecto);
        Form.CreateControl();
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormFSR Form { get; }

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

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
            Nombre = "Proyecto tema FSR",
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
}
