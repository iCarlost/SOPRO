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
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Financiamiento;

/// <summary>
/// Issue #219 — tema de <see cref="FormFinanciamiento"/> sobre el formulario
/// vivo en los tres presets. El <c>Load</c> real carga parámetros, filas del
/// flujo, el estado «sin programa» y la configuración persistida de columnas;
/// por eso las aserciones se hacen después de <c>Show()</c>, no sobre un
/// formulario recién construido.
///
/// El tema es SOLO pintura: no toca cálculo, persistencia, valores de
/// parámetros, selección del modelo, resultados, metadatos de columnas,
/// estilos personalizados del usuario, overlays por celda ni los colores
/// semánticos de fila/interés que fija la carga del flujo.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset y el proyecto global de FormatoHelper.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FinanciamientoTemaTests
{
    private const string ModuloTitulo = ReportTitleModuleKeys.Financiamiento;
    private const string ColorTituloUsuario = "#FEDCBA";

    private static readonly Color FondoFilaNegativa = Color.FromArgb(255, 235, 235);
    private static readonly Color FondoFilaPositiva = Color.FromArgb(235, 255, 235);

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Financiamiento construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYHosts_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{preset}: el fondo central del formulario es CenterBg.");

        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.Buscar("panelTop").BackColor.ToArgb(),
            $"{preset}: la banda del título usa HeaderDark.");
        var proyecto = (Label)escenario.Buscar("lblProyecto");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), proyecto.ForeColor.ToArgb(),
            $"{preset}: el subtítulo de proyecto usa SubtitleText.");
        Assert.AreEqual(Color.Transparent.ToArgb(), proyecto.BackColor.ToArgb(),
            $"{preset}: el subtítulo de proyecto es transparente sobre el header.");

        var toolbar = (ToolStrip)escenario.Buscar("panelToolbar");
        Assert.AreEqual(paleta.SecondaryBg.ToArgb(), toolbar.BackColor.ToArgb(),
            $"{preset}: la banda de comandos usa SecondaryBg.");
        foreach (ToolStripItem item in toolbar.Items)
        {
            if (item is ToolStripComboBox)
                continue;

            Assert.AreEqual(paleta.SecondaryBg.ToArgb(), item.BackColor.ToArgb(),
                $"{preset}: fondo del comando '{item.Name}'.");
        }

        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.BuscarItem("btnCalcular").ForeColor.ToArgb(),
            $"{preset}: 'Calcular' usa Ink.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.BuscarItem("btnTransferir").ForeColor.ToArgb(),
            $"{preset}: 'Transferir' usa Ink.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.BuscarItem("btnCerrar").ForeColor.ToArgb(),
            $"{preset}: 'Cerrar' usa Muted.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.BuscarItem("btnConfigColumnas").ForeColor.ToArgb(),
            $"{preset}: 'Columnas' usa Ink.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.BuscarItem("lblModeloFinanciamiento").ForeColor.ToArgb(),
            $"{preset}: el rótulo 'Modelo:' usa Ink2.");

        var combo = (ToolStripComboBox)escenario.BuscarItem("cboModeloFinanciamiento");
        Assert.AreEqual(paleta.Surface.ToArgb(), combo.ComboBox.BackColor.ToArgb(),
            $"{preset}: el selector de modelo usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), combo.ComboBox.ForeColor.ToArgb(),
            $"{preset}: el texto del selector de modelo usa Ink.");
        Assert.AreEqual(FlatStyle.Flat, combo.ComboBox.FlatStyle,
            $"{preset}: el selector de modelo pierde el estilo nativo.");

        var status = (StatusStrip)escenario.Buscar("statusStrip");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), status.BackColor.ToArgb(),
            $"{preset}: la barra de estado usa HeaderBg.");
        Assert.AreEqual(paleta.Muted.ToArgb(), status.ForeColor.ToArgb(),
            $"{preset}: el texto de la barra de estado usa Muted.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.BuscarStatusItem("lblStatus").ForeColor.ToArgb(),
            $"{preset}: 'Listo.' usa Muted.");

        // Los hosts se crean DESPUÉS del BackColor tematizado y lo capturan
        // como aire de la tarjeta.
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelTopHost").BackColor.ToArgb(),
            $"{preset}: el host del header captura CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelToolbarHost").BackColor.ToArgb(),
            $"{preset}: el host de la toolbar captura CenterBg.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GruposEntradasYRadios_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelParams").BackColor.ToArgb(),
            $"{preset}: el carril de parámetros usa CenterBg.");
        Assert.AreEqual(paleta.SecondaryBg.ToArgb(), escenario.Buscar("panelResultado").BackColor.ToArgb(),
            $"{preset}: la banda de resultado usa SecondaryBg.");

        foreach (string nombre in new[] { "gbTasas", "gbContrato", "gbBaseCalculo", "gbResultado" })
        {
            var grupo = (GroupBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), grupo.BackColor.ToArgb(),
                $"{preset}: la tarjeta '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), grupo.ForeColor.ToArgb(),
                $"{preset}: los rótulos heredados de '{nombre}' usan Ink2.");
        }

        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Buscar("lblTasaEfectiva").ForeColor.ToArgb(),
            $"{preset}: la tasa efectiva derivada usa Ink.");
        foreach (string nombre in new[]
                 {
                     "lblInteresesNeg", "lblInteresesPos", "lblFinanciamientoNeto", "lblPorcentaje"
                 })
        {
            Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Buscar(nombre).ForeColor.ToArgb(),
                $"{preset}: el valor de resultado '{nombre}' usa Ink.");
        }
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Buscar("lblFechaCalculo").ForeColor.ToArgb(),
            $"{preset}: la fecha de cálculo usa Muted.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.Buscar("lblCostoDirectoRef").ForeColor.ToArgb(),
            $"{preset}: el rótulo de referencia de CD usa Ink2.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Buscar("lblCostoDirectoValor").ForeColor.ToArgb(),
            $"{preset}: el valor de referencia de CD usa Ink.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.Buscar("lblCostoIndirectoRef").ForeColor.ToArgb(),
            $"{preset}: el rótulo de referencia de CI usa Ink2.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Buscar("lblCostoIndirectoValor").ForeColor.ToArgb(),
            $"{preset}: el valor de referencia de CI usa Ink.");

        foreach (string nombre in new[]
                 {
                     "nudTIIE", "nudPuntos", "nudAnticipo", "nudPeriodosAmort", "nudDesfase"
                 })
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), nud.BackColor.ToArgb(),
                $"{preset}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), nud.ForeColor.ToArgb(),
                $"{preset}: el texto del editor '{nombre}' usa Ink.");

            if (nud.Controls.Count > 0)
            {
                Assert.AreEqual(paleta.Surface.ToArgb(), nud.Controls[0].BackColor.ToArgb(),
                    $"{preset}: los botones +/- de '{nombre}' siguen la superficie.");
            }
        }

        foreach (string nombre in new[] { "rbAcumulable", "rbSobreCD" })
        {
            Control radio = escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), radio.BackColor.ToArgb(),
                $"{preset}: el radio '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), radio.ForeColor.ToArgb(),
                $"{preset}: el radio '{nombre}' conserva tinta secundaria.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SinPrograma_ConservaDarkOrangeYEstadoDeAdvertencia_TrasReaplicar(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);

        var advertencia = (Label)escenario.Buscar("lblSinPrograma");
        var calcular = (ToolStripButton)escenario.BuscarItem("btnCalcular");

        Assert.IsTrue(advertencia.Visible,
            $"{preset}: sin programa la advertencia debe quedar visible.");
        Assert.AreEqual(Color.DarkOrange.ToArgb(), advertencia.ForeColor.ToArgb(),
            $"{preset}: la advertencia conserva el Color.DarkOrange exacto del Designer.");
        Assert.AreEqual(
            "⚠ No hay programa de obra. Genera el programa en el módulo de Programación.",
            advertencia.Text,
            $"{preset}: el texto de la advertencia no cambia.");
        Assert.IsFalse(calcular.Enabled,
            $"{preset}: sin programa 'Calcular' debe quedar deshabilitado.");

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.IsTrue(advertencia.Visible,
            $"{preset}: reaplicar el tema no oculta la advertencia.");
        Assert.AreEqual(Color.DarkOrange.ToArgb(), advertencia.ForeColor.ToArgb(),
            $"{preset}: reaplicar el tema no puede pisar el DarkOrange exacto.");
        Assert.IsFalse(calcular.Enabled,
            $"{preset}: reaplicar el tema no rehabilita 'Calcular' sin programa.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);

        escenario.AplicarTema();
        escenario.AplicarTemaGrid();
        Dictionary<string, int> primera = CapturarColores(escenario);

        escenario.AplicarTema();
        escenario.AplicarTemaGrid();
        Dictionary<string, int> segunda = CapturarColores(escenario);

        AssertarDiccionariosIguales(primera, segunda, $"{preset}: el tema debe ser idempotente");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ParametrosRadiosComboYResultados_NoCambianAlReaplicar(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);

        EstadoFormulario antes = CapturarEstado(escenario);
        escenario.AplicarTema();
        escenario.AplicarTema();
        EstadoFormulario despues = CapturarEstado(escenario);

        Assert.AreEqual(antes, despues,
            $"{preset}: reaplicar el tema no debe alterar parámetros, radios, combo, resultados ni el estado de la advertencia.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GridMetadatosEstilosYOverlays_NoCambianAlReaplicar(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        var grid = (DataGridView)escenario.Buscar("dgvFlujo");

        var columnasAntes = grid.Columns.Cast<DataGridViewColumn>().Select(CapturarColumna).ToList();
        int[] fondosFilasAntes = grid.Rows.Cast<DataGridViewRow>()
            .Select(r => r.DefaultCellStyle.BackColor.ToArgb()).ToArray();
        int[] interesesAntes = grid.Rows.Cast<DataGridViewRow>()
            .Select(r => r.Cells["colInteres"].Style.ForeColor.ToArgb()).ToArray();
        ReportStyleOverlay? overlayAntes = escenario.Form.ObtenerOverlayActual(
            new ReportCellAddress("", "PER:1", "colCD"));

        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{preset}: el fondo del grid usa Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{preset}: las líneas del grid usan GridLine.");
        DataGridViewCellStyle encabezado = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.BackColor.ToArgb(),
            $"{preset}: el fondo del encabezado usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.ForeColor.ToArgb(),
            $"{preset}: el texto del encabezado usa Ink.");

        Assert.AreEqual(5, grid.Rows.Count,
            $"{preset}: el Load debe haber cargado las cinco filas persistidas.");
        Assert.AreEqual(FondoFilaNegativa.ToArgb(), fondosFilasAntes[0],
            $"{preset}: la fila con saldo negativo conserva su fondo rojo semántico.");
        Assert.AreEqual(FondoFilaPositiva.ToArgb(), fondosFilasAntes[1],
            $"{preset}: la fila con saldo positivo conserva su fondo verde semántico.");
        Assert.AreEqual(Color.DarkGreen.ToArgb(), interesesAntes[1],
            $"{preset}: el interés positivo sobre saldo positivo conserva DarkGreen.");
        Assert.AreEqual(Color.DarkRed.ToArgb(), interesesAntes[4],
            $"{preset}: el interés positivo sobre saldo negativo conserva DarkRed.");

        Assert.AreEqual("CD personalizado", grid.Columns["colCD"].HeaderText,
            $"{preset}: el ancho/encabezado persistido de colCD se aplica en Load.");
        Assert.AreEqual(123, grid.Columns["colCD"].Width,
            $"{preset}: el ancho persistido de colCD se aplica en Load.");
        Assert.AreEqual(ColorTranslator.FromHtml("#123456").ToArgb(),
            grid.Columns["colCD"].DefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: el fondo persistido de colCD se aplica en Load.");
        Assert.AreEqual(ColorTranslator.FromHtml("#FEDCBA").ToArgb(),
            grid.Columns["colCD"].DefaultCellStyle.ForeColor.ToArgb(),
            $"{preset}: la fuente persistida de colCD se aplica en Load.");
        Assert.IsFalse(grid.Columns["colTasa"].Visible,
            $"{preset}: la visibilidad persistida de colTasa se aplica en Load.");

        Assert.IsNotNull(overlayAntes, $"{preset}: el overlay persistido de PER:1/colCD debe cargarse.");
        Assert.AreEqual("#FF00AA", overlayAntes!.ColorFondo,
            $"{preset}: el overlay conserva su color persistido.");

        escenario.AplicarTema();
        escenario.AplicarTemaGrid();
        escenario.AplicarTema();
        escenario.AplicarTemaGrid();

        var columnasDespues = grid.Columns.Cast<DataGridViewColumn>().Select(CapturarColumna).ToList();
        AssertarColumnasIguales(columnasAntes, columnasDespues, $"{preset}: metadatos/estilos de columna");
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{preset}: reaplicar el chrome del grid conserva Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{preset}: reaplicar el chrome del grid conserva GridLine.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: reaplicar el chrome del grid conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), grid.ColumnHeadersDefaultCellStyle.ForeColor.ToArgb(),
            $"{preset}: reaplicar el chrome del grid conserva Ink.");

        CollectionAssert.AreEqual(fondosFilasAntes, grid.Rows.Cast<DataGridViewRow>()
            .Select(r => r.DefaultCellStyle.BackColor.ToArgb()).ToArray(),
            $"{preset}: los fondos semánticos de fila no cambian al reaplicar el tema.");
        CollectionAssert.AreEqual(interesesAntes, grid.Rows.Cast<DataGridViewRow>()
            .Select(r => r.Cells["colInteres"].Style.ForeColor.ToArgb()).ToArray(),
            $"{preset}: los colores de interés no cambian al reaplicar el tema.");

        ReportStyleOverlay? overlayDespues = escenario.Form.ObtenerOverlayActual(
            new ReportCellAddress("", "PER:1", "colCD"));
        Assert.IsNotNull(overlayDespues, $"{preset}: el overlay en memoria sigue disponible.");
        Assert.AreEqual(overlayAntes, overlayDespues,
            $"{preset}: el overlay por celda no se reescribe con el tema.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TituloDeUsuario_QuedaBajoEditableReportTitleHelper(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset, sembrarTitulo: true);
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
    public void TemaReaplicado_NoEscribePersistenciaNiCambiaConteos(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FinanciamientoTemaEscenario(preset);

        // El helper del título y el Load persisten/leen configuración: la
        // baseline se toma DESPUÉS de Show() y con el tracker limpio.
        escenario.Contexto.ChangeTracker.Clear();
        Conteos antes = Contar(escenario.DbPath, escenario.Proyecto.Id);
        ConfiguracionSnapshot configAntes = LeerConfiguracion(escenario.DbPath, escenario.Proyecto.Id);
        TituloSnapshot tituloAntes = LeerTitulo(escenario.DbPath, escenario.Proyecto.Id);
        List<ColumnaSnapshot> columnasAntes = LeerColumnas(escenario.DbPath, escenario.Proyecto.Id);

        Assert.AreEqual(5, antes.FilasFlujo,
            $"{preset}: la baseline debe incluir las filas del flujo.");
        Assert.AreEqual(1, antes.FormatosCelda,
            $"{preset}: la baseline debe incluir el overlay por celda.");
        Assert.AreEqual(15, antes.Columnas,
            $"{preset}: la baseline debe incluir las quince columnas persistidas.");

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el tema no debe dejar cambios pendientes en el DbContext.");
        Assert.AreEqual(antes, Contar(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe crear/borrar filas de configuración, flujo, columnas ni formatos.");
        Assert.AreEqual(configAntes, LeerConfiguracion(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe reescribir la configuración de financiamiento.");
        Assert.AreEqual(tituloAntes, LeerTitulo(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe modificar la configuración persistida del título.");
        AssertarColumnasPersistidasIguales(columnasAntes, LeerColumnas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: configuración persistida de columnas");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static Dictionary<string, int> CapturarColores(FinanciamientoTemaEscenario escenario)
    {
        var colores = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["form"] = escenario.Form.BackColor.ToArgb(),
            ["panelTop"] = escenario.Buscar("panelTop").BackColor.ToArgb(),
            ["lblProyecto.fore"] = escenario.Buscar("lblProyecto").ForeColor.ToArgb(),
            ["lblProyecto.back"] = escenario.Buscar("lblProyecto").BackColor.ToArgb(),
            ["panelToolbar"] = escenario.Buscar("panelToolbar").BackColor.ToArgb(),
            ["panelTopHost"] = escenario.Buscar("panelTopHost").BackColor.ToArgb(),
            ["panelToolbarHost"] = escenario.Buscar("panelToolbarHost").BackColor.ToArgb(),
            ["statusStrip"] = escenario.Buscar("statusStrip").BackColor.ToArgb(),
            ["statusStrip.fore"] = escenario.Buscar("statusStrip").ForeColor.ToArgb(),
            ["lblStatus"] = escenario.BuscarStatusItem("lblStatus").ForeColor.ToArgb(),
        };

        var toolbar = (ToolStrip)escenario.Buscar("panelToolbar");
        foreach (ToolStripItem item in toolbar.Items)
        {
            colores[$"toolbar.{item.Name}.back"] = item.BackColor.ToArgb();
            colores[$"toolbar.{item.Name}.fore"] = item.ForeColor.ToArgb();
        }

        foreach (string nombre in new[] { "gbTasas", "gbContrato", "gbBaseCalculo", "gbResultado" })
        {
            colores[$"{nombre}.back"] = escenario.Buscar(nombre).BackColor.ToArgb();
            colores[$"{nombre}.fore"] = escenario.Buscar(nombre).ForeColor.ToArgb();
        }

        foreach (string nombre in new[] { "nudTIIE", "nudPuntos", "nudAnticipo", "nudPeriodosAmort", "nudDesfase" })
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            colores[$"{nombre}.back"] = nud.BackColor.ToArgb();
            colores[$"{nombre}.fore"] = nud.ForeColor.ToArgb();
        }

        foreach (string nombre in new[] { "rbAcumulable", "rbSobreCD" })
            colores[$"{nombre}.fore"] = escenario.Buscar(nombre).ForeColor.ToArgb();

        var grid = (DataGridView)escenario.Buscar("dgvFlujo");
        colores["grid.background"] = grid.BackgroundColor.ToArgb();
        colores["grid.gridColor"] = grid.GridColor.ToArgb();
        colores["grid.header.back"] = grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb();
        colores["grid.header.fore"] = grid.ColumnHeadersDefaultCellStyle.ForeColor.ToArgb();
        colores["grid.default.back"] = grid.DefaultCellStyle.BackColor.ToArgb();
        colores["grid.default.fore"] = grid.DefaultCellStyle.ForeColor.ToArgb();
        colores["grid.alternating.back"] = grid.AlternatingRowsDefaultCellStyle.BackColor.ToArgb();

        return colores;
    }

    private static void AssertarDiccionariosIguales(
        IReadOnlyDictionary<string, int> antes,
        IReadOnlyDictionary<string, int> despues,
        string contexto)
    {
        CollectionAssert.AreEquivalent(antes.Keys.ToList(), despues.Keys.ToList(),
            $"{contexto}: mismas claves de color.");
        foreach (var par in antes)
        {
            Assert.AreEqual(par.Value, despues[par.Key],
                $"{contexto}: '{par.Key}' cambió al reaplicar el tema.");
        }
    }

    private static EstadoFormulario CapturarEstado(FinanciamientoTemaEscenario escenario)
    {
        var grid = (DataGridView)escenario.Buscar("dgvFlujo");
        var combo = (ToolStripComboBox)escenario.BuscarItem("cboModeloFinanciamiento");
        var advertencia = (Label)escenario.Buscar("lblSinPrograma");

        return new EstadoFormulario(
            ((NumericUpDown)escenario.Buscar("nudTIIE")).Value,
            ((NumericUpDown)escenario.Buscar("nudPuntos")).Value,
            ((NumericUpDown)escenario.Buscar("nudAnticipo")).Value,
            ((NumericUpDown)escenario.Buscar("nudPeriodosAmort")).Value,
            ((NumericUpDown)escenario.Buscar("nudDesfase")).Value,
            ((NumericUpDown)escenario.Buscar("nudPeriodosAmort")).Enabled,
            ((RadioButton)escenario.Buscar("rbAcumulable")).Checked,
            ((RadioButton)escenario.Buscar("rbSobreCD")).Checked,
            combo.SelectedIndex,
            combo.SelectedItem?.ToString() ?? string.Empty,
            escenario.Buscar("lblTasaEfectiva").Text,
            escenario.Buscar("lblInteresesNeg").Text,
            escenario.Buscar("lblInteresesPos").Text,
            escenario.Buscar("lblFinanciamientoNeto").Text,
            escenario.Buscar("lblPorcentaje").Text,
            escenario.Buscar("lblFechaCalculo").Text,
            escenario.Buscar("lblProyecto").Text,
            escenario.Buscar("lblCostoDirectoValor").Text,
            escenario.Buscar("lblCostoIndirectoValor").Text,
            advertencia.Visible,
            advertencia.ForeColor.ToArgb(),
            ((ToolStripButton)escenario.BuscarItem("btnCalcular")).Enabled,
            ((ToolStripButton)escenario.BuscarItem("btnTransferir")).Enabled,
            grid.Rows.Count);
    }

    private static ColumnaEstado CapturarColumna(DataGridViewColumn columna)
    {
        DataGridViewCellStyle estilo = columna.DefaultCellStyle;
        ColumnaFinanciamiento? tag = columna.Tag as ColumnaFinanciamiento;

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
            estilo.Font?.Style ?? FontStyle.Regular);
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

    private static void AssertarTituloDeUsuario(FormFinanciamiento form, string contexto)
    {
        var titulo = (Label)form.Controls.Find("lblTitulo", searchAllChildren: true).Single();
        Assert.AreEqual("Financiamiento propio del usuario", titulo.Text,
            $"{contexto}: el texto del título lo administra EditableReportTitleHelper.");
        Assert.AreEqual(ColorTranslator.FromHtml(ColorTituloUsuario).ToArgb(),
            titulo.ForeColor.ToArgb(),
            $"{contexto}: el tema no debe pisar el color de título del usuario.");
        Assert.AreEqual(18f, titulo.Font.Size,
            $"{contexto}: el tamaño del título es del usuario.");
        Assert.AreEqual(FontStyle.Bold, titulo.Font.Style,
            $"{contexto}: la negrita del título es del usuario.");

        Control editar = form.Controls.Find($"btnEditarTituloReporte_{ModuloTitulo}", searchAllChildren: true)
            .FirstOrDefault()
            ?? throw new AssertFailedException(
                $"{contexto}: el título debe seguir bajo EditableReportTitleHelper (botón de edición ausente).");
        Assert.AreEqual(Color.Transparent.ToArgb(), editar.BackColor.ToArgb(),
            $"{contexto}: el botón de edición no se recolorea con el tema.");
    }

    private static Conteos Contar(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return new Conteos(
            ctx.ConfiguracionesFinanciamiento.Count(x => x.ProyectoId == proyectoId),
            ctx.FilasFlujoCajaFinanciamiento.Count(x => x.Configuracion.ProyectoId == proyectoId),
            ctx.ColumnasFinanciamiento.Count(x => x.ProyectoId == proyectoId),
            ctx.FormatosCeldaReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.ConfiguracionesTituloReporte.Count(x => x.ProyectoId == proyectoId));
    }

    private static ConfiguracionSnapshot LeerConfiguracion(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        ConfiguracionFinanciamiento cfg = ctx.ConfiguracionesFinanciamiento
            .AsNoTracking()
            .Single(x => x.ProyectoId == proyectoId);
        return new ConfiguracionSnapshot(
            cfg.TasaTIIE,
            cfg.PuntosAdicionales,
            cfg.PorcentajeAnticipo,
            cfg.PeriodosAmortizacionAnticipo,
            cfg.DesfaseCobro,
            cfg.BaseCalculo,
            cfg.InteresesNegativos,
            cfg.InteresesPositivos,
            cfg.FinanciamientoNeto,
            cfg.PorcentajeCalculado,
            cfg.FechaCalculo);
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
        return ctx.ColumnasFinanciamiento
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

    private sealed record EstadoFormulario(
        decimal Tiie,
        decimal Puntos,
        decimal Anticipo,
        decimal PeriodosAmort,
        decimal Desfase,
        bool PeriodosAmortHabilitado,
        bool Acumulable,
        bool SobreCD,
        int ComboIndice,
        string ComboTexto,
        string TasaEfectiva,
        string InteresesNegativos,
        string InteresesPositivos,
        string FinanciamientoNeto,
        string Porcentaje,
        string FechaCalculo,
        string Proyecto,
        string CostoDirectoReferencia,
        string CostoIndirectoReferencia,
        bool SinProgramaVisible,
        int SinProgramaColor,
        bool CalcularHabilitado,
        bool TransferirHabilitado,
        int Filas);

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
        FontStyle Estilo);

    private sealed record Conteos(
        int Configuraciones,
        int FilasFlujo,
        int Columnas,
        int FormatosCelda,
        int Titulos);

    private sealed record ConfiguracionSnapshot(
        decimal Tiie,
        decimal Puntos,
        decimal Anticipo,
        int PeriodosAmort,
        int Desfase,
        string BaseCalculo,
        decimal InteresesNegativos,
        decimal InteresesPositivos,
        decimal FinanciamientoNeto,
        decimal PorcentajeCalculado,
        DateTime? FechaCalculo);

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
        string ColorFondo,
        string ColorFuente);
}
