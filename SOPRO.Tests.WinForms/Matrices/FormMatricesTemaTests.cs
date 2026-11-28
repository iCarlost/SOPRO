using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.Tests.WinForms.Catalogos;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Matrices;

/// <summary>
/// Issue #211 — chrome del catálogo de matrices en los tres presets. El
/// escenario y las aserciones generales de chrome/rejilla/hosts viven en
/// <see cref="CatalogosTemaEscenario"/> y se reutilizan desde
/// <c>CatalogosTemaFormularioTests</c>; aquí se cubren las restricciones
/// propias de FormMatrices: banda de filtros con botones de opción, modo
/// embebido, título administrado por <c>EditableReportTitleHelper</c> y
/// formato persistido de columnas/celdas.
///
/// No se valida el color del título contra un token del tema: su valor es
/// configuración del usuario y el helper es su único dueño.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormMatricesTemaTests
{
    private const string ModuloTitulo = ReportTitleModuleKeys.CatalogoMatrices;
    private const string ColorTituloUsuario = "#FEDCBA";

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de matrices construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void BandaDeFiltros_ConBotonesDeOpcion_SeTematizaEnCadaPreset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CatalogosTemaEscenario(preset);
        var paleta = SoproTheme.GetPalette(preset);

        Form form = escenario.Crear(CatalogoBajoTema.Matrices);

        var filtros = (Panel)CatalogosTemaEntorno.Buscar(form, "panelFiltros");
        Assert.AreEqual(paleta.Surface, filtros.BackColor,
            $"{preset}: la banda de filtros debe usar la superficie del tema.");

        var rotulo = (Label)CatalogosTemaEntorno.Buscar(form, "lblBuscar");
        Assert.AreEqual(paleta.Ink2, rotulo.ForeColor,
            $"{preset}: el rótulo de búsqueda debe usar el texto secundario.");

        var caja = (TextBox)CatalogosTemaEntorno.Buscar(form, "txtBuscar");
        Assert.AreEqual(paleta.Surface, caja.BackColor, $"{preset}: fondo del campo de búsqueda.");
        Assert.AreEqual(paleta.Ink, caja.ForeColor, $"{preset}: texto del campo de búsqueda.");

        // Los cuatro botones de opción son chrome del filtro: sin el estilo
        // visual nativo, su cara y glifo adoptan los colores del preset.
        foreach (string nombre in new[] { "rbTodos", "rbSoloAPU", "rbSoloBasicos", "rbSoloCuadrillas" })
        {
            var boton = (RadioButton)CatalogosTemaEntorno.Buscar(form, nombre);
            Assert.IsFalse(boton.UseVisualStyleBackColor,
                $"{preset}: '{nombre}' debe usar los colores del tema.");
            Assert.AreEqual(paleta.Surface, boton.BackColor, $"{preset}: fondo de '{nombre}'.");
            Assert.AreEqual(paleta.Ink2, boton.ForeColor, $"{preset}: texto de '{nombre}'.");
        }

        // El filtro inicial (Todos) no cambia al vestir la banda.
        Assert.IsTrue(((RadioButton)CatalogosTemaEntorno.Buscar(form, "rbTodos")).Checked,
            $"{preset}: el catálogo debe arrancar en el filtro 'Todos'.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoEmbebido_OcultaElChromeExistente_YConservaElTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CatalogosTemaEscenario(preset);
        var paleta = SoproTheme.GetPalette(preset);

        var form = (FormMatrices)escenario.Registrar(
            new FormMatrices(escenario.Contexto, escenario.Proyecto.Id, modoEmbebido: true));

        var panelTop = (Panel)CatalogosTemaEntorno.Buscar(form, "panelTop");
        Assert.IsFalse(panelTop.Visible, $"{preset}: el modo embebido oculta la banda de título.");
        Assert.AreEqual(0, panelTop.Height, $"{preset}: la banda de título oculta no reserva alto.");

        var toolbar = (ToolStrip)CatalogosTemaEntorno.Buscar(form, "panelToolbar");
        ToolStripItem btnCerrar = toolbar.Items.Find("btnCerrar", searchAllChildren: true).Single();
        Assert.IsFalse(btnCerrar.Visible, $"{preset}: el modo embebido oculta el comando Cerrar.");

        var grid = (DataGridView)CatalogosTemaEntorno.Buscar(form, "dgvMatrices");
        Assert.AreEqual(DockStyle.Fill, grid.Dock,
            $"{preset}: en modo embebido la rejilla ocupa el cuerpo del formulario.");

        // El tema se aplica ANTES de ocultar el chrome: el fondo del form queda
        // capturado por los hosts flotantes y el chrome restante sigue teñido.
        Assert.AreEqual(paleta.CenterBg, form.BackColor,
            $"{preset}: fondo central del formulario embebido.");
        Assert.AreEqual(paleta.SecondaryBg,
            ((ToolStrip)CatalogosTemaEntorno.Buscar(form, "panelToolbar")).BackColor,
            $"{preset}: la barra de comandos conserva el tema en modo embebido.");
        Assert.AreEqual(paleta.Surface,
            ((Panel)CatalogosTemaEntorno.Buscar(form, "panelFiltros")).BackColor,
            $"{preset}: la banda de filtros conserva el tema en modo embebido.");
        Assert.AreEqual(paleta.HeaderBg,
            ((StatusStrip)CatalogosTemaEntorno.Buscar(form, "statusStrip")).BackColor,
            $"{preset}: el status conserva el tema en modo embebido.");
        Assert.AreEqual(paleta.Surface, grid.BackgroundColor,
            $"{preset}: la rejilla conserva el chrome del tema en modo embebido.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Titulo_ConColorDeUsuario_QuedaBajoEditableReportTitleHelper(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CatalogosTemaEscenario(preset, SembrarTituloDeUsuario);
        var paleta = SoproTheme.GetPalette(preset);

        Form form = escenario.Crear(CatalogoBajoTema.Matrices);
        AssertarTituloDeUsuario(form, preset.ToString());

        // Reconfigurar la rejilla no debe tocar el título ni su color.
        CatalogosTemaEntorno.InvocarConfigurarGrid(form, typeof(FormMatrices));
        AssertarTituloDeUsuario(form, $"{preset} tras ConfigurarGrid()");

        // Reconstruir el formulario vuelve a aplicar la MISMA configuración
        // persistida: el helper es el único dueño del texto/color.
        Form reconstruido = escenario.Crear(CatalogoBajoTema.Matrices);
        AssertarTituloDeUsuario(reconstruido, $"{preset} tras reconstruir");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FormatoPersistidoDeColumnasYCeldas_SobreviveAlTemaYLaReconfiguracion(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CatalogosTemaEscenario(preset, SembrarFormatoPersistido);

        List<ColumnaPersistida> columnasAntes = LeerColumnas(escenario.DbPath, escenario.Proyecto.Id);
        List<CeldaPersistida> celdasAntes = LeerCeldas(escenario.DbPath, escenario.Proyecto.Id);

        Form form = escenario.Crear(CatalogoBajoTema.Matrices);
        AssertarFormatoDeColumnas(form, $"{preset}: tras construir");

        CatalogosTemaEntorno.InvocarConfigurarGrid(form, typeof(FormMatrices));
        AssertarFormatoDeColumnas(form, $"{preset}: tras ConfigurarGrid()");

        Form reconstruido = escenario.Crear(CatalogoBajoTema.Matrices);
        AssertarFormatoDeColumnas(reconstruido, $"{preset}: tras reconstruir el formulario");

        // El tema es solo pintura: ni las columnas ni los overrides de celda se
        // reescriben en la base.
        CollectionAssert.AreEqual(columnasAntes, LeerColumnas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el formato persistido de columnas no debe cambiar.");
        CollectionAssert.AreEqual(celdasAntes, LeerCeldas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el formato persistido de celdas no debe cambiar.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void SembrarTituloDeUsuario(SOPROContext ctx, int proyectoId)
    {
        new ConfiguracionTituloReporteService(ctx).Guardar(
            proyectoId,
            ModuloTitulo,
            "Catálogo propio de matrices",
            "Segoe UI",
            18f,
            negrita: true,
            cursiva: false,
            ColorTituloUsuario);
        ctx.ChangeTracker.Clear();
    }

    private static void AssertarTituloDeUsuario(Form form, string contexto)
    {
        var titulo = (Label)CatalogosTemaEntorno.Buscar(form, "lblTitulo");
        Assert.AreEqual("Catálogo propio de matrices", titulo.Text,
            $"{contexto}: el texto del título lo administra EditableReportTitleHelper.");
        Assert.AreEqual(
            ColorTranslator.FromHtml(ColorTituloUsuario).ToArgb(),
            titulo.ForeColor.ToArgb(),
            $"{contexto}: el tema no debe pisar el color de título configurado por el usuario.");
        Assert.AreEqual(18f, titulo.Font.Size, $"{contexto}: el tamaño del título es del usuario.");
        Assert.AreEqual(FontStyle.Bold, titulo.Font.Style,
            $"{contexto}: la negrita del título es del usuario.");

        Control editar = form.Controls.Find($"btnEditarTituloReporte_{ModuloTitulo}", searchAllChildren: true)
            .FirstOrDefault()
            ?? throw new AssertFailedException(
                $"{contexto}: el título debe seguir bajo EditableReportTitleHelper (botón de edición ausente).");
        Assert.AreEqual(Color.Transparent, editar.BackColor,
            $"{contexto}: el botón de edición del título no se recolorea con el tema.");
    }

    private static void SembrarFormatoPersistido(SOPROContext ctx, int proyectoId)
    {
        ColumnasMatrizHelper.CrearColumnasPredeterminadas(ctx, proyectoId);

        ColumnaMatriz clave = ctx.ColumnasMatriz.Single(c =>
            c.ProyectoId == proyectoId && c.NombreInterno == "Clave");
        clave.ColorFondo = "#112233";
        clave.ColorFuente = "#FEDCBA";
        clave.NombreFuente = "Segoe UI";
        clave.TamanoFuente = 11;
        clave.Negrita = true;
        clave.Cursiva = true;
        clave.WrapTexto = true;
        clave.FormatoNumerico = string.Empty;
        clave.Alineacion = AlineacionColumna.Derecha;
        clave.AlineacionVertical = 2;
        clave.FechaModificacion = new DateTime(2026, 2, 2);

        ColumnaMatriz costo = ctx.ColumnasMatriz.Single(c =>
            c.ProyectoId == proyectoId && c.NombreInterno == "CostoDirecto");
        costo.ColorFondo = "#123456";
        costo.ColorFuente = "#F0E1D2";
        costo.NombreFuente = "Segoe UI";
        costo.TamanoFuente = 11;
        costo.Negrita = true;
        costo.Cursiva = true;
        costo.WrapTexto = true;
        costo.FormatoNumerico = "N3";
        costo.Alineacion = AlineacionColumna.Derecha;
        costo.AlineacionVertical = 2;
        costo.FechaModificacion = new DateTime(2026, 2, 2);

        ctx.SaveChanges();

        new FormatoReporteService(ctx).UpsertCelda(
            proyectoId,
            FormMatrices.FormatoTipoReporte,
            FormMatrices.FormatoVista,
            claveFila: "M:99",
            nombreColumna: "Descripcion",
            cambios: new ReportStyleOverlay(
                Negrita: true,
                ColorFuente: "#FEDCBA",
                ColorFondo: "#123456",
                Wrap: true,
                FormatoNumerico: "N3"));
        ctx.ChangeTracker.Clear();
    }

    private static void AssertarFormatoDeColumnas(Form form, string contexto)
    {
        var grid = (DataGridView)CatalogosTemaEntorno.Buscar(form, "dgvMatrices");

        AssertarColumna(
            grid, "col_Clave", "#112233", "#FEDCBA", string.Empty,
            aplicaFormato: false, contexto);

        AssertarColumna(
            grid, "col_CostoDirecto", "#123456", "#F0E1D2", "N3",
            aplicaFormato: true, contexto);
    }

    private static void AssertarColumna(
        DataGridView grid,
        string nombre,
        string fondo,
        string fuente,
        string formato,
        bool aplicaFormato,
        string contexto)
    {
        Assert.IsTrue(grid.Columns.Contains(nombre), $"{contexto}: debe existir la columna {nombre}.");

        DataGridViewCellStyle estilo = grid.Columns[nombre]!.DefaultCellStyle;
        Assert.AreEqual(ColorTranslator.FromHtml(fondo).ToArgb(), estilo.BackColor.ToArgb(),
            $"{contexto}: {nombre} conserva el fondo persistido.");
        Assert.AreEqual(ColorTranslator.FromHtml(fuente).ToArgb(), estilo.ForeColor.ToArgb(),
            $"{contexto}: {nombre} conserva la fuente persistida.");
        Assert.AreEqual("Segoe UI", estilo.Font!.Name, $"{contexto}: {nombre} conserva la familia.");
        Assert.AreEqual(11f, estilo.Font.Size, $"{contexto}: {nombre} conserva el tamaño.");
        Assert.AreEqual(FontStyle.Bold | FontStyle.Italic, estilo.Font.Style,
            $"{contexto}: {nombre} conserva negrita/cursiva.");
        Assert.AreEqual(DataGridViewContentAlignment.BottomRight, estilo.Alignment,
            $"{contexto}: {nombre} conserva la alineación.");
        Assert.AreEqual(DataGridViewTriState.True, estilo.WrapMode,
            $"{contexto}: {nombre} conserva el wrap.");

        if (aplicaFormato)
            Assert.AreEqual(formato, estilo.Format, $"{contexto}: {nombre} conserva el formato numérico.");
    }

    private static List<ColumnaPersistida> LeerColumnas(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return ctx.ColumnasMatriz.AsNoTracking()
            .Where(c => c.ProyectoId == proyectoId)
            .OrderBy(c => c.Orden)
            .Select(c => new ColumnaPersistida(
                c.NombreInterno, c.ColorFondo, c.ColorFuente, c.NombreFuente,
                c.TamanoFuente, c.Negrita, c.Cursiva, c.WrapTexto,
                c.FormatoNumerico, c.Alineacion, c.AlineacionVertical))
            .ToList();
    }

    private static List<CeldaPersistida> LeerCeldas(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return ctx.FormatosCeldaReporte.AsNoTracking()
            .Where(f => f.ProyectoId == proyectoId
                        && f.TipoReporte == FormMatrices.FormatoTipoReporte)
            .OrderBy(f => f.Id)
            .Select(f => new CeldaPersistida(
                f.ClaveVista, f.ClaveFila, f.NombreColumna,
                f.Fuente, f.TamanoFuente, f.Negrita, f.Cursiva,
                f.ColorFuente, f.ColorFondo, f.Wrap, f.FormatoNumerico))
            .ToList();
    }

    private sealed record ColumnaPersistida(
        string NombreInterno,
        string ColorFondo,
        string ColorFuente,
        string NombreFuente,
        int TamanoFuente,
        bool Negrita,
        bool Cursiva,
        bool WrapTexto,
        string FormatoNumerico,
        AlineacionColumna Alineacion,
        int AlineacionVertical);

    private sealed record CeldaPersistida(
        string ClaveVista,
        string ClaveFila,
        string NombreColumna,
        string? Fuente,
        float? TamanoFuente,
        bool? Negrita,
        bool? Cursiva,
        string? ColorFuente,
        string? ColorFondo,
        bool? Wrap,
        string? FormatoNumerico);
}
