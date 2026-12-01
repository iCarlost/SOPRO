using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.DatosProyecto;

/// <summary>
/// Escenario de los tests de tema y acciones de Datos del Proyecto (issue #231):
/// proyecto SQLite temporal, diálogo real construido sin <c>Show()</c>/Load,
/// paleta activa por preset y restauración del estado global del proceso
/// (paleta y proyecto actual de <see cref="FormatoHelper"/>).
///
/// El punto de reaplicación se descubre por reflexión para no acoplar la lane de
/// pruebas a un nombre privado concreto: la lane de producto agrega el parcial
/// de tema con <c>internal AplicarTema()</c> y lo invoca desde los constructores.
/// </summary>
internal sealed class FormDatosProyectoTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;
    private readonly int _configuracionesEnConstruccion;
    private readonly int _decimalesEnConstruccion;

    public FormDatosProyectoTemaEscenario(
        SoproTemaPreset preset,
        bool modoDuplicacion = false,
        bool proyectoNuevo = false)
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_datos_proyecto_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Proyecto = CrearProyectoEnBase(DbPath);
        ModoDuplicacion = modoDuplicacion;

        int configuraciones = 0;
        int decimales = 0;
        EventHandler onConfiguracion = (_, _) => configuraciones++;
        EventHandler onDecimales = (_, _) => decimales++;
        FormatoHelper.ConfiguracionCambiada += onConfiguracion;
        FormDatosProyecto.DecimalesActualizados += onDecimales;

        try
        {
            Form = proyectoNuevo
                ? new FormDatosProyecto()
                : new FormDatosProyecto(Proyecto, modoDuplicacion);

            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();
        }
        catch
        {
            FormatoHelper.ConfiguracionCambiada -= onConfiguracion;
            FormDatosProyecto.DecimalesActualizados -= onDecimales;
            SoproTheme.InitializePalette(_presetPrevio);
            RestaurarProyectoGlobalFormato(_proyectoGlobalPrevio);
            EliminarDirectorio(_root);
            throw;
        }
        finally
        {
            _configuracionesEnConstruccion = configuraciones;
            _decimalesEnConstruccion = decimales;
        }

        FormatoHelper.ConfiguracionCambiada -= onConfiguracion;
        FormDatosProyecto.DecimalesActualizados -= onDecimales;
    }

    public string DbPath { get; }

    public Proyecto Proyecto { get; }

    public Proyecto ProyectoDelFormulario => Form.Proyecto;

    public FormDatosProyecto Form { get; }

    public bool ModoDuplicacion { get; }

    /// <summary>Eventos globales disparados durante la construcción del diálogo.</summary>
    public int ConfiguracionesCambiadasEnConstruccion => _configuracionesEnConstruccion;

    /// <summary>Eventos globales disparados durante la construcción del diálogo.</summary>
    public int DecimalesActualizadosEnConstruccion => _decimalesEnConstruccion;

    /// <summary>Busca un control por nombre en todo el árbol del diálogo.</summary>
    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new InvalidOperationException($"No se encontró el control '{nombre}'.");

    /// <summary>
    /// Reaplica el tema por el seam real del formulario. Si la lane de producto
    /// todavía no agregó el parcial, el test falla con un mensaje explícito en
    /// vez de quedar verde sin validar nada.
    /// </summary>
    public void AplicarTema()
    {
        if (SeamAplicarTema is null)
        {
            throw new InvalidOperationException(
                "No se encontró el seam de tema de FormDatosProyecto " +
                "(se esperaba un método de instancia sin parámetros, p. ej. " +
                "internal void AplicarTema()).");
        }

        try
        {
            SeamAplicarTema.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new InvalidOperationException(
                $"El seam {SeamAplicarTema.Name} lanzó una excepción.", ex.InnerException);
        }
    }

    /// <summary>Lee la fila del proyecto desde una conexión independiente a la base temporal.</summary>
    public Proyecto LeerProyectoEnBase()
    {
        using var contexto = new SOPROContext(DbPath);
        return contexto.Proyectos
            .AsNoTracking()
            .Single(p => p.Id == Proyecto.Id);
    }

    public void Dispose()
    {
        Form.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);
        RestaurarProyectoGlobalFormato(_proyectoGlobalPrevio);
        EliminarDirectorio(_root);
    }

    private static MethodInfo? BuscarSeamAplicarTema()
        => typeof(FormDatosProyecto)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(m =>
                m.Name == "AplicarTema"
                && m.GetParameters().Length == 0
                && m.ReturnType == typeof(void));

    private static Proyecto CrearProyectoEnBase(string dbPath)
    {
        using var contexto = new SOPROContext(dbPath);
        contexto.Database.EnsureDeleted();
        contexto.Database.EnsureCreated();

        var proyecto = new Proyecto
        {
            Nombre = "Obra tema datos",
            Descripcion = "Descripción inicial",
            Ubicacion = "Ubicación inicial",
            Convocante = "Convocante inicial",
            Contratista = "Contratista inicial",
            ApoderadoLegal = "Apoderado inicial",
            FechaInicio = new DateTime(2026, 3, 1),
            FechaTermino = new DateTime(2026, 6, 15),
            PlazoEjecucion = 106,
            PorcentajeIndirectosCentral = 5.25m,
            PorcentajeIndirectosCampo = 3.50m,
            PorcentajeFinanciamiento = 2.25m,
            PorcentajeUtilidad = 7.00m,
            PorcentajeCargosAdicionales = 1.75m,
            ModoCalculoPorcentajes = "SobreCD",
            PorcentajeIVA = 21.50m,
            DecimalesCantidad = 3,
            DecimalesImporte = 4,
            DecimalesPorcentaje = 5,
            FechaCreacion = new DateTime(2026, 1, 1),
            FechaModificacion = new DateTime(2026, 1, 2),
        };

        contexto.Proyectos.Add(proyecto);
        contexto.SaveChanges();
        contexto.ChangeTracker.Clear();
        return proyecto;
    }

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static void RestaurarProyectoGlobalFormato(Proyecto? proyecto)
        => typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, proyecto);

    private static void EliminarDirectorio(string root)
    {
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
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
