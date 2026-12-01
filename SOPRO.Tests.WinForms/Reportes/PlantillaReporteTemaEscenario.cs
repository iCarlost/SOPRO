using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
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
using SOPRO.WinForms.Forms.Disenador;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Reportes;

/// <summary>
/// Escenario de los tests de tema de la plantilla de reporte (issue #233):
/// proyecto SQLite temporal con plantilla y elementos YA sembrados (para que
/// <c>ObtenerOCrearPlantilla</c> no escriba al construir), formulario real
/// construido sin <c>Show()</c>/Load, paleta activa por preset y restauración
/// del estado global del proceso.
///
/// El diseñador PDF es lazy: se puede dejar ausente (tema debe respetarlo) o
/// inicializarlo por la MISMA costura real del formulario, sin ejecutar el
/// <c>Shown</c> completo. La costura de tema se descubre por reflexión por si
/// la lane de producto la implementa como miembro interno/privado.
/// </summary>
internal sealed class PlantillaReporteTemaEscenario : IDisposable
{
    private const BindingFlags InstanciaNoPublica = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly MethodInfo? SeamAplicarTemaFormulario =
        BuscarSeamAplicarTema(typeof(FormPlantillaReporte));

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;

    public PlantillaReporteTemaEscenario(SoproTemaPreset preset, bool inicializarDisenadorPdf = false)
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_plantilla_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-plantilla.soproproj");
        Contexto = new SpyContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto);
        Plantilla = CrearPlantilla(Contexto, Proyecto.Id);
        CrearElementos(Contexto, Plantilla.Id);
        Contexto.ChangeTracker.Clear();

        try
        {
            Form = new FormPlantillaReporte(Contexto, Proyecto);
            Form.CreateControl();
            _ = Form.Handle;
            Form.ClientSize = new Size(1000, 780);
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            if (inicializarDisenadorPdf)
                InicializarDisenadorPdf();

            ResetSaveChanges();
        }
        catch
        {
            Contexto.Dispose();
            SoproTheme.InitializePalette(_presetPrevio);
            EliminarDirectorio(_root);
            throw;
        }
    }

    public string DbPath { get; }

    public Proyecto Proyecto { get; }

    public PlantillaReporte Plantilla { get; }

    public SpyContext Contexto { get; }

    public FormPlantillaReporte Form { get; }

    public int SaveChangesCount => Contexto.SaveChangesCount;

    public UcDisenador? Disenador => (UcDisenador?)LeerCampoPrivado(Form, "_ucDisenador");

    public void ResetSaveChanges() => Contexto.ResetSaveChangesCount();

    /// <summary>Busca un control por nombre en todo el árbol del formulario.</summary>
    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? LeerCampoPrivado(Form, nombre) as Control
           ?? throw new InvalidOperationException($"No se encontró el control '{nombre}'.");

    /// <summary>
    /// Pestaña por nombre de campo del Designer. Las TabPage de este formulario
    /// no tienen <c>Name</c> propio, así que no aparecen en <c>Controls.Find</c>.
    /// </summary>
    public TabPage Pagina(string nombreCampo)
        => LeerCampoPrivado(Form, nombreCampo) as TabPage
           ?? throw new InvalidOperationException($"No se encontró la pestaña '{nombreCampo}'.");

    /// <summary>
    /// Reaplica el tema por la costura real del formulario. Si la lane de
    /// producto todavía no agregó el seam, el test falla con un mensaje
    /// explícito en vez de quedar verde sin validar nada.
    /// </summary>
    public void AplicarTema()
    {
        if (SeamAplicarTemaFormulario is null)
        {
            throw new InvalidOperationException(
                "No se encontró el seam de tema de FormPlantillaReporte " +
                "(se esperaba un método de instancia sin parámetros, p. ej. " +
                "internal void AplicarTema()).");
        }

        try
        {
            SeamAplicarTemaFormulario.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new InvalidOperationException(
                $"El seam {SeamAplicarTemaFormulario.Name} lanzó una excepción.",
                ex.InnerException);
        }
    }

    /// <summary>
    /// Inicializa el diseñador PDF por la ruta real del formulario
    /// (<c>InicializarDisenadorPdf</c>) con la pestaña seleccionada y layout
    /// aplicado, SIN disparar <c>Show</c>/<c>Shown</c>.
    /// </summary>
    public void InicializarDisenadorPdf()
    {
        if (!Form.IsHandleCreated)
            Form.CreateControl();
        _ = Form.Handle;

        Form.ClientSize = new Size(1000, 780);
        var tabConfig = (TabControl)Buscar("tabConfig");
        var tabPdf = Pagina("tabDisenadorPdf");
        tabConfig.SelectedTab = tabPdf;
        // Tamaño determinista para que la ruta real no dependa de que el
        // formulario se haya mostrado.
        tabPdf.Size = new Size(900, 560);
        _ = tabPdf.Handle;
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();

        InvocarMetodoPrivado(Form, "InicializarDisenadorPdf");
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();

        if (Disenador is null || !DisenadorInicializado())
        {
            InvocarMetodoPrivado(Form, "InicializarDisenadorPdf");
            System.Windows.Forms.Application.DoEvents();
        }

        if (Disenador is null)
        {
            throw new InvalidOperationException(
                "La ruta real InicializarDisenadorPdf no instanci\u00f3 UcDisenador " +
                "con el handle creado y la pestaña seleccionada.");
        }

        if (!DisenadorInicializado())
        {
            throw new InvalidOperationException(
                "UcDisenador se instanci\u00f3 pero no qued\u00f3 inicializado " +
                $"(formHandle={Form.IsHandleCreated}, tabClient={tabPdf.ClientSize.Width}x" +
                $"{tabPdf.ClientSize.Height}, ucHandle={Disenador.IsHandleCreated}).");
        }
    }

    public bool DisenadorInicializado()
        => Disenador is not null && LeerCampoPrivado(Disenador, "_plantilla") is not null;

    public object? LeerCampoPrivado(object instancia, string nombre)
        => instancia.GetType()
            .GetField(nombre, InstanciaNoPublica)
            ?.GetValue(instancia);

    public object? InvocarMetodoPrivado(object instancia, string nombre, params object?[] argumentos)
    {
        MethodInfo? metodo = instancia.GetType()
            .GetMethods(InstanciaNoPublica)
            .FirstOrDefault(m => m.Name == nombre && m.GetParameters().Length == argumentos.Length)
            ?? throw new InvalidOperationException(
                $"No se encontró el método privado '{nombre}' en {instancia.GetType().Name}.");

        try
        {
            return metodo.Invoke(instancia, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new InvalidOperationException(
                $"El método {instancia.GetType().Name}.{nombre} lanzó una excepción.",
                ex.InnerException);
        }
    }

    /// <summary>Snapshot determinista del modelo de plantilla del formulario.</summary>
    public string SnapshotPlantillaModelo()
    {
        object? plantilla = LeerCampoPrivado(Form, "_plantilla");
        return plantilla is null ? "<sin-plantilla>" : SnapshotEntidad(plantilla);
    }

    /// <summary>
    /// Snapshot determinista de los modelos de elemento del diseñador (colores,
    /// fuentes, posiciones, capas e imagen) más su estado lógico (zona, alturas,
    /// snap).
    /// </summary>
    public string SnapshotModeloDisenador()
    {
        if (Disenador is not UcDisenador uc)
            return "<sin-disenador>";

        var lineas = new List<string>
        {
            SnapshotEstadoDisenador(uc),
        };

        foreach (string campo in new[] { "cvEnc", "cvPie" })
        {
            if (LeerCampoPrivado(uc, campo) is not CanvasPanel canvas)
                continue;

            lineas.Add($"canvas:{campo}:back={canvas.BackColor.ToArgb()}");
            foreach (ElementoCanvas elemento in canvas.Elementos.OrderBy(e => e.ZOrder))
                lineas.Add($"el:{campo}:{SnapshotElemento(elemento)}");
        }

        return string.Join("\n", lineas);
    }

    /// <summary>Estado lógico del diseñador que no debe cambiar al aplicar el tema.</summary>
    public string SnapshotEstadoDisenador()
        => Disenador is UcDisenador uc ? SnapshotEstadoDisenador(uc) : "<sin-disenador>";

    /// <summary>Snapshot completo de la plantilla y sus elementos le\u00eddos de la base.</summary>
    public string SnapshotBaseDatos()
    {
        using var contexto = new SOPROContext(DbPath);
        PlantillaReporte plantilla = contexto.PlantillasReporte
            .AsNoTracking()
            .Single(p => p.ProyectoId == Proyecto.Id);

        var elementos = contexto.PlantillasReporteElementos
            .AsNoTracking()
            .Where(e => e.PlantillaReporteId == plantilla.Id)
            .OrderBy(e => e.Id)
            .ToList();

        return SnapshotEntidad(plantilla) + "\n" +
               string.Join("\n", elementos.Select(SnapshotEntidad));
    }

    public void Dispose()
    {
        try
        {
            Form.Dispose();
        }
        finally
        {
            Contexto.Dispose();
            SoproTheme.InitializePalette(_presetPrevio);
            EliminarDirectorio(_root);
        }
    }

    private static string SnapshotEstadoDisenador(UcDisenador uc)
    {
        object? zona = uc.GetType().GetField("_zona", InstanciaNoPublica)?.GetValue(uc);
        object? altEnc = uc.GetType().GetField("_altEncPx", InstanciaNoPublica)?.GetValue(uc);
        object? altPie = uc.GetType().GetField("_altPiePx", InstanciaNoPublica)?.GetValue(uc);
        object? cmd = uc.GetType().GetField("_cmd", InstanciaNoPublica)?.GetValue(uc);
        object? snap = cmd?.GetType().GetProperty("SnapActivo")?.GetValue(cmd);

        return $"disenador:zona={zona};altEnc={altEnc};altPie={altPie};snap={snap}";
    }

    private static string SnapshotElemento(ElementoCanvas elemento)
        => "id=" + elemento.Id +
           ";tipo=" + elemento.Tipo +
           ";x=" + elemento.X +
           ";y=" + elemento.Y +
           ";ancho=" + elemento.Ancho +
           ";alto=" + elemento.Alto +
           ";contenido=" + elemento.Contenido +
           ";fuente=" + elemento.Fuente +
           ";tamano=" + elemento.TamanoFuente.ToString("R", CultureInfo.InvariantCulture) +
           ";negrita=" + elemento.Negrita +
           ";cursiva=" + elemento.Cursiva +
           ";color=" + elemento.ColorTextoHex +
           ";alineacion=" + elemento.Alineacion +
           ";z=" + elemento.ZOrder +
           ";imagen=" + (elemento.ImagenBytes is null
               ? "<null>"
               : Convert.ToBase64String(elemento.ImagenBytes)) +
           ";imagenNombre=" + elemento.ImagenNombreOrigen +
           ";imagenRuta=" + elemento.ImagenRutaOrigen +
           ";imagenMime=" + elemento.ImagenMimeType;

    private static string SnapshotEntidad(object entidad)
    {
        Type tipo = entidad.GetType();
        IEnumerable<PropertyInfo> propiedades = tipo
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Where(p => p.Name != nameof(PlantillaReporte.Proyecto)
                        && p.Name != nameof(PlantillaReporteElemento.PlantillaReporte))
            .Where(p => EsTipoSimple(p.PropertyType))
            .OrderBy(p => p.Name, StringComparer.Ordinal);

        return tipo.Name + "{" +
               string.Join(";", propiedades.Select(p =>
                   p.Name + "=" + ValorTexto(p.GetValue(entidad)))) +
               "}";
    }

    private static bool EsTipoSimple(Type tipo)
    {
        Type real = Nullable.GetUnderlyingType(tipo) ?? tipo;
        return real.IsPrimitive
               || real.IsEnum
               || real == typeof(string)
               || real == typeof(decimal)
               || real == typeof(DateTime)
               || real == typeof(Guid)
               || real == typeof(byte[]);
    }

    private static string ValorTexto(object? valor) => valor switch
    {
        null => "<null>",
        byte[] bytes => "bytes:" + Convert.ToBase64String(bytes),
        DateTime fecha => fecha.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formateable => formateable.ToString(null, CultureInfo.InvariantCulture),
        _ => valor.ToString() ?? "<null>",
    };

    private static MethodInfo? BuscarSeamAplicarTema(Type tipo)
        => tipo.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               .FirstOrDefault(m =>
                   m.Name == "AplicarTema"
                   && m.GetParameters().Length == 0
                   && m.ReturnType == typeof(void))
           ?? tipo.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
               .FirstOrDefault(m =>
                   m.Name.Contains("AplicarTema", StringComparison.Ordinal)
                   && m.GetParameters().Length == 0
                   && m.ReturnType == typeof(void));

    private static Proyecto CrearProyecto(SOPROContext contexto)
    {
        var proyecto = new Proyecto
        {
            Nombre = "Obra plantilla de reporte",
            Descripcion = "Proyecto de prueba de tema",
            Ubicacion = "Ubicaci\u00f3n de prueba",
            Convocante = "Convocante de prueba",
            Contratista = "Contratista de prueba",
            ApoderadoLegal = "Apoderado de prueba",
            FechaInicio = new DateTime(2026, 2, 1),
            FechaTermino = new DateTime(2026, 5, 31),
            PlazoEjecucion = 119,
        };

        contexto.Proyectos.Add(proyecto);
        contexto.SaveChanges();
        return proyecto;
    }

    private static PlantillaReporte CrearPlantilla(SOPROContext contexto, int proyectoId)
    {
        var plantilla = new PlantillaReporte
        {
            ProyectoId = proyectoId,
            EncabezadoIzqTipo = "Texto",
            EncabezadoIzqContenido = "Izquierda del usuario",
            EncabezadoIzqFuente = "Arial",
            EncabezadoIzqTama\u00f1o = 12.5f,
            EncabezadoIzqNegrita = true,
            EncabezadoIzqCursiva = true,
            EncabezadoIzqAlineacion = "Derecha",
            EncabezadoCenTipo = "Texto",
            EncabezadoCenContenido = "{nombre_proyecto} \u2014 centro",
            EncabezadoCenFuente = "Calibri",
            EncabezadoCenTama\u00f1o = 10.5f,
            EncabezadoCenNegrita = false,
            EncabezadoCenCursiva = true,
            EncabezadoCenAlineacion = "Izquierda",
            EncabezadoDerTipo = "Texto",
            EncabezadoDerContenido = "{fecha_impresion}",
            EncabezadoDerFuente = "Tahoma",
            EncabezadoDerTama\u00f1o = 8.5f,
            EncabezadoAltura = 72,
            PiePaginaIzqTipo = "Texto",
            PiePaginaIzqContenido = "{elaboro}",
            PiePaginaIzqFuente = "Verdana",
            PiePaginaIzqTama\u00f1o = 8f,
            PiePaginaCenTipo = "Texto",
            PiePaginaCenContenido = "P\u00e1gina {pagina} de {total_paginas}",
            PiePaginaCenFuente = "Courier New",
            PiePaginaCenTama\u00f1o = 7.5f,
            PiePaginaDerTipo = "Texto",
            PiePaginaDerContenido = "{reviso}",
            PiePaginaDerFuente = "Arial",
            PiePaginaDerTama\u00f1o = 9.25f,
            PiePaginaDerNegrita = true,
            PiePaginaAltura = 48,
            CampoElabaro = "Elabor\u00f3 de prueba",
            CampoReviso = "Revis\u00f3 de prueba",
            CampoAutorizo = "Autoriz\u00f3 de prueba",
            CampoDependencia = "Dependencia de prueba",
            CampoNumeroContrato = "CT-2026-233",
            CampoLicitacion = "LIC-233",
            CampoTextoLibre1 = "Texto libre uno",
            CampoTextoLibre2 = "Texto libre dos",
            FechaModificacion = new DateTime(2026, 4, 1, 8, 30, 0, DateTimeKind.Utc),
            AlturaEncabezadoDmm = 340,
            AlturaPieDmm = 160,
        };

        contexto.PlantillasReporte.Add(plantilla);
        contexto.SaveChanges();
        return plantilla;
    }

    private static void CrearElementos(SOPROContext contexto, int plantillaId)
    {
        byte[] png = CrearPng();

        var texto = new PlantillaReporteElemento
        {
            PlantillaReporteId = plantillaId,
            Zona = "Encabezado",
            Tipo = "TextoLibre",
            X = 120,
            Y = 50,
            Ancho = 700,
            Alto = 120,
            Contenido = "Texto libre del usuario",
            Fuente = "Arial",
            TamanoFuente = 12.5,
            Negrita = true,
            Cursiva = true,
            ColorTextoHex = "#C81E1E",
            Alineacion = "MiddleCenter",
            ZOrder = 0,
        };

        var imagen = new PlantillaReporteElemento
        {
            PlantillaReporteId = plantillaId,
            Zona = "Encabezado",
            Tipo = "Imagen",
            X = 1100,
            Y = 60,
            Ancho = 300,
            Alto = 250,
            ImagenBytes = png,
            ImagenNombreOrigen = "logo-usuario.png",
            ImagenRutaOrigen = @"C:\imagenes\logo-usuario.png",
            ImagenMimeType = "image/png",
            ColorTextoHex = "#1B5E20",
            ZOrder = 1,
        };

        var etiqueta = new PlantillaReporteElemento
        {
            PlantillaReporteId = plantillaId,
            Zona = "PieDePagina",
            Tipo = "EtiquetaDinamica",
            X = 80,
            Y = 40,
            Ancho = 500,
            Alto = 90,
            Contenido = "{pagina}",
            Fuente = "Segoe UI",
            TamanoFuente = 9.0,
            Negrita = false,
            Cursiva = false,
            ColorTextoHex = "#004E9E",
            Alineacion = "MiddleLeft",
            ZOrder = 0,
        };

        contexto.PlantillasReporteElementos.AddRange(texto, imagen, etiqueta);
        contexto.SaveChanges();
    }

    private static byte[] CrearPng()
    {
        using var bitmap = new Bitmap(4, 4);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Teal);
            graphics.FillRectangle(Brushes.Orange, 1, 1, 2, 2);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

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

    /// <summary>
    /// Contexto espía que cuenta <c>SaveChanges</c>. Permite demostrar que el
    /// tema (y la inicialización lazy ya hecha) no persisten nada.
    /// </summary>
    internal sealed class SpyContext : SOPROContext
    {
        public SpyContext(string dbPath) : base(dbPath) { }

        public int SaveChangesCount { get; private set; }

        public void ResetSaveChangesCount() => SaveChangesCount = 0;

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            SaveChangesCount++;
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
    }
}
