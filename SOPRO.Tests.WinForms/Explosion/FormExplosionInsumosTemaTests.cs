using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Explosion;

/// <summary>
/// Issue #221 — tema de <see cref="FormExplosionInsumos"/> sobre el
/// formulario vivo en los tres presets. El Load NO se ejecuta (sin Show):
/// configura el grid y genera la explosión, y sin conceptos abre un modal.
/// El chrome del header lo aplica el constructor; el grid vivo se prepara
/// invocando por reflexión el mismo <c>ConfigurarGrid</c> que corre en Load.
///
/// El tema es SOLO pintura: no toca el título editable (lo posee
/// <see cref="EditableReportTitleHelper"/>), ni la persistencia, ni los
/// metadatos/estilos de columna, ni los colores semánticos de fila/celda, ni
/// los overlays por celda. Los defaults de rol siguen siendo autoridad de
/// <c>EstilosFilaPredeterminadosExplosionTests</c>; aquí sólo se comprueba que
/// el tema no los altera. La paleta es GLOBAL al proceso: la clase está
/// marcada [DoNotParallelize] y cada escenario restaura el preset y el
/// proyecto global de <see cref="FormatoHelper"/>.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormExplosionInsumosTemaTests
{
    private const string ModuloTitulo = ReportTitleModuleKeys.ExplosionInsumos;
    private const string ColorTituloUsuario = "#FEDCBA";

    private static readonly Color FondoBandaSeccion = Color.FromArgb(0x46, 0x82, 0xB4);
    private static readonly Color FondoTotal = Color.FromArgb(0xF0, 0xF0, 0xF0);
    private static readonly Color FondoTotalGeneral = Color.FromArgb(0x2D, 0x2D, 0x30);
    private static readonly Color TextoReferencia = Color.FromArgb(0x64, 0x64, 0x64);

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Explosión construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYHost_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // Reaplicar es una costura válida: el host ya se creó en el constructor
        // y debe haber capturado el BackColor tematizado ANTES de hospedarse.
        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{preset}: el fondo central del formulario es CenterBg.");

        var panelTop = escenario.Buscar("panelTop");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), panelTop.BackColor.ToArgb(),
            $"{preset}: la banda del título usa HeaderDark.");

        // El título lo posee EditableReportTitleHelper; aquí sólo se verifica
        // que el filtro y el cierre usen roles de la paleta con contraste.
        var filtro = (Label)escenario.Buscar("lblFiltro");
        Assert.AreEqual(Color.Transparent.ToArgb(), filtro.BackColor.ToArgb(),
            $"{preset}: el rótulo del filtro es transparente sobre el header.");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), filtro.ForeColor.ToArgb(),
            $"{preset}: el rótulo del filtro usa SubtitleText.");

        var combo = (ComboBox)escenario.Buscar("cmbFiltro");
        Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
            $"{preset}: el selector de filtro usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), combo.ForeColor.ToArgb(),
            $"{preset}: el texto del selector de filtro usa Ink.");
        Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle,
            $"{preset}: el selector de filtro pierde el estilo nativo.");

        var cerrar = (Button)escenario.Buscar("btnCerrar");
        Assert.AreEqual(paleta.Surface.ToArgb(), cerrar.BackColor.ToArgb(),
            $"{preset}: 'Cerrar' es un secundario sobre Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), cerrar.ForeColor.ToArgb(),
            $"{preset}: el texto de 'Cerrar' usa Ink2.");
        Assert.AreEqual(1, cerrar.FlatAppearance.BorderSize,
            $"{preset}: 'Cerrar' es un secundario con hairline sobre la banda.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), cerrar.FlatAppearance.BorderColor.ToArgb(),
            $"{preset}: el hairline de 'Cerrar' usa SurfaceBorder.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(), cerrar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{preset}: el hover de 'Cerrar' usa HoverBg.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), cerrar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{preset}: el presionado de 'Cerrar' usa SelBg.");

        // El host se crea DESPUÉS del BackColor tematizado y lo captura como
        // aire de la tarjeta.
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelTopHost").BackColor.ToArgb(),
            $"{preset}: el host del header captura CenterBg.");

        // El tema no agrega hosts ni cambia la topología del grid.
        Assert.AreEqual(1, escenario.Form.Controls.OfType<ChromeFlotanteHost>().Count(),
            $"{preset}: sólo existe el host del header.");
        Assert.AreSame(escenario.Form, escenario.Grid.Parent,
            $"{preset}: el grid sigue colgado del formulario.");
        Assert.AreEqual(DockStyle.Fill, escenario.Grid.Dock,
            $"{preset}: el grid conserva Dock.Fill.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TituloDeUsuario_YSuBotonDeEdicion_QuedanBajoElHelper(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset, sembrarTitulo: true);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarTituloDeUsuario(escenario.Form, preset.ToString());

        escenario.AplicarTema();
        escenario.AplicarTema();
        AssertarTituloDeUsuario(escenario.Form, $"{preset} tras reaplicar el tema");

        var titulo = (Label)escenario.Buscar("lblTitulo");
        Assert.IsTrue(Contraste(titulo.ForeColor, paleta.HeaderDark) >= 4.5,
            $"{preset}: título de usuario legible sobre HeaderDark " +
            $"({Contraste(titulo.ForeColor, paleta.HeaderDark):F2}:1).");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset);

        escenario.AplicarTema();
        Dictionary<string, int> primera = CapturarColores(escenario);

        escenario.AplicarTema();
        Dictionary<string, int> segunda = CapturarColores(escenario);

        CollectionAssert.AreEquivalent(primera.Keys.ToList(), segunda.Keys.ToList(),
            $"{preset}: mismas claves de color.");
        foreach (var par in primera)
        {
            Assert.AreEqual(par.Value, segunda[par.Key],
                $"{preset}: '{par.Key}' cambió al reaplicar el tema.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FiltroConservaItemsYSeleccion_AlReaplicarElTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset);

        // Sin Load: el handler privado se desengancha antes de fijar la
        // selección para no disparar GenerarExplosion (modal sin conceptos).
        escenario.PrepararFiltro(
            new[] { "Todos", "Materiales", "Mano de Obra", "Maquinaria", "Herramientas" },
            seleccionado: 2);

        var combo = (ComboBox)escenario.Buscar("cmbFiltro");
        string[] itemsAntes = combo.Items.Cast<object>().Select(i => i.ToString() ?? string.Empty).ToArray();
        int indiceAntes = combo.SelectedIndex;
        string textoAntes = combo.SelectedItem?.ToString() ?? string.Empty;

        escenario.AplicarTema();
        escenario.AplicarTema();

        CollectionAssert.AreEqual(itemsAntes, combo.Items.Cast<object>().Select(i => i.ToString() ?? string.Empty).ToArray(),
            $"{preset}: el tema no altera los items del filtro.");
        Assert.AreEqual(indiceAntes, combo.SelectedIndex,
            $"{preset}: el tema no altera SelectedIndex.");
        Assert.AreEqual(textoAntes, combo.SelectedItem?.ToString() ?? string.Empty,
            $"{preset}: el tema no altera la selección del filtro.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TemaReaplicado_NoEscribePersistenciaNiCambiaConteos(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset);
        escenario.ConfigurarGrid();

        // ConfigurarGrid crea/lee columnas y el helper del título pudo crear su
        // configuración: la baseline se toma DESPUÉS y con el tracker limpio.
        escenario.Contexto.ChangeTracker.Clear();
        Conteos antes = Contar(escenario.DbPath, escenario.Proyecto.Id);
        TituloSnapshot tituloAntes = LeerTitulo(escenario.DbPath, escenario.Proyecto.Id);
        List<ColumnaSnapshot> columnasAntes = LeerColumnas(escenario.DbPath, escenario.Proyecto.Id);

        Assert.AreEqual(7, antes.Columnas,
            $"{preset}: la baseline debe incluir las siete columnas persistidas.");
        Assert.AreEqual(1, antes.Titulos,
            $"{preset}: la baseline debe incluir la configuración del título.");
        Assert.AreEqual(1, antes.FormatosCelda,
            $"{preset}: la baseline debe incluir el overlay por celda.");

        escenario.AplicarTema();
        escenario.AplicarTemaGrid();
        escenario.AplicarTema();
        escenario.AplicarTemaGrid();

        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el tema no debe dejar cambios pendientes en el DbContext.");
        Assert.AreEqual(antes, Contar(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe crear/borrar columnas, títulos ni formatos.");
        Assert.AreEqual(tituloAntes, LeerTitulo(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe modificar la configuración persistida del título.");
        AssertarColumnasPersistidasIguales(columnasAntes, LeerColumnas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: configuración persistida de columnas");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Grid_ChromeSemanticaYOverlays_NoCambianConElTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ExplosionTemaEscenario(preset);
        escenario.ConfigurarGrid();
        escenario.SembrarFilasSemanticas();
        escenario.CargarOverlaysFormato();
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        DataGridView grid = escenario.Grid;

        var columnasAntes = grid.Columns.Cast<DataGridViewColumn>().Select(CapturarColumna).ToList();
        List<string> filasAntes = CapturarFilas(grid);
        var direccionOverlay = new ReportCellAddress("", "D:MATERIALES:MAT-01", "ImporteTotal");
        ReportStyleOverlay? overlayAntes = escenario.Form.ObtenerOverlayActual(direccionOverlay);

        Assert.AreEqual(5, grid.Rows.Count,
            $"{preset}: las filas sembradas para el test deben estar presentes.");
        Assert.AreEqual(FondoBandaSeccion.ToArgb(), grid.Rows[0].DefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: la banda de sección conserva su azul semántico.");
        Assert.AreEqual(FondoTotal.ToArgb(), grid.Rows[2].DefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: el total de sección conserva su gris semántico.");
        Assert.AreEqual(FondoTotalGeneral.ToArgb(), grid.Rows[3].DefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: el total general conserva su fondo oscuro semántico.");
        Assert.AreEqual(TextoReferencia.ToArgb(), grid.Rows[4].DefaultCellStyle.ForeColor.ToArgb(),
            $"{preset}: la referencia conserva su texto gris semántico.");
        Assert.IsNotNull(overlayAntes, $"{preset}: el overlay persistido debe cargarse.");
        Assert.AreEqual("#FF00AA", overlayAntes!.ColorFondo,
            $"{preset}: el overlay conserva su color persistido.");

        escenario.AplicarTemaGrid();
        escenario.AplicarTemaGrid();

        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{preset}: el fondo del grid usa Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{preset}: las líneas del grid usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{preset}: el encabezado conserva el pintado del tema.");

        DataGridViewCellStyle encabezado = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.BackColor.ToArgb(),
            $"{preset}: el fondo del encabezado usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.ForeColor.ToArgb(),
            $"{preset}: el texto del encabezado usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.SelectionBackColor.ToArgb(),
            $"{preset}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.SelectionForeColor.ToArgb(),
            $"{preset}: el texto seleccionado conserva Ink.");
        Font fuenteEncabezado = encabezado.Font
            ?? throw new AssertFailedException($"{preset}: el encabezado debe tener fuente del tema.");
        Assert.AreEqual("Segoe UI", fuenteEncabezado.Name,
            $"{preset}: el encabezado usa la tipografía del tema.");
        Assert.AreEqual(9f, fuenteEncabezado.Size,
            $"{preset}: el encabezado usa el tamaño del tema.");
        Assert.AreEqual(FontStyle.Bold, fuenteEncabezado.Style,
            $"{preset}: el encabezado del tema es negrita.");

        DataGridViewCellStyle encabezadosFila = grid.RowHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezadosFila.BackColor.ToArgb(),
            $"{preset}: la banda de encabezados de fila usa HeaderBg.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), encabezadosFila.ForeColor.ToArgb(),
            $"{preset}: el texto de los encabezados de fila usa Ink2.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), encabezadosFila.SelectionBackColor.ToArgb(),
            $"{preset}: el encabezado de fila seleccionado usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), encabezadosFila.SelectionForeColor.ToArgb(),
            $"{preset}: el texto seleccionado del encabezado de fila usa OnSelection.");

        AssertarColumnasIguales(columnasAntes,
            grid.Columns.Cast<DataGridViewColumn>().Select(CapturarColumna).ToList(),
            $"{preset}: metadatos/estilos de columna");
        CollectionAssert.AreEqual(filasAntes, CapturarFilas(grid),
            $"{preset}: el tema nunca recorre/pinta filas ni celdas del cuerpo.");

        ReportStyleOverlay? overlayDespues = escenario.Form.ObtenerOverlayActual(direccionOverlay);
        Assert.IsNotNull(overlayDespues, $"{preset}: el overlay en memoria sigue disponible.");
        Assert.AreEqual(overlayAntes, overlayDespues,
            $"{preset}: el overlay por celda no se reescribe con el tema.");

        Assert.AreEqual(1, escenario.Form.Controls.OfType<ChromeFlotanteHost>().Count(),
            $"{preset}: el tema de grid no agrega hosts.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static Dictionary<string, int> CapturarColores(ExplosionTemaEscenario escenario)
    {
        var combo = (ComboBox)escenario.Buscar("cmbFiltro");
        var cerrar = (Button)escenario.Buscar("btnCerrar");

        return new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["form"] = escenario.Form.BackColor.ToArgb(),
            ["panelTop"] = escenario.Buscar("panelTop").BackColor.ToArgb(),
            ["panelTopHost"] = escenario.Buscar("panelTopHost").BackColor.ToArgb(),
            ["lblFiltro.back"] = escenario.Buscar("lblFiltro").BackColor.ToArgb(),
            ["lblFiltro.fore"] = escenario.Buscar("lblFiltro").ForeColor.ToArgb(),
            ["cmbFiltro.back"] = combo.BackColor.ToArgb(),
            ["cmbFiltro.fore"] = combo.ForeColor.ToArgb(),
            ["cmbFiltro.flat"] = (int)combo.FlatStyle,
            ["btnCerrar.back"] = cerrar.BackColor.ToArgb(),
            ["btnCerrar.fore"] = cerrar.ForeColor.ToArgb(),
            ["btnCerrar.border"] = cerrar.FlatAppearance.BorderSize,
        };
    }

    private static void AssertarTituloDeUsuario(FormExplosionInsumos form, string contexto)
    {
        var titulo = (Label)form.Controls.Find("lblTitulo", searchAllChildren: true).Single();
        Assert.AreEqual("Explosión propia del usuario", titulo.Text,
            $"{contexto}: el texto del título lo administra EditableReportTitleHelper.");
        Assert.AreEqual(ColorTranslator.FromHtml(ColorTituloUsuario).ToArgb(),
            titulo.ForeColor.ToArgb(),
            $"{contexto}: el tema no debe pisar el color de título del usuario.");
        Assert.AreEqual(17f, titulo.Font.Size,
            $"{contexto}: el tamaño del título es del usuario.");
        Assert.AreEqual(FontStyle.Bold, titulo.Font.Style,
            $"{contexto}: la negrita del título es del usuario.");

        Control editar = form.Controls.Find($"btnEditarTituloReporte_{ModuloTitulo}", searchAllChildren: true)
            .FirstOrDefault()
            ?? throw new AssertFailedException(
                $"{contexto}: el título debe seguir bajo EditableReportTitleHelper (botón de edición ausente).");

        Assert.AreEqual(Color.Transparent.ToArgb(), editar.BackColor.ToArgb(),
            $"{contexto}: el botón de edición no se recolorea con el tema.");
        Assert.AreEqual(Color.White.ToArgb(), editar.ForeColor.ToArgb(),
            $"{contexto}: el glifo del botón de edición conserva el color del helper.");
    }

    private static ColumnaEstado CapturarColumna(DataGridViewColumn columna)
    {
        DataGridViewCellStyle estilo = columna.DefaultCellStyle;
        ColumnaExplosion? tag = columna.Tag as ColumnaExplosion;

        return new ColumnaEstado(
            columna.Name,
            columna.HeaderText,
            columna.Visible,
            columna.Width,
            columna.DisplayIndex,
            tag?.NombreInterno,
            tag?.Nombre,
            tag?.ColorFondo,
            tag?.ColorFuente,
            tag?.Visible,
            tag?.AnchoColumna,
            tag?.Orden,
            estilo.BackColor.ToArgb(),
            estilo.ForeColor.ToArgb(),
            estilo.Font?.Name ?? string.Empty,
            estilo.Font?.Size ?? 0f,
            estilo.Font?.Style ?? FontStyle.Regular,
            estilo.Alignment,
            estilo.WrapMode);
    }

    private static void AssertarColumnasIguales(
        IReadOnlyList<ColumnaEstado> antes,
        IReadOnlyList<ColumnaEstado> despues,
        string contexto)
    {
        Assert.AreEqual(antes.Count, despues.Count, $"{contexto}: cantidad de columnas.");
        for (int i = 0; i < antes.Count; i++)
        {
            Assert.AreEqual(antes[i], despues[i],
                $"{contexto}: la columna '{antes[i].Nombre}' cambió al reaplicar el tema.");
        }
    }

    private static void AssertarColumnasPersistidasIguales(
        IReadOnlyList<ColumnaSnapshot> antes,
        IReadOnlyList<ColumnaSnapshot> despues,
        string contexto)
    {
        Assert.AreEqual(antes.Count, despues.Count, $"{contexto}: cantidad de columnas.");
        for (int i = 0; i < antes.Count; i++)
        {
            Assert.AreEqual(antes[i], despues[i],
                $"{contexto}: la columna '{antes[i].NombreInterno}' cambió en la base.");
        }
    }

    private static List<string> CapturarFilas(DataGridView grid)
    {
        var firma = new List<string>();
        foreach (DataGridViewRow row in grid.Rows)
        {
            firma.Add($"F:{FirmaEstilo(row.DefaultCellStyle)}:H{row.Height}");
            foreach (DataGridViewCell cell in row.Cells)
                firma.Add($"C{cell.ColumnIndex}:{FirmaEstilo(cell.Style)}");
        }

        return firma;
    }

    private static string FirmaEstilo(DataGridViewCellStyle estilo)
        => string.Join("|",
            estilo.BackColor.ToArgb(),
            estilo.ForeColor.ToArgb(),
            estilo.SelectionBackColor.ToArgb(),
            estilo.SelectionForeColor.ToArgb(),
            estilo.Font?.Name ?? string.Empty,
            estilo.Font?.Size ?? 0f,
            estilo.Font?.Style ?? FontStyle.Regular,
            estilo.Alignment,
            estilo.WrapMode);

    private static Conteos Contar(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return new Conteos(
            ctx.ColumnasExplosion.Count(x => x.ProyectoId == proyectoId),
            ctx.ConfiguracionesTituloReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.FormatosCeldaReporte.Count(x => x.ProyectoId == proyectoId));
    }

    private static TituloSnapshot LeerTitulo(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        ConfiguracionTituloReporte cfg = ctx.ConfiguracionesTituloReporte
            .AsNoTracking()
            .Single(x => x.ProyectoId == proyectoId && x.Modulo == ModuloTitulo);
        return new TituloSnapshot(
            cfg.TextoTitulo, cfg.NombreFuente, cfg.TamanoFuente,
            cfg.Negrita, cfg.Cursiva, cfg.ColorTexto);
    }

    private static List<ColumnaSnapshot> LeerColumnas(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return ctx.ColumnasExplosion
            .AsNoTracking()
            .Where(x => x.ProyectoId == proyectoId)
            .OrderBy(x => x.Orden)
            .Select(x => new ColumnaSnapshot(
                x.NombreInterno, x.Nombre, x.Visible, x.AnchoColumna, x.Orden,
                x.ColorFondo, x.ColorFuente))
            .ToList();
    }

    private static double Contraste(Color a, Color b)
    {
        static double Luminancia(Color color)
        {
            static double Canal(int valor)
            {
                double s = valor / 255d;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
        }

        double la = Luminancia(a);
        double lb = Luminancia(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private sealed record ColumnaEstado(
        string Nombre,
        string HeaderText,
        bool Visible,
        int Width,
        int DisplayIndex,
        string? TagNombreInterno,
        string? TagNombre,
        string? TagColorFondo,
        string? TagColorFuente,
        bool? TagVisible,
        int? TagAncho,
        int? TagOrden,
        int BackColor,
        int ForeColor,
        string Fuente,
        float Tamano,
        FontStyle Estilo,
        DataGridViewContentAlignment Alineacion,
        DataGridViewTriState Wrap);

    private sealed record Conteos(int Columnas, int Titulos, int FormatosCelda);

    private sealed record TituloSnapshot(
        string TextoTitulo,
        string NombreFuente,
        float TamanoFuente,
        bool Negrita,
        bool Cursiva,
        string ColorTexto);

    private sealed record ColumnaSnapshot(
        string NombreInterno,
        string Nombre,
        bool Visible,
        int Ancho,
        int Orden,
        string? ColorFondo,
        string? ColorFuente);
}
