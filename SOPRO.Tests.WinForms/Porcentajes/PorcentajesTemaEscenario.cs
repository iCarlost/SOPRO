using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Data.Sqlite;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Porcentajes;

/// <summary>
/// Escenario de los tests de tema de Porcentajes (issue #229): proyecto SQLite
/// temporal, paleta activa por preset y restauración del estado global del
/// proceso (paleta y proyecto actual de <see cref="FormatoHelper"/>).
///
/// Construye el formulario real SIN <c>Show()</c>: el <c>Load</c> de
/// Porcentajes recarga desde la base y se suscribe a los eventos de
/// transferencia; aquí solo se valida pintura/contrato visual y el formulario
/// sigue siendo vivo (handle creado y layout ejecutado).
///
/// El punto de reaplicación se descubre por reflexión para no acoplar la lane
/// de pruebas a un nombre privado concreto: la lane de producto agrega el
/// parcial de tema; el constructor fija <c>BackColor</c> antes de hospedar el
/// chrome, hospeda <c>panelTop</c> y después llama a <c>AplicarTema</c>.
/// </summary>
internal sealed class PorcentajesTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public PorcentajesTemaEscenario(SoproTemaPreset preset)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_porcentajes_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto);
        Contexto.ChangeTracker.Clear();

        Form = new FormPorcentajes(Contexto, Proyecto);
        Form.CreateControl();
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public FormPorcentajes Form { get; }

    public ChromeFlotanteHost Host
        => (ChromeFlotanteHost)Buscar("panelTopHost");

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
                "No se encontró el seam de tema de FormPorcentajes " +
                "(se esperaba un método de instancia sin parámetros, p. ej. AplicarTema()).");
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

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormPorcentajes)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(m => m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
            .ToArray();

        string[] preferidos =
        {
            "AplicarTema",
            "AplicarTemaPorcentajes",
            "AplicarTemaFormulario",
            "AplicarTheme",
        };

        foreach (string nombre in preferidos)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(m => m.Name == nombre);
            if (metodo is not null)
                return metodo;
        }

        // Fallback conservador: solo si hay UN único método "Temar..." de
        // instancia. Los parciales suelen exponer varios (TemarHeader, etc.),
        // en cuyo caso no se adivina cuál es el punto de entrada completo.
        MethodInfo[] temar = metodos
            .Where(m => m.Name.StartsWith("Temar", StringComparison.Ordinal))
            .ToArray();
        return temar.Length == 1 ? temar[0] : null;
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
            Nombre = "Proyecto tema porcentajes",
            Descripcion = string.Empty,
            Ubicacion = string.Empty,
            Convocante = string.Empty,
            Contratista = string.Empty,
            ApoderadoLegal = string.Empty,
            FechaInicio = new DateTime(2026, 1, 1),
            FechaTermino = new DateTime(2026, 1, 31),
            PlazoEjecucion = 31,
            PorcentajeIndirectosCentral = 5.25m,
            PorcentajeIndirectosCampo = 3.50m,
            PorcentajeFinanciamiento = 2.25m,
            PorcentajeUtilidad = 7.00m,
            PorcentajeCargosAdicionales = 1.75m,
            ModoCalculoPorcentajes = "SobreCD",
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
