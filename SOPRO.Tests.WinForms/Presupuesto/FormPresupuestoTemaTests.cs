using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Factories;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #223 — el tema de Presupuesto debe vestir chrome, hosts y cuadrícula
/// con la paleta activa en los tres presets, sin poseer el título editable ni
/// tocar la configuración de columnas/celdas/roles que pertenece al usuario.
///
/// Los escenarios construyen el <see cref="FormPresupuesto"/> real con SQLite
/// temporal. No se muestra la ventana ni se abre el diálogo modal de columnas:
/// los cambios de configuración se hacen por <see cref="BudgetColumnConfigurationService"/>
/// y se recargan por el seam existente <c>RecargarTrasDialogoColumnas()</c>.
/// </summary>
[STATestClass]
[DoNotParallelize] // Paleta global, FormatoHelper._proyectoActual y controles WinForms.
public class FormPresupuestoTemaTests
{
    private static readonly string[] Presets = { "claro-azul", "grafito", "claro-verde" };

    private const string ColumnaNueva = "ObservacionesTema";
    private const int AnchoClave = 137;
    private const int AnchoImporte = 211;
    private const int AnchoColumnaNueva = 173;

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            System.Threading.ApartmentState.STA,
            System.Threading.Thread.CurrentThread.GetApartmentState(),
            "Las pruebas que construyen FormPresupuesto deben ejecutarse en STA.");
    }

    // ═════════════════════════ Tokens y chrome ═════════════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_AplicaTokensDeFormChromeHostYGrid_EnLosTresPresets(string presetId)
    {
        if (!PresupuestoTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormPresupuesto.");

        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertTokens(escenario, paleta);
        AssertEncabezadosTematizados(escenario, paleta);
        AssertTituloEditableIntacto(escenario);

        // El tema es re-aplicable: perder los colores y volver a invocarlo los
        // restituye (no es una guarda de una sola pasada).
        escenario.Form.BackColor = Color.Red;
        escenario.PanelTop.BackColor = Color.Red;
        escenario.PanelToolbar.BackColor = Color.Red;
        escenario.WorkspaceToolbar.BackColor = Color.Red;
        escenario.Grid.BackgroundColor = Color.Red;
        var encabezado = escenario.Grid.ColumnHeadersDefaultCellStyle;
        encabezado.BackColor = Color.Red;
        encabezado.ForeColor = Color.Red;
        escenario.Grid.ColumnHeadersDefaultCellStyle = encabezado;

        escenario.AplicarTema();

        AssertTokens(escenario, paleta);
        AssertEncabezadosTematizados(escenario, paleta);
        AssertTituloEditableIntacto(escenario);

        string toolbarsAntes = escenario.CapturarToolbarsYWorkspace();
        string cuerpoAntes = escenario.CapturarCuerpoGrid();
        string geometriaAntes = escenario.CapturarGeometria();
        string tituloAntes = escenario.CapturarTitulo();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(toolbarsAntes, escenario.CapturarToolbarsYWorkspace(),
            $"{presetId}: el tema no debe cambiar estado de toolbars/workspace.");
        Assert.AreEqual(cuerpoAntes, escenario.CapturarCuerpoGrid(),
            $"{presetId}: el tema no debe tocar selección/edición/alturas/zebra del cuerpo.");
        Assert.AreEqual(geometriaAntes, escenario.CapturarGeometria(),
            $"{presetId}: el tema no debe cambiar geometría de hosts/split/grid.");
        Assert.AreEqual(tituloAntes, escenario.CapturarTitulo(),
            $"{presetId}: el tema no debe poseer el título editable.");
        AssertTokens(escenario, paleta);
        AssertEncabezadosTematizados(escenario, paleta);
    }

    // ═════════════════ Idempotencia y preservación total ═════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_EsIdempotente_YNoEscribeNiAlteraColumnasFormatosOverlaysNiRoles(string presetId)
    {
        if (!PresupuestoTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormPresupuesto.");

        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        PrepararCambiosDeUsuario(escenario);
        escenario.Form.RecargarTrasDialogoColumnas();
        System.Windows.Forms.Application.DoEvents();

        AssertConfiguracionAplicada(escenario);
        AssertEncabezadosTematizados(escenario, paleta);

        // Sincroniza el estado derivado del workspace (píldora activa/Enabled)
        // con la fila actual tras la recarga, antes de la foto de idempotencia.
        // Incluso esa primera reaplicación no puede escribir ni tocar cuerpo ni
        // geometría.
        string baseInicial = escenario.CapturarBase();
        string cuerpoInicial = escenario.CapturarCuerpoGrid();
        string geometriaInicial = escenario.CapturarGeometria();
        escenario.AplicarTema();
        Assert.AreEqual(baseInicial, escenario.CapturarBase(),
            $"{presetId}: la primera reaplicación del tema no debe escribir.");
        Assert.AreEqual(cuerpoInicial, escenario.CapturarCuerpoGrid(),
            $"{presetId}: la primera reaplicación no debe tocar el cuerpo del grid.");
        Assert.AreEqual(geometriaInicial, escenario.CapturarGeometria(),
            $"{presetId}: la primera reaplicación no debe tocar geometría/docks.");

        string baseAntes = escenario.CapturarBase();
        string tituloAntes = escenario.CapturarTitulo();
        string toolbarsAntes = escenario.CapturarToolbarsYWorkspace();
        string cuerpoAntes = escenario.CapturarCuerpoGrid();
        string geometriaAntes = escenario.CapturarGeometria();
        IReadOnlyList<EstadoColumnaGrid> columnasAntes = escenario.CapturarColumnas();

        var direccionOverlay = DireccionOverlay(escenario);
        var direccionNueva = DireccionColumnaNueva(escenario);
        ReportStyleOverlay? overlayAntes = escenario.Form.ObtenerOverlayActual(direccionOverlay);
        ReportStyleOverlay? efectivoAntes = escenario.Form.ObtenerEstiloEfectivo(direccionOverlay);
        ReportStyleOverlay? efectivoNuevaAntes = escenario.Form.ObtenerEstiloEfectivo(direccionNueva);

        Assert.IsNotNull(overlayAntes, "La precondición del escenario es un overlay de celda persistido.");
        Assert.IsNotNull(efectivoAntes, "La precondición es un estilo efectivo resoluble para la celda.");
        Assert.IsNotNull(efectivoNuevaAntes, "La precondición es un estilo efectivo para la columna nueva.");
        Assert.AreEqual("Consolas", efectivoNuevaAntes!.Fuente,
            "La columna nueva debe conservar fuente configurada.");
        Assert.AreEqual(11f, efectivoNuevaAntes.TamanoFuente,
            "La columna nueva debe conservar tamaño configurado.");

        int eventosPersistencia = 0;
        EventHandler manejador = (_, __) => eventosPersistencia++;
        FormatoHelper.ConfiguracionCambiada += manejador;
        try
        {
            escenario.AplicarTemaDosVeces();
        }
        finally
        {
            FormatoHelper.ConfiguracionCambiada -= manejador;
        }

        Assert.AreEqual(0, eventosPersistencia,
            $"{presetId}: el tema no debe disparar eventos de persistencia.");

        escenario.Contexto.ChangeTracker.DetectChanges();
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{presetId}: el tema no debe dejar cambios pendientes en el contexto del formulario.");

        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no debe escribir en la base (columnas, formatos, roles, título, economía).");
        Assert.AreEqual(tituloAntes, escenario.CapturarTitulo(),
            $"{presetId}: el título editable y su botón siguen siendo del helper.");
        Assert.AreEqual(toolbarsAntes, escenario.CapturarToolbarsYWorkspace(),
            $"{presetId}: el tema no debe alterar estado de toolbars/workspace.");
        Assert.AreEqual(cuerpoAntes, escenario.CapturarCuerpoGrid(),
            $"{presetId}: el tema no debe alterar selección/edición/alturas/zebra del cuerpo.");
        Assert.AreEqual(geometriaAntes, escenario.CapturarGeometria(),
            $"{presetId}: el tema no debe alterar geometría/docks.");

        AssertEstadoColumnasIgual(columnasAntes, escenario.CapturarColumnas(), presetId);
        Assert.AreEqual(overlayAntes, escenario.Form.ObtenerOverlayActual(direccionOverlay),
            $"{presetId}: el overlay de celda debe quedar idéntico.");
        Assert.AreEqual(efectivoAntes, escenario.Form.ObtenerEstiloEfectivo(direccionOverlay),
            $"{presetId}: el estilo efectivo (celda/rol/columna) debe quedar idéntico.");
        Assert.AreEqual(efectivoNuevaAntes, escenario.Form.ObtenerEstiloEfectivo(direccionNueva),
            $"{presetId}: el estilo efectivo de la columna nueva debe quedar idéntico.");

        AssertEncabezadosTematizados(escenario, paleta);
    }

    // ═══════════════ Recarga real: columnas nuevas/recreadas ═══════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void RecargaTrasCambios_RecreaColumnasConElTemaYConservaVisibilidadAnchoOrdenYEstilo(string presetId)
    {
        if (!PresupuestoTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormPresupuesto.");

        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        PrepararCambiosDeUsuario(escenario);
        escenario.Form.RecargarTrasDialogoColumnas();
        System.Windows.Forms.Application.DoEvents();

        AssertConfiguracionAplicada(escenario);

        // La recarga elimina y recrea TODAS las columnas de usuario. El estilo de
        // encabezado compartido debe seguir aplicándose a las recreadas, incluidas
        // las ocultas y la nueva.
        AssertEncabezadosTematizados(escenario, paleta);
        AssertEncabezadoTematizado(Columna(escenario, ColumnaNueva), paleta, "columna nueva");

        // La nueva columna se pinta con el formato de columna persistido al
        // resolver la cascada de la fila concepto.
        var efectivoNueva = escenario.Form.ObtenerEstiloEfectivo(DireccionColumnaNueva(escenario));
        Assert.IsNotNull(efectivoNueva);
        Assert.AreEqual("Consolas", efectivoNueva!.Fuente);
        Assert.AreEqual(11f, efectivoNueva.TamanoFuente);
        Assert.AreEqual(ReportTextAlignment.Derecha, efectivoNueva.AlineacionHorizontal);
        Assert.AreEqual(true, efectivoNueva.Wrap);

        // Visibilidad y orden del grid coinciden con la configuración persistida.
        AssertOrdenVisibleCoincideConBase(escenario);

        // Reaplicar el tema tras la recreación no altera los estados del usuario.
        string baseAntes = escenario.CapturarBase();
        IReadOnlyList<EstadoColumnaGrid> columnasAntes = escenario.CapturarColumnas();
        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(baseAntes, escenario.CapturarBase(), presetId);
        AssertEstadoColumnasIgual(columnasAntes, escenario.CapturarColumnas(), presetId);
        AssertEncabezadosTematizados(escenario, paleta);
    }

    // ═══════════════ Todas ocultas: columnas temporales ═══════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TodasOcultas_ColumnasTemporalesRecibenElTema_SinAsumirTagsNiRelleno(string presetId)
    {
        if (!PresupuestoTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormPresupuesto.");

        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        var factory = new ProjectDbContextFactory();

        var visibles = BudgetColumnConfigurationService
            .LoadColumns(factory, escenario.DbPath, escenario.Proyecto.Id)
            .Where(c => c.Visible)
            .ToList();

        Assert.IsTrue(visibles.Count > 0, "La precondición es un set inicial con columnas visibles.");
        foreach (var columna in visibles)
        {
            AssertCommitted(BudgetColumnConfigurationService.SetColumnVisibility(
                factory, escenario.DbPath, escenario.Proyecto.Id, columna.Id, visible: false));
        }

        escenario.Form.RecargarTrasDialogoColumnas();
        System.Windows.Forms.Application.DoEvents();

        // Fallback del cargador: 7 columnas base temporales; sin colRelleno.
        string[] nombresTemporales =
        {
            "col_Tipo", "col_Clave", "col_Descripcion", "col_Unidad",
            "col_Cantidad", "col_PrecioUnitario", "col_Importe",
        };
        CollectionAssert.AreEquivalent(
            nombresTemporales,
            escenario.Grid.Columns.Cast<DataGridViewColumn>()
                .Where(c => c.Name.StartsWith("col_", StringComparison.Ordinal))
                .Select(c => c.Name)
                .ToArray(),
            $"{presetId}: el grid debe mostrar las 7 columnas temporales del fallback.");
        Assert.IsNull(escenario.Grid.Columns["colRelleno"],
            $"{presetId}: el fallback no agrega colRelleno; el tema no debe asumirlo.");

        AssertEncabezadosTematizados(escenario, paleta);

        string baseAntes = escenario.CapturarBase();
        IReadOnlyList<EstadoColumnaGrid> columnasAntes = escenario.CapturarColumnas();

        // No debe lanzar por Tags temporales ni por no tener colRelleno.
        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(baseAntes, escenario.CapturarBase(), presetId);
        AssertEstadoColumnasIgual(columnasAntes, escenario.CapturarColumnas(), presetId);
        AssertEncabezadosTematizados(escenario, paleta);
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static void AssertTokens(PresupuestoTemaEscenario e, SoproTemaPaleta paleta)
    {
        AssertColor(paleta.CenterBg, e.Form.BackColor, "fondo del formulario");
        AssertColor(paleta.HeaderDark, e.PanelTop.BackColor, "panelTop");
        AssertColor(paleta.SubtitleText, e.LblProyecto.ForeColor, "lblProyecto");
        AssertColor(paleta.SecondaryBg, e.PanelToolbar.BackColor, "panelToolbar");
        AssertColor(paleta.SecondaryBg, e.WorkspaceToolbar.BackColor, "workspaceToolbar");
        AssertColor(paleta.CenterBg, e.PanelMatrices.BackColor, "panelMatrices");

        // Comandos principales en tinta plena; salida apagada.
        foreach (ToolStripItem item in ((ToolStrip)e.PanelToolbar).Items)
        {
            Color esperado = string.Equals(item.Name, "btnCerrar", StringComparison.Ordinal)
                ? paleta.Muted
                : paleta.Ink;
            AssertColor(esperado, item.ForeColor, $"item de toolbar principal {item.Name}");
        }

        // Workspace: rótulo y cierre apagados; píldoras de estado en tinta secundaria.
        foreach (ToolStripItem item in ((ToolStrip)e.WorkspaceToolbar).Items)
        {
            Color esperado = item.Name is "lblWorkspaceTitulo" or "btnWorkspaceCerrar"
                ? paleta.Muted
                : paleta.Ink2;
            AssertColor(esperado, item.ForeColor, $"item de toolbar del workspace {item.Name}");
        }

        AssertColor(paleta.Muted, e.BtnCerrar.ForeColor, "btnCerrar");
        AssertColor(paleta.HeaderBg, e.Status.BackColor, "statusStrip");
        AssertColor(paleta.Muted, e.Status.ForeColor, "texto de statusStrip");

        var etiquetasStatus = ((StatusStrip)e.Status).Items.OfType<ToolStripStatusLabel>().ToList();
        Assert.IsTrue(etiquetasStatus.Count > 0, "El status bar conserva sus etiquetas.");
        foreach (var etiqueta in etiquetasStatus)
        {
            Color esperado = string.Equals(etiqueta.Name, "lblCostoDirecto", StringComparison.Ordinal)
                ? paleta.Ink
                : paleta.Muted;
            AssertColor(esperado, etiqueta.ForeColor, $"etiqueta de status {etiqueta.Name}");
        }

        AssertColor(paleta.Surface, e.Grid.BackgroundColor, "fondo del grid");
        AssertColor(paleta.GridLine, e.Grid.GridColor, "líneas del grid");
        Assert.IsFalse(e.Grid.EnableHeadersVisualStyles, "Los encabezados no deben usar el estilo nativo.");

        var encabezado = e.Grid.ColumnHeadersDefaultCellStyle;
        AssertColor(paleta.HeaderBg, encabezado.BackColor, "fondo de encabezados");
        AssertColor(paleta.Ink, encabezado.ForeColor, "texto de encabezados");
        AssertColor(paleta.HeaderBg, encabezado.SelectionBackColor, "selección de encabezados");
        AssertColor(paleta.Ink, encabezado.SelectionForeColor, "texto seleccionado de encabezados");
        Assert.AreEqual(SoproTheme.Fonts.GridHeader.Name, encabezado.Font.Name, "fuente de encabezados");

        // Encabezados de fila: el tema re-mapea el gris duro del helper sin editarlo.
        var encabezadosFila = e.Grid.RowHeadersDefaultCellStyle;
        AssertColor(paleta.HeaderBg, encabezadosFila.BackColor, "fondo de encabezados de fila");
        AssertColor(paleta.Ink2, encabezadosFila.ForeColor, "texto de encabezados de fila");
        AssertColor(paleta.SelBg, encabezadosFila.SelectionBackColor, "selección de encabezados de fila");
        AssertColor(paleta.OnSelection, encabezadosFila.SelectionForeColor,
            "texto seleccionado de encabezados de fila");

        // DgvCeldaHelper fija la selección suave; el tema no la pisa.
        AssertColor(paleta.SelBg, e.Grid.DefaultCellStyle.SelectionBackColor, "selección de celdas");

        // Aire de los hosts: el chrome flotante se hospedó con el fondo del tema.
        Assert.IsNotNull(e.Form.PanelTopHost, "Debe existir el host del header.");
        Assert.IsNotNull(e.Form.PanelToolbarHost, "Debe existir el host de la toolbar.");
        Assert.IsNotNull(e.Form.WorkspaceToolbarHost, "Debe existir el host de la toolbar del workspace.");
        AssertColor(paleta.CenterBg, e.Form.PanelTopHost!.BackColor, "fondo del host del header");
        AssertColor(paleta.CenterBg, e.Form.PanelToolbarHost!.BackColor, "fondo del host de la toolbar");
        AssertColor(paleta.CenterBg, e.Form.WorkspaceToolbarHost!.BackColor,
            "fondo del host de la toolbar del workspace");
        AssertColor(e.PanelMatrices.BackColor, e.Form.WorkspaceToolbarHost.BackColor,
            "el aire del workspace coincide con panelMatrices");
        Assert.AreSame(e.PanelTop, e.Form.PanelTopHost.Superficie);
        Assert.AreSame(e.PanelToolbar, e.Form.PanelToolbarHost.Superficie);
        Assert.AreSame(e.WorkspaceToolbar, e.Form.WorkspaceToolbarHost.Superficie);
    }

    private static void AssertEncabezadosTematizados(PresupuestoTemaEscenario e, SoproTemaPaleta paleta)
    {
        foreach (DataGridViewColumn columna in e.Grid.Columns)
            AssertEncabezadoTematizado(columna, paleta, $"columna {columna.Name} (Visible={columna.Visible})");
    }

    private static void AssertEncabezadoTematizado(
        DataGridViewColumn columna,
        SoproTemaPaleta paleta,
        string contexto)
    {
        DataGridViewCellStyle estilo = PresupuestoTemaEscenario.EstiloEncabezadoHeredado(columna);

        AssertColor(paleta.HeaderBg, estilo.BackColor, $"{contexto}: fondo de encabezado");
        AssertColor(paleta.Ink, estilo.ForeColor, $"{contexto}: texto de encabezado");
        AssertColor(paleta.HeaderBg, estilo.SelectionBackColor, $"{contexto}: selección de encabezado");
        AssertColor(paleta.Ink, estilo.SelectionForeColor, $"{contexto}: texto seleccionado de encabezado");
        Assert.AreEqual(SoproTheme.Fonts.GridHeader.Name, estilo.Font.Name,
            $"{contexto}: fuente de encabezado");
        Assert.AreEqual(SoproTheme.Fonts.GridHeader.Size, estilo.Font.Size,
            $"{contexto}: tamaño de fuente de encabezado");
    }

    private static void AssertTituloEditableIntacto(PresupuestoTemaEscenario e)
    {
        Assert.AreEqual(PresupuestoTemaEscenario.TituloPersonalizado, e.LblTitulo.Text,
            "El texto del título lo posee EditableReportTitleHelper.");
        Assert.AreEqual(PresupuestoTemaEscenario.FuenteTituloPersonalizada, e.LblTitulo.Font.Name,
            "La fuente del título la posee EditableReportTitleHelper.");
        Assert.AreEqual(PresupuestoTemaEscenario.TamanoTituloPersonalizado, e.LblTitulo.Font.Size,
            "El tamaño del título lo posee EditableReportTitleHelper.");
        Assert.IsTrue(e.LblTitulo.Font.Bold && e.LblTitulo.Font.Italic,
            "El estilo del título lo posee EditableReportTitleHelper.");
        AssertColor(
            ColorTranslator.FromHtml(PresupuestoTemaEscenario.ColorTituloPersonalizado),
            e.LblTitulo.ForeColor,
            "color del título editable");

        Button? boton = e.BotonEditarTitulo();
        Assert.IsNotNull(boton, "El botón de edición del título lo crea el helper.");
        Assert.AreSame(e.PanelTop, boton!.Parent, "El botón de edición sigue en el header.");
        Assert.AreEqual(1, e.Form.Controls
            .Find("btnEditarTituloReporte_Presupuesto", searchAllChildren: true)
            .OfType<Button>()
            .Count(), "El tema no debe crear/duplicar el botón de edición del título.");
    }

    private static void PrepararCambiosDeUsuario(PresupuestoTemaEscenario e)
    {
        var factory = new ProjectDbContextFactory();
        var columnas = BudgetColumnConfigurationService
            .LoadColumns(factory, e.DbPath, e.Proyecto.Id)
            .ToDictionary(c => c.NombreInterno, StringComparer.OrdinalIgnoreCase);

        // Mezcla visible/oculta, anchos y orden atípicos.
        AssertCommitted(BudgetColumnConfigurationService.SetColumnVisibility(
            factory, e.DbPath, e.Proyecto.Id, columnas["Indirectos"].Id, visible: true, insertionIndex: 2));
        AssertCommitted(BudgetColumnConfigurationService.SetColumnVisibility(
            factory, e.DbPath, e.Proyecto.Id, columnas["Unidad"].Id, visible: false));
        AssertCommitted(BudgetColumnConfigurationService.UpdateWidth(
            factory, e.DbPath, e.Proyecto.Id, columnas["Clave"].Id, AnchoClave));
        AssertCommitted(BudgetColumnConfigurationService.UpdateWidth(
            factory, e.DbPath, e.Proyecto.Id, columnas["Importe"].Id, AnchoImporte));

        AssertCommitted(BudgetColumnConfigurationService.UpdateOrder(
            factory, e.DbPath, e.Proyecto.Id, new[]
            {
                new BudgetColumnOrderEntry(columnas["Descripcion"].Id, -900),
                new BudgetColumnOrderEntry(columnas["Clave"].Id, 700),
            }));

        // Fuente/color/alineación/wrap persistidos en una columna existente.
        AssertCommitted(BudgetColumnConfigurationService.ApplyColumnFormat(
            factory, e.DbPath, e.Proyecto.Id, columnas["PrecioUnitario"].Id,
            new BudgetColumnFormatDto
            {
                NombreFuente = "Consolas",
                TamanoFuente = 11,
                Negrita = true,
                Cursiva = true,
                Alineacion = AlineacionColumna.Derecha,
                ColorFuente = "#123456",
                ColorFondo = "#FEDCBA",
                WrapTexto = true,
                AlineacionVertical = 2,
            }));

        // Alta de columna con TODOS los campos de estilo/formato/totalización.
        AssertCommitted(BudgetColumnConfigurationService.AddColumn(
            factory, e.DbPath, e.Proyecto.Id,
            new BudgetColumnDefinitionDto
            {
                Nombre = "Observaciones tema",
                NombreInterno = ColumnaNueva,
                TipoColumna = TipoColumnaPersonalizada.Personal,
                TipoDato = TipoDatoColumna.Moneda,
                Formula = string.Empty,
                Visible = true,
                Imprimible = true,
                AnchoColumna = AnchoColumnaNueva,
                Totalizar = true,
                CondicionTotalizacion = string.Empty,
                FormatoNumerico = "#,##0.00",
                FormatoFecha = string.Empty,
                Alineacion = AlineacionColumna.Derecha,
                NombreFuente = "Consolas",
                TamanoFuente = 11,
                ColorFuente = "#123456",
                ColorFondo = "#FEDCBA",
                Negrita = true,
                Cursiva = true,
                WrapTexto = true,
                AlineacionVertical = 2,
            }));

        // El orden de la columna nueva también se fija por el servicio.
        var creada = BudgetColumnConfigurationService
            .LoadColumns(factory, e.DbPath, e.Proyecto.Id)
            .Single(c => string.Equals(c.NombreInterno, ColumnaNueva, StringComparison.OrdinalIgnoreCase));
        AssertCommitted(BudgetColumnConfigurationService.UpdateOrder(
            factory, e.DbPath, e.Proyecto.Id,
            new[] { new BudgetColumnOrderEntry(creada.Id, 650) }));
    }

    private static void AssertConfiguracionAplicada(PresupuestoTemaEscenario e)
    {
        Assert.IsFalse(Columna(e, "Unidad").Visible, "La columna oculta debe seguir oculta.");
        Assert.IsTrue(Columna(e, "Indirectos").Visible, "La columna mostrada debe seguir visible.");
        Assert.AreEqual(AnchoClave, Columna(e, "Clave").Width, "El ancho atípico debe persistir.");
        Assert.AreEqual(AnchoImporte, Columna(e, "Importe").Width, "El ancho atípico debe persistir.");
        Assert.AreEqual(AnchoColumnaNueva, Columna(e, ColumnaNueva).Width,
            "El ancho de la columna nueva debe persistir.");

        var nueva = (ColumnaPersonalizada)Columna(e, ColumnaNueva).Tag!;
        Assert.AreEqual(TipoDatoColumna.Moneda, nueva.TipoDato);
        Assert.AreEqual("Consolas", nueva.NombreFuente);
        Assert.AreEqual(11, nueva.TamanoFuente);
        Assert.AreEqual("#123456", nueva.ColorFuente);
        Assert.AreEqual("#FEDCBA", nueva.ColorFondo);
        Assert.IsTrue(nueva.Negrita);
        Assert.IsTrue(nueva.Cursiva);
        Assert.IsTrue(nueva.WrapTexto);
        Assert.AreEqual("#,##0.00", nueva.FormatoNumerico);
        Assert.IsTrue(nueva.Totalizar);
        Assert.AreEqual(AlineacionColumna.Derecha, nueva.Alineacion);
    }

    private static void AssertOrdenVisibleCoincideConBase(PresupuestoTemaEscenario e)
    {
        var factory = new ProjectDbContextFactory();
        string[] persistidas = BudgetColumnConfigurationService
            .LoadColumns(factory, e.DbPath, e.Proyecto.Id)
            .Where(c => c.Visible)
            .OrderBy(c => c.Orden)
            .ThenBy(c => c.Id)
            .Select(c => c.NombreInterno)
            .ToArray();

        string[] visiblesGrid = e.Grid.Columns.Cast<DataGridViewColumn>()
            .Where(c => c.Tag is ColumnaPersonalizada { Visible: true })
            .OrderBy(c => c.DisplayIndex)
            .Select(c => ((ColumnaPersonalizada)c.Tag!).NombreInterno)
            .ToArray();

        CollectionAssert.AreEqual(persistidas, visiblesGrid,
            "El orden visible del grid recargado debe ser el persistido.");
    }

    private static void AssertEstadoColumnasIgual(
        IReadOnlyList<EstadoColumnaGrid> esperado,
        IReadOnlyList<EstadoColumnaGrid> actual,
        string presetId)
    {
        Assert.HasCount(esperado.Count, actual, $"{presetId}: cambió el número de columnas.");
        for (int i = 0; i < esperado.Count; i++)
        {
            Assert.AreEqual(esperado[i].Nombre, actual[i].Nombre, $"{presetId}: orden de columnas.");
            Assert.AreEqual(esperado[i].Firma, actual[i].Firma,
                $"{presetId}: cambió el estado de la columna {esperado[i].Nombre}.");
            Assert.AreSame(esperado[i].Tag, actual[i].Tag,
                $"{presetId}: el Tag de {esperado[i].Nombre} debe conservar su identidad.");
            Assert.AreEqual(esperado[i].TipoTag, actual[i].TipoTag,
                $"{presetId}: cambió el tipo del Tag de {esperado[i].Nombre}.");
        }
    }

    private static DataGridViewColumn Columna(PresupuestoTemaEscenario e, string nombreInterno)
        => e.Grid.Columns.Cast<DataGridViewColumn>()
            .Single(c => c.Tag is ColumnaPersonalizada cfg
                && string.Equals(cfg.NombreInterno, nombreInterno, StringComparison.OrdinalIgnoreCase));

    private static ReportCellAddress DireccionOverlay(PresupuestoTemaEscenario e)
        => new(FormPresupuesto.FormatoVistaPresupuesto, e.ClaveFilaOverlay,
            PresupuestoTemaEscenario.ColumnaCeldaOverlay);

    private static ReportCellAddress DireccionColumnaNueva(PresupuestoTemaEscenario e)
        => new(FormPresupuesto.FormatoVistaPresupuesto, e.ClaveFilaOverlay, ColumnaNueva);

    private static void AssertCommitted(BudgetColumnConfigurationResult resultado)
        => Assert.AreEqual(
            BudgetOperationStatus.Committed,
            resultado.Status,
            resultado.Message ?? resultado.Diagnostic ?? "La operación de columnas no se confirmó.");

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return preset;
    }

    private static void AssertColor(Color esperado, Color real, string contexto)
        => Assert.AreEqual(esperado.ToArgb(), real.ToArgb(),
            $"{contexto}: se esperaba {esperado} y se obtuvo {real}.");
}
