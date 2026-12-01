using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Forms.Disenador;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Reportes;

/// <summary>
/// Issue #233 — tema de <see cref="FormPlantillaReporte"/> y del diseñador PDF
/// lazy en ClaroAzul, Grafito claro y ClaroVerde.
///
/// El formulario se construye SIN <c>Show()</c>/Load sobre un proyecto SQLite
/// temporal con plantilla y elementos YA sembrados (de modo que
/// <c>ObtenerOCrearPlantilla</c> no escriba). Se cubre el tema antes y después
/// de la inicialización REAL del diseñador lazy por su costura
/// (<c>InicializarDisenadorPdf</c>, con handle y pestaña con tamaño), sin
/// ejecutar el <c>Shown</c> completo.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo y elimina la base temporal.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class PlantillaReporteTemaTests
{
    private static readonly string[] ZonasClasicas =
    {
        "EncIzq", "EncCen", "EncDer", "PieIzq", "PieCen", "PieDer",
    };

    private static readonly string[] BotonesZona =
    {
        "btnEncIzq", "btnEncCen", "btnEncDer", "btnPieIzq", "btnPieCen", "btnPieDer",
    };

    private static readonly string[] EtiquetasClasicas =
    {
        "lblZonasEnc", "lblAltEnc", "lblZonasPie", "lblAltPie",
        "lblTipoZona", "lblContenido", "lblCamposDisp", "lblRutaImagen",
        "lblFuente", "lblTama\u00f1o", "lblAlineacion", "lblCamposInfo",
        "lblElabaro", "lblReviso", "lblAutorizo", "lblDependencia",
        "lblNumContrato", "lblLicitacion", "lblTextoLibre1", "lblTextoLibre2",
    };

    private static readonly string[] CajasTextoClasicas =
    {
        "txtContenidoZona", "txtElabaro", "txtReviso", "txtAutorizo",
        "txtDependencia", "txtNumContrato", "txtLicitacion",
        "txtTextoLibre1", "txtTextoLibre2",
    };

    private static readonly string[] CombosClasicos =
    {
        "cboTipoZona", "cboFuente", "cboAlineacion",
    };

    private static readonly string[] NumericosClasicos =
    {
        "nudAltEncabezado", "nudAltPie", "nudTama\u00f1o",
    };

    private static readonly string[] EtiquetasPropsDisenador =
    {
        "lblContenido", "lblFuente", "lblTamano", "lblColor",
        "lblAlineacion", "lblPosicion", "lblZOrder",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de la plantilla de reporte construyen controles WinForms y deben correr en STA.");
    }

    // ═════════════════════════════ Construcción y lazy ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaTemaYNoCreaNiInicializaElDisenadorLazy(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{presetId}: el cuerpo del formulario usa CenterBg.");
        AssertarTabsClasicas(escenario, paleta);
        Assert.AreEqual(0, ContarControles<UcDisenador>(escenario.Pagina("tabDisenadorPdf")),
            $"{presetId}: el constructor no debe crear el UcDisenador lazy.");
        Assert.IsNull(escenario.Disenador,
            $"{presetId}: el campo _ucDisenador debe seguir nulo antes de activar la pestaña PDF.");

        int guardadosAntes = escenario.SaveChangesCount;
        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.IsNull(escenario.Disenador,
            $"{presetId}: reaplicar el tema no debe crear el diseñador PDF.");
        Assert.AreEqual(0, ContarControles<UcDisenador>(escenario.Pagina("tabDisenadorPdf")),
            $"{presetId}: reaplicar el tema no debe agregar un UcDisenador a la pestaña PDF.");
        Assert.AreEqual(guardadosAntes, escenario.SaveChangesCount,
            $"{presetId}: reaplicar el tema sin diseñador no debe ejecutar SaveChanges.");

        var tabConfig = (TabControl)escenario.Buscar("tabConfig");
        Assert.AreEqual(3, tabConfig.TabPages.Count,
            $"{presetId}: el tema no agrega ni quita pestañas.");
        Assert.AreEqual(TabDrawMode.Normal, tabConfig.DrawMode,
            $"{presetId}: la banda de pestañas sigue siendo nativa.");
        CollectionAssert.AreEqual(
            new[] { "PDF \u2014 Encabezado libre", "Excel \u2014 Encabezado cl\u00e1sico", "Campos disponibles" },
            tabConfig.TabPages.Cast<TabPage>().Select(p => p.Text).ToArray(),
            $"{presetId}: el tema no cambia los textos de las pestañas.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_AntesDeInicializarDisenador_ConservaEstadoModeloYBase(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset);

        List<string> estadoAntes = CapturarEstado(escenario.Form);
        string baseAntes = escenario.SnapshotBaseDatos();
        string modeloAntes = escenario.SnapshotPlantillaModelo();

        escenario.AplicarTema();
        escenario.AplicarTema();

        CollectionAssert.AreEqual(estadoAntes, CapturarEstado(escenario.Form),
            $"{presetId}: el tema no debe alterar pestaña, splitter, valores, rangos, " +
            "textos, estado ni geometría de los controles.");
        Assert.AreEqual(baseAntes, escenario.SnapshotBaseDatos(),
            $"{presetId}: el tema no debe alterar la plantilla ni los elementos persistidos.");
        Assert.AreEqual(modeloAntes, escenario.SnapshotPlantillaModelo(),
            $"{presetId}: el tema no debe alterar el modelo de plantilla cargado.");
        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: el tema no debe ejecutar SaveChanges.");
        Assert.IsNull(escenario.Disenador,
            $"{presetId}: el tema no debe inicializar el diseñador PDF ausente.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_DespuesDeInicializarDisenador_ConservaUnicoDisenadorEstadoModeloYBase(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset, inicializarDisenadorPdf: true);

        UcDisenador uc = escenario.Disenador
            ?? throw new AssertFailedException($"{presetId}: el diseñador PDF no quedó inicializado.");
        Assert.AreEqual(1, ContarControles<UcDisenador>(escenario.Pagina("tabDisenadorPdf")),
            $"{presetId}: debe existir exactamente un UcDisenador en la pestaña PDF.");
        Assert.IsTrue(escenario.DisenadorInicializado(),
            $"{presetId}: el diseñador debe haber cargado la plantilla desde la base.");

        var cvEnc = (CanvasPanel)escenario.Buscar("cvEnc");
        var cvPie = (CanvasPanel)escenario.Buscar("cvPie");
        Assert.AreEqual(2, cvEnc.Elementos.Count,
            $"{presetId}: el encabezado del diseñador carga sus dos elementos sembrados.");
        Assert.AreEqual(1, cvPie.Elementos.Count,
            $"{presetId}: el pie del diseñador carga su elemento sembrado.");

        List<string> estadoAntes = CapturarEstado(escenario.Form);
        string modeloDisenadorAntes = escenario.SnapshotModeloDisenador();
        string modeloPlantillaAntes = escenario.SnapshotPlantillaModelo();
        string baseAntes = escenario.SnapshotBaseDatos();
        int guardadosAntes = escenario.SaveChangesCount;

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreSame(uc, escenario.Disenador,
            $"{presetId}: reaplicar el tema no reemplaza el UcDisenador ya inicializado.");
        Assert.AreEqual(1, ContarControles<UcDisenador>(escenario.Pagina("tabDisenadorPdf")),
            $"{presetId}: reaplicar el tema no debe duplicar el diseñador PDF.");
        CollectionAssert.AreEqual(estadoAntes, CapturarEstado(escenario.Form),
            $"{presetId}: el tema no debe alterar pestaña, splitter, valores, textos, " +
            "estado ni geometría del formulario ni del diseñador.");
        Assert.AreEqual(modeloDisenadorAntes, escenario.SnapshotModeloDisenador(),
            $"{presetId}: el tema no debe alterar zona activa, alturas, snap, colores, " +
            "fuentes, posiciones, capas, bytes de imagen ni colores de canvas.");
        Assert.AreEqual(modeloPlantillaAntes, escenario.SnapshotPlantillaModelo(),
            $"{presetId}: el tema no debe alterar el modelo de plantilla.");
        Assert.AreEqual(baseAntes, escenario.SnapshotBaseDatos(),
            $"{presetId}: el tema no debe alterar la plantilla ni los elementos persistidos.");
        Assert.AreEqual(guardadosAntes, escenario.SaveChangesCount,
            $"{presetId}: el tema no debe ejecutar SaveChanges.");
    }

    // ═════════════════════════ Zonas clásicas y editor PDF ═════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ZonasClasicas_MantienenIndicadorActivo_AntesYDespuesDelTema(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset);
        var tabConfig = (TabControl)escenario.Buscar("tabConfig");
        tabConfig.SelectedTab = escenario.Pagina("tabEncPie");
        escenario.Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();

        string baseAntes = escenario.SnapshotBaseDatos();
        foreach (string zona in ZonasClasicas)
            SeleccionarZonaClasica(escenario, zona);

        escenario.AplicarTema();
        escenario.AplicarTema();

        foreach (string zona in ZonasClasicas)
            SeleccionarZonaClasica(escenario, zona);

        // Una zona no inicial debe sobrevivir a una reaplicación del tema.
        SeleccionarZonaClasica(escenario, "PieDer");
        escenario.AplicarTema();
        Assert.AreEqual("PieDer", Convert.ToString(
                escenario.LeerCampoPrivado(escenario.Form, "_zonaActual"), CultureInfo.InvariantCulture),
            $"{presetId}: el tema no debe devolver la zona clásica activa a la predeterminada.");
        AssertarIndicadorDeZonaUnico(escenario.Form, "PieDer", presetId);

        Assert.AreEqual(baseAntes, escenario.SnapshotBaseDatos(),
            $"{presetId}: cambiar de zona y aplicar el tema no debe alterar la base.");
        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: cambiar de zona y aplicar el tema no debe ejecutar SaveChanges.");
        Assert.IsNull(escenario.Disenador,
            $"{presetId}: las zonas clásicas no deben inicializar el diseñador PDF.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void DisenadorPdf_SeleccionSnapZonaYColorPersonalizado_SobrevivenAlTema(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset, inicializarDisenadorPdf: true);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        UcDisenador uc = escenario.Disenador
            ?? throw new AssertFailedException($"{presetId}: el diseñador PDF no quedó inicializado.");

        var cvEnc = (CanvasPanel)escenario.Buscar("cvEnc");
        var cvPie = (CanvasPanel)escenario.Buscar("cvPie");
        var btnColor = (Button)escenario.Buscar("btnColor");
        ToolStripButton snap = ObtenerBotonSnap(escenario);

        // ── Selección y color personalizado del usuario ────────────────────
        ElementoCanvas texto = cvEnc.Elementos.Single(e => e.Tipo == TipoElemento.TextoLibre);
        cvEnc.SeleccionarExterno(texto);
        int colorTexto = texto.ColorTexto.ToArgb();
        Assert.AreEqual(colorTexto, btnColor.BackColor.ToArgb(),
            $"{presetId}: btnColor muestra el color del elemento seleccionado (#C81E1E), no un color del tema.");
        Assert.AreNotEqual(SoproTheme.GetPalette(preset).SelBg.ToArgb(), btnColor.BackColor.ToArgb(),
            $"{presetId}: btnColor no debe caer en el token de selección del tema.");

        escenario.AplicarTema();
        Assert.AreSame(texto, cvEnc.ElementoSeleccionado,
            $"{presetId}: el tema no debe perder la selección del canvas.");
        Assert.AreEqual(colorTexto, btnColor.BackColor.ToArgb(),
            $"{presetId}: reaplicar el tema no debe pisar el color elegido por el usuario.");
        Assert.AreEqual("#C81E1E", texto.ColorTextoHex,
            $"{presetId}: el modelo del elemento conserva el color personalizado.");

        // ── Snap apagado/encendido ──────────────────────────────────────────
        snap.Checked = false;
        escenario.InvocarMetodoPrivado(uc, "TsBtnSnap_Click", uc, EventArgs.Empty);
        Assert.IsFalse(SnapActivo(uc),
            $"{presetId}: el snap debe quedar apagado al desmarcarlo.");
        Color snapApagado = snap.ForeColor;
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), snapApagado.ToArgb(),
            $"{presetId}: el snap apagado usa el token de subtítulo del tema.");
        AssertarContraste(snapApagado, paleta.HeaderDark, 4.5,
            $"{presetId}: indicador de snap apagado sobre la barra del diseñador");
        string textoApagado = snap.Text ?? string.Empty;

        escenario.AplicarTema();
        Assert.IsFalse(snap.Checked,
            $"{presetId}: el tema no debe volver a marcar el snap.");
        Assert.IsFalse(SnapActivo(uc),
            $"{presetId}: el tema no debe reactivar el snap.");
        Assert.AreEqual(snapApagado.ToArgb(), snap.ForeColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el indicador visual del snap apagado.");
        Assert.AreEqual(textoApagado, snap.Text,
            $"{presetId}: el tema no debe cambiar el texto del snap apagado.");

        snap.Checked = true;
        escenario.InvocarMetodoPrivado(uc, "TsBtnSnap_Click", uc, EventArgs.Empty);
        Color snapEncendido = snap.ForeColor;
        Assert.AreEqual(paleta.SidebarActive.ToArgb(), snapEncendido.ToArgb(),
            $"{presetId}: el snap encendido usa el token de ítem activo del tema.");
        AssertarContraste(snapEncendido, paleta.HeaderDark, 4.5,
            $"{presetId}: indicador de snap encendido sobre la barra del diseñador");
        Assert.AreNotEqual(snapApagado.ToArgb(), snapEncendido.ToArgb(),
            $"{presetId}: el snap encendido y apagado deben distinguirse visualmente.");
        string textoEncendido = snap.Text ?? string.Empty;

        escenario.AplicarTema();
        Assert.IsTrue(snap.Checked,
            $"{presetId}: el tema no debe desmarcar el snap activo.");
        Assert.IsTrue(SnapActivo(uc),
            $"{presetId}: el tema no debe apagar el snap activo.");
        Assert.AreEqual(snapEncendido.ToArgb(), snap.ForeColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el indicador visual del snap activo.");
        Assert.AreEqual(textoEncendido, snap.Text,
            $"{presetId}: el tema no debe cambiar el texto del snap activo.");

        // ── Zona activa del diseñador y color de un elemento del pie ───────
        Assert.IsTrue(cvEnc.EsActivo, $"{presetId}: el encabezado es la zona activa inicial.");
        Assert.IsFalse(cvPie.EsActivo, $"{presetId}: el pie está inactivo al inicio.");

        var toolbar = (ToolStrip)escenario.Buscar("tsToolbar");
        var zonaDrop = toolbar.Items["tsDdZona"] as ToolStripDropDownButton
            ?? throw new AssertFailedException($"{presetId}: no se encontró el selector de zona del diseñador.");
        var menuPie = zonaDrop.DropDownItems["tsMenuPie"] as ToolStripMenuItem
            ?? throw new AssertFailedException($"{presetId}: no se encontró la opción de pie de página.");
        menuPie.PerformClick();

        Assert.AreEqual("PieDePagina", Convert.ToString(
                escenario.LeerCampoPrivado(uc, "_zona"), CultureInfo.InvariantCulture),
            $"{presetId}: el menú de zona debe activar el pie de página.");
        Assert.IsTrue(cvPie.EsActivo, $"{presetId}: el pie queda activo tras cambiar de zona.");
        Assert.IsFalse(cvEnc.EsActivo, $"{presetId}: el encabezado queda inactivo tras cambiar de zona.");
        Assert.AreEqual(Color.White.ToArgb(), cvPie.BackColor.ToArgb(),
            $"{presetId}: el canvas activo conserva su superficie blanca.");
        Color encInactivo = cvEnc.BackColor;
        Assert.AreNotEqual(Color.White.ToArgb(), encInactivo.ToArgb(),
            $"{presetId}: al desactivarse, el canvas del encabezado toma su tinte inactivo.");

        ElementoCanvas etiqueta = cvPie.Elementos.Single();
        cvPie.SeleccionarExterno(etiqueta);
        int colorEtiqueta = etiqueta.ColorTexto.ToArgb();
        Assert.AreEqual(colorEtiqueta, btnColor.BackColor.ToArgb(),
            $"{presetId}: btnColor muestra el color del elemento del pie seleccionado.");

        string modeloAntes = escenario.SnapshotModeloDisenador();
        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreEqual(modeloAntes, escenario.SnapshotModeloDisenador(),
            $"{presetId}: el tema no debe alterar zona activa, snap, selección, canvas ni modelos " +
            "de los elementos del diseñador.");
        Assert.AreEqual("PieDePagina", Convert.ToString(
                escenario.LeerCampoPrivado(uc, "_zona"), CultureInfo.InvariantCulture),
            $"{presetId}: el tema no debe cambiar la zona activa del diseñador.");
        Assert.IsTrue(cvPie.EsActivo,
            $"{presetId}: el tema no debe desactivar el pie seleccionado.");
        Assert.AreSame(etiqueta, cvPie.ElementoSeleccionado,
            $"{presetId}: el tema no debe perder la selección del pie.");
        Assert.AreEqual(colorEtiqueta, btnColor.BackColor.ToArgb(),
            $"{presetId}: reaplicar el tema no debe pisar el color del elemento del pie.");
        Assert.AreEqual(encInactivo.ToArgb(), cvEnc.BackColor.ToArgb(),
            $"{presetId}: el tema no debe repintar el canvas del encabezado.");
        Assert.AreEqual(Color.White.ToArgb(), cvPie.BackColor.ToArgb(),
            $"{presetId}: el tema no debe repintar el canvas activo del pie.");

        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: selección, snap, zona y tema no deben ejecutar SaveChanges.");
    }

    // ═════════════════════════════ Chrome y contraste ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYContraste_EditorClasico_UsaLosTokensDelTema(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.AplicarTema();

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{presetId}: el cuerpo del formulario usa CenterBg.");
        Assert.AreEqual(paleta.SecondaryBg.ToArgb(),
            ((Panel)escenario.Buscar("panelBottom")).BackColor.ToArgb(),
            $"{presetId}: el pie de acciones usa la superficie secundaria del tema.");

        foreach (string grupo in new[]
                 {
                     "grpEncabezado", "grpPie", "grpEditorZona", "grpFormato", "grpDatosProyecto",
                 })
        {
            var caja = (GroupBox)escenario.Buscar(grupo);
            Assert.AreEqual(paleta.Surface.ToArgb(), caja.BackColor.ToArgb(),
                $"{presetId}: el grupo '{grupo}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), caja.ForeColor.ToArgb(),
                $"{presetId}: el título del grupo '{grupo}' usa Ink.");
            AssertarContraste(caja.ForeColor, caja.BackColor, 4.5,
                $"{presetId}: título de '{grupo}'");
        }

        foreach (string nombre in EtiquetasClasicas.Where(n => n != "lblCamposInfo"))
        {
            var etiqueta = (Label)escenario.Buscar(nombre);
            Color esperado = nombre == "lblRutaImagen" ? paleta.Muted : paleta.Ink2;
            Assert.AreEqual(esperado.ToArgb(), etiqueta.ForeColor.ToArgb(),
                $"{presetId}: el rótulo '{nombre}' usa el token de texto del tema.");
            AssertarContraste(etiqueta.ForeColor, FondoEfectivo(etiqueta), 4.5,
                $"{presetId}: rótulo '{nombre}' sobre su superficie");
        }

        // Aviso informativo: acento de marca del tema (≥4.5:1 sobre Surface).
        var aviso = (Label)escenario.Buscar("lblCamposInfo");
        Assert.AreEqual(paleta.Brand.ToArgb(), aviso.ForeColor.ToArgb(),
            $"{presetId}: el aviso de campos usa el acento de marca del tema.");
        AssertarContraste(aviso.ForeColor, FondoEfectivo(aviso), 4.5,
            $"{presetId}: aviso de campos sobre su superficie");

        foreach (string nombre in CajasTextoClasicas)
        {
            var caja = (TextBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), caja.BackColor.ToArgb(),
                $"{presetId}: el campo '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), caja.ForeColor.ToArgb(),
                $"{presetId}: el texto del campo '{nombre}' usa Ink.");
            AssertarContraste(caja.ForeColor, caja.BackColor, 4.5,
                $"{presetId}: texto de '{nombre}'");
        }

        foreach (string nombre in CombosClasicos)
        {
            var combo = (ComboBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
                $"{presetId}: el combo '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), combo.ForeColor.ToArgb(),
                $"{presetId}: el combo '{nombre}' usa Ink.");
            AssertarContraste(combo.ForeColor, combo.BackColor, 4.5,
                $"{presetId}: texto del combo '{nombre}'");
        }

        foreach (string nombre in NumericosClasicos)
        {
            var numerico = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), numerico.BackColor.ToArgb(),
                $"{presetId}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), numerico.ForeColor.ToArgb(),
                $"{presetId}: el editor '{nombre}' usa Ink.");
            Assert.IsTrue(numerico.Controls.Count > 0,
                $"{presetId}: '{nombre}' debe exponer su superficie de edición interna.");
            Assert.AreEqual(paleta.Surface.ToArgb(), numerico.Controls[0].BackColor.ToArgb(),
                $"{presetId}: la superficie interna de '{nombre}' usa Surface.");
            AssertarContraste(numerico.ForeColor, numerico.BackColor, 4.5,
                $"{presetId}: texto de '{nombre}'");
        }

        var lista = (ListBox)escenario.Buscar("lstCampos");
        Assert.AreEqual(paleta.Surface.ToArgb(), lista.BackColor.ToArgb(),
            $"{presetId}: la lista de campos usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), lista.ForeColor.ToArgb(),
            $"{presetId}: la lista de campos usa Ink.");
        AssertarContraste(lista.ForeColor, lista.BackColor, 4.5,
            $"{presetId}: texto de la lista de campos");

        foreach (var casilla in new[] { (CheckBox)escenario.Buscar("chkNegrita"), (CheckBox)escenario.Buscar("chkCursiva") })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), casilla.BackColor.ToArgb(),
                $"{presetId}: la casilla '{casilla.Name}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), casilla.ForeColor.ToArgb(),
                $"{presetId}: la casilla '{casilla.Name}' usa Ink2.");
            AssertarContraste(casilla.ForeColor, FondoEfectivo(casilla), 4.5,
                $"{presetId}: texto de la casilla '{casilla.Name}'");
        }

        var guardar = (Button)escenario.Buscar("btnGuardar");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), guardar.BackColor.ToArgb(),
            $"{presetId}: Guardar usa el relleno de marca del tema.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), guardar.ForeColor.ToArgb(),
            $"{presetId}: Guardar usa OnBrand.");
        AssertarContraste(guardar.ForeColor, guardar.BackColor, 4.5,
            $"{presetId}: texto de Guardar");

        var cerrar = (Button)escenario.Buscar("btnCerrar");
        Assert.AreEqual(paleta.Surface.ToArgb(), cerrar.BackColor.ToArgb(),
            $"{presetId}: Cerrar es una salida neutral sobre Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), cerrar.ForeColor.ToArgb(),
            $"{presetId}: Cerrar usa el texto neutral del tema.");
        AssertarContraste(cerrar.ForeColor, cerrar.BackColor, 4.5,
            $"{presetId}: texto de Cerrar");

        foreach (string nombre in BotonesZona.Concat(new[] { "btnInsertarCampo", "btnSeleccionarImagen" }))
        {
            var boton = (Button)escenario.Buscar(nombre);
            AssertarContraste(boton.ForeColor, boton.BackColor, 4.5,
                $"{presetId}: texto del botón '{nombre}'");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYContraste_DisenadorPdf_UsaLosTokensDelTema(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset, inicializarDisenadorPdf: true);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.AplicarTema();

        var toolbar = (ToolStrip)escenario.Buscar("tsToolbar");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), toolbar.BackColor.ToArgb(),
            $"{presetId}: la barra del diseñador usa HeaderDark del tema.");
        foreach (ToolStripItem item in toolbar.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Text)) continue;

            Color esperado = item switch
            {
                ToolStripLabel => paleta.SubtitleText,
                ToolStripButton { Name: "tsBtnSnap" } botonSnap =>
                    botonSnap.Checked ? paleta.SidebarActive : paleta.SubtitleText,
                _ => paleta.OnHeader,
            };
            Assert.AreEqual(esperado.ToArgb(), item.ForeColor.ToArgb(),
                $"{presetId}: el texto '{item.Text}' de la barra usa el token de chrome del tema.");
            AssertarContraste(item.ForeColor, toolbar.BackColor, 4.5,
                $"{presetId}: texto '{item.Text}' de la barra del diseñador");
        }

        var props = (Panel)escenario.Buscar("pnlProps");
        Assert.AreEqual(paleta.Surface.ToArgb(), props.BackColor.ToArgb(),
            $"{presetId}: el panel de propiedades usa Surface.");

        foreach (string nombre in EtiquetasPropsDisenador)
        {
            var etiqueta = (Label)escenario.Buscar(nombre);
            Color esperado = nombre is "lblPosicion" or "lblZOrder" ? paleta.Muted : paleta.Ink2;
            Assert.AreEqual(esperado.ToArgb(), etiqueta.ForeColor.ToArgb(),
                $"{presetId}: el rótulo '{nombre}' del diseñador usa el token de texto del tema.");
            AssertarContraste(etiqueta.ForeColor, FondoEfectivo(etiqueta), 4.5,
                $"{presetId}: rótulo '{nombre}' del diseñador");
        }

        var sinSeleccion = (Label)escenario.Buscar("lblSinSeleccion");
        Assert.AreEqual(paleta.Muted.ToArgb(), sinSeleccion.ForeColor.ToArgb(),
            $"{presetId}: el aviso de sin selección usa Muted.");
        AssertarContraste(sinSeleccion.ForeColor, FondoEfectivo(sinSeleccion), 4.5,
            $"{presetId}: aviso de sin selección");

        var cabecera = (Panel)escenario.Buscar("pnlPropsHeader");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), cabecera.BackColor.ToArgb(),
            $"{presetId}: la cabecera de propiedades usa HeaderDark del tema.");
        var titulo = (Label)escenario.Buscar("lblPropsTitle");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), titulo.ForeColor.ToArgb(),
            $"{presetId}: el título PROPIEDADES usa OnHeader del tema.");
        AssertarContraste(titulo.ForeColor, cabecera.BackColor, 4.5,
            $"{presetId}: título PROPIEDADES sobre la cabecera");

        var txtContenido = (TextBox)escenario.Buscar("txtContenido");
        Assert.AreEqual(paleta.Surface.ToArgb(), txtContenido.BackColor.ToArgb(),
            $"{presetId}: el contenido del elemento usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), txtContenido.ForeColor.ToArgb(),
            $"{presetId}: el contenido del elemento usa Ink.");
        AssertarContraste(txtContenido.ForeColor, txtContenido.BackColor, 4.5,
            $"{presetId}: texto del contenido del elemento");

        var numTamano = (NumericUpDown)escenario.Buscar("numTamano");
        Assert.AreEqual(paleta.Surface.ToArgb(), numTamano.BackColor.ToArgb(),
            $"{presetId}: el tamaño de fuente usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), numTamano.ForeColor.ToArgb(),
            $"{presetId}: el tamaño de fuente usa Ink.");
        Assert.IsTrue(numTamano.Controls.Count > 0,
            $"{presetId}: el tamaño de fuente expone su superficie de edición interna.");
        Assert.AreEqual(paleta.Surface.ToArgb(), numTamano.Controls[0].BackColor.ToArgb(),
            $"{presetId}: la superficie interna del tamaño de fuente usa Surface.");

        var cboFuente = (ComboBox)escenario.Buscar("cboFuente");
        Assert.AreEqual(paleta.Surface.ToArgb(), cboFuente.BackColor.ToArgb(),
            $"{presetId}: el selector de fuente usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), cboFuente.ForeColor.ToArgb(),
            $"{presetId}: el selector de fuente usa Ink.");
        AssertarContraste(cboFuente.ForeColor, cboFuente.BackColor, 4.5,
            $"{presetId}: selector de fuente del diseñador");

        var cboAlineacion = (ComboBox)escenario.Buscar("cboAlineacion");
        Assert.AreEqual(paleta.Surface.ToArgb(), cboAlineacion.BackColor.ToArgb(),
            $"{presetId}: el selector de alineación usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), cboAlineacion.ForeColor.ToArgb(),
            $"{presetId}: el selector de alineación usa Ink.");
        AssertarContraste(cboAlineacion.ForeColor, cboAlineacion.BackColor, 4.5,
            $"{presetId}: selector de alineación del diseñador");

        foreach (var casilla in new[] { (CheckBox)escenario.Buscar("chkNegrita"), (CheckBox)escenario.Buscar("chkCursiva") })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), casilla.BackColor.ToArgb(),
                $"{presetId}: la casilla '{casilla.Name}' del diseñador usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), casilla.ForeColor.ToArgb(),
                $"{presetId}: la casilla '{casilla.Name}' del diseñador usa Ink2.");
        }

        foreach (string franja in new[] { "lblFranjaEnc", "lblFranjaPie" })
        {
            var etiqueta = (Label)escenario.Buscar(franja);
            Assert.AreEqual(paleta.HeaderDark.ToArgb(), etiqueta.BackColor.ToArgb(),
                $"{presetId}: la franja '{franja}' usa HeaderDark del tema.");
            Assert.AreEqual(paleta.OnHeader.ToArgb(), etiqueta.ForeColor.ToArgb(),
                $"{presetId}: el texto de la franja '{franja}' usa OnHeader.");
            AssertarContraste(etiqueta.ForeColor, etiqueta.BackColor, 4.5,
                $"{presetId}: texto de la franja '{franja}'");
        }

        foreach (string canvas in new[] { "cvEnc", "cvPie" })
        {
            var panel = (CanvasPanel)escenario.Buscar(canvas);
            Assert.IsTrue(
                panel.BackColor.R >= 220 && panel.BackColor.G >= 220 && panel.BackColor.B >= 220,
                $"{presetId}: el canvas '{canvas}' conserva una superficie clara (no se tematiza como chrome).");
        }
    }

    // ═══════════════════════ Render, previews y canvas ═══════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_ConservaPreviewDelDocumentoPorHash(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset);
        var tabConfig = (TabControl)escenario.Buscar("tabConfig");
        var tabClasico = escenario.Pagina("tabEncPie");
        tabConfig.SelectedTab = tabClasico;
        escenario.Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();

        var previewEnc = (Panel)escenario.Buscar("panelPreviewEnc");
        var previewPie = (Panel)escenario.Buscar("panelPreviewPie");
        PrepararParaRender(previewEnc);
        PrepararParaRender(previewPie);

        using Bitmap bmpEncAntes = Renderizar(previewEnc);
        using Bitmap bmpPieAntes = Renderizar(previewPie);
        Assert.IsTrue(ContienePixelesNoBlancos(bmpEncAntes),
            $"{presetId}: el preview del encabezado debe pintar contenido real antes del tema.");
        Assert.IsTrue(ContienePixelesNoBlancos(bmpPieAntes),
            $"{presetId}: el preview del pie debe pintar contenido real antes del tema.");

        string hashEncAntes = Hash(bmpEncAntes);
        string hashPieAntes = Hash(bmpPieAntes);
        int fondoEnc = previewEnc.BackColor.ToArgb();
        int fondoPie = previewPie.BackColor.ToArgb();

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreEqual(fondoEnc, previewEnc.BackColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el fondo del preview del encabezado.");
        Assert.AreEqual(fondoPie, previewPie.BackColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el fondo del preview del pie.");

        using Bitmap bmpEncDespues = Renderizar(previewEnc);
        using Bitmap bmpPieDespues = Renderizar(previewPie);
        Assert.AreEqual(hashEncAntes, Hash(bmpEncDespues),
            $"{presetId}: el tema no debe alterar el render del preview del encabezado.");
        Assert.AreEqual(hashPieAntes, Hash(bmpPieDespues),
            $"{presetId}: el tema no debe alterar el render del preview del pie.");
        Assert.AreSame(tabClasico, tabConfig.SelectedTab,
            $"{presetId}: reaplicar el tema no debe cambiar la pestaña seleccionada.");
        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: pintar y tematizar los previews no debe ejecutar SaveChanges.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_ConservaCanvasDelDisenadorPorHash(string presetId)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset, inicializarDisenadorPdf: true);

        var cvEnc = (CanvasPanel)escenario.Buscar("cvEnc");
        var cvPie = (CanvasPanel)escenario.Buscar("cvPie");

        // Tamaño determinista para que el hash no dependa del layout de la
        // pestaña no mostrada. El tema NO debe redimensionar ni repintar.
        cvEnc.Size = new Size(640, 240);
        cvPie.Size = new Size(640, 180);
        PrepararParaRender(cvEnc);
        PrepararParaRender(cvPie);

        using Bitmap bmpEncAntes = Renderizar(cvEnc);
        using Bitmap bmpPieAntes = Renderizar(cvPie);
        Assert.IsTrue(ContienePixelesNoBlancos(bmpEncAntes),
            $"{presetId}: el canvas del encabezado debe pintar regla/contenido real.");
        Assert.IsTrue(ContienePixelesNoBlancos(bmpPieAntes),
            $"{presetId}: el canvas del pie debe pintar regla/contenido real.");

        string hashEncAntes = Hash(bmpEncAntes);
        string hashPieAntes = Hash(bmpPieAntes);
        int fondoEnc = cvEnc.BackColor.ToArgb();
        int fondoPie = cvPie.BackColor.ToArgb();
        Size tamEnc = cvEnc.Size;
        Size tamPie = cvPie.Size;

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreEqual(tamEnc, cvEnc.Size,
            $"{presetId}: el tema no debe redimensionar el canvas del encabezado.");
        Assert.AreEqual(tamPie, cvPie.Size,
            $"{presetId}: el tema no debe redimensionar el canvas del pie.");
        Assert.AreEqual(fondoEnc, cvEnc.BackColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el fondo del canvas del encabezado.");
        Assert.AreEqual(fondoPie, cvPie.BackColor.ToArgb(),
            $"{presetId}: el tema no debe cambiar el fondo del canvas del pie.");

        using Bitmap bmpEncDespues = Renderizar(cvEnc);
        using Bitmap bmpPieDespues = Renderizar(cvPie);
        Assert.AreEqual(hashEncAntes, Hash(bmpEncDespues),
            $"{presetId}: el tema no debe alterar el render del canvas del encabezado.");
        Assert.AreEqual(hashPieAntes, Hash(bmpPieDespues),
            $"{presetId}: el tema no debe alterar el render del canvas del pie.");
        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: pintar y tematizar los canvas no debe ejecutar SaveChanges.");
    }

    // ═════════════════════════════ Idempotencia ═════════════════════════════

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("grafito", false)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", true)]
    public void Tema_EsIdempotente_AntesYDespuesDelDisenador(string presetId, bool inicializarDisenador)
    {
        SoproTemaPreset preset = Parsear(presetId);
        using var escenario = new PlantillaReporteTemaEscenario(preset, inicializarDisenador);

        escenario.AplicarTema();
        Dictionary<string, string> primera = CapturarContratoVisual(escenario);

        escenario.AplicarTema();
        Dictionary<string, string> segunda = CapturarContratoVisual(escenario);

        AssertarDiccionariosIguales(primera, segunda,
            $"{presetId} (diseñador={(inicializarDisenador ? "inicializado" : "ausente")}): " +
            "reaplicar el tema debe ser idempotente.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{presetId}: reaplicar el tema no cierra ni libera el formulario.");
        Assert.AreEqual(0, escenario.SaveChangesCount,
            $"{presetId}: reaplicar el tema no debe ejecutar SaveChanges.");
        Assert.AreEqual(inicializarDisenador ? 1 : 0,
            ContarControles<UcDisenador>(escenario.Pagina("tabDisenadorPdf")),
            $"{presetId}: reaplicar el tema no debe crear ni duplicar el diseñador PDF.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    [TestMethod]
    public void Escenario_RestauraLaPaletaGlobalPrevia()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        using (var escenario = new PlantillaReporteTemaEscenario(SoproTemaPreset.Grafito))
        {
            escenario.AplicarTema();
            Assert.AreEqual(SoproTemaPreset.Grafito, SoproTheme.CurrentPalette.Preset);
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario debe restaurar la paleta global previa del proceso.");
    }

    private static SoproTemaPreset Parsear(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}");
        return preset;
    }

    private static void AssertarTabsClasicas(
        PlantillaReporteTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        var tab = (TabControl)escenario.Buscar("tabConfig");
        foreach (string nombre in new[] { "tabEncPie", "tabDatos" })
        {
            var pagina = escenario.Pagina(nombre);
            Assert.IsFalse(pagina.UseVisualStyleBackColor,
                $"{paleta.Id}: el cuerpo de la pestaña '{nombre}' deja de usar el fondo visual nativo.");
            Assert.AreEqual(paleta.Surface.ToArgb(), pagina.BackColor.ToArgb(),
                $"{paleta.Id}: el cuerpo de la pestaña '{nombre}' usa Surface.");
        }
    }

    private static void SeleccionarZonaClasica(PlantillaReporteTemaEscenario escenario, string zona)
    {
        string campo = BotonDeZona(zona);
        var boton = (Button)escenario.Buscar(campo);
        // PerformClick no dispara si el formulario no está mostrado (CanSelect
        // falso); se invoca el MISMO manejador real por reflexión.
        escenario.InvocarMetodoPrivado(escenario.Form, campo + "_Click", boton, EventArgs.Empty);
        Assert.AreEqual(zona, Convert.ToString(
                escenario.LeerCampoPrivado(escenario.Form, "_zonaActual"), CultureInfo.InvariantCulture),
            $"La zona clásica activa debe ser '{zona}' tras pulsar su botón.");
        AssertarIndicadorDeZonaUnico(escenario.Form, zona, SoproTheme.CurrentPalette.Id);
    }

    private static void AssertarIndicadorDeZonaUnico(Form form, string zonaEsperada, string preset)
    {
        var botones = BotonesZona.Select(nombre => (Button)form.Controls.Find(nombre, true).Single()).ToList();
        var firmas = botones.ToDictionary(b => b.Name, FirmaVisual);
        Button activo = botones.Single(b => b.Name == BotonDeZona(zonaEsperada));
        string firmaActiva = firmas[activo.Name];

        Assert.AreEqual(1, firmas.Values.Count(firma => firma == firmaActiva),
            $"{preset}: solo el botón de la zona '{zonaEsperada}' debe quedar resaltado " +
            $"({string.Join(", ", firmas.Select(f => f.Key + "=" + f.Value))}).");
        foreach (var par in firmas.Where(f => f.Key != activo.Name))
        {
            Assert.AreNotEqual(firmaActiva, par.Value,
                $"{preset}: el botón '{par.Key}' no debe compartir el resaltado de la zona activa " +
                $"'{zonaEsperada}'.");
        }
    }

    private static string BotonDeZona(string zona) => zona switch
    {
        "EncIzq" => "btnEncIzq",
        "EncCen" => "btnEncCen",
        "EncDer" => "btnEncDer",
        "PieIzq" => "btnPieIzq",
        "PieCen" => "btnPieCen",
        "PieDer" => "btnPieDer",
        _ => throw new ArgumentOutOfRangeException(nameof(zona), zona, "Zona clásica desconocida."),
    };

    private static string FirmaVisual(Button boton)
        => string.Join("|",
            boton.BackColor.ToArgb().ToString(CultureInfo.InvariantCulture),
            boton.ForeColor.ToArgb().ToString(CultureInfo.InvariantCulture),
            boton.FlatStyle.ToString(),
            boton.FlatAppearance.BorderSize.ToString(CultureInfo.InvariantCulture),
            boton.FlatAppearance.BorderColor.ToArgb().ToString(CultureInfo.InvariantCulture),
            boton.Font.Style.ToString());

    private static Color FondoEfectivo(Control control)
    {
        Control? actual = control;
        while (actual is not null)
        {
            if (actual.BackColor.A != 0)
                return actual.BackColor;
            actual = actual.Parent;
        }

        return SystemColors.Control;
    }

    private static ToolStripButton ObtenerBotonSnap(PlantillaReporteTemaEscenario escenario)
        => ((ToolStrip)escenario.Buscar("tsToolbar")).Items["tsBtnSnap"] as ToolStripButton
           ?? throw new AssertFailedException("No se encontró el botón Snap del diseñador.");

    private static bool SnapActivo(UcDisenador uc)
    {
        object cmd = uc.GetType()
            .GetField("_cmd", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(uc)!;
        return (bool)cmd.GetType().GetProperty("SnapActivo")!.GetValue(cmd)!;
    }

    private static Dictionary<string, string> CapturarContratoVisual(PlantillaReporteTemaEscenario escenario)
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(escenario.Form, "form", valores);
        CapturarVisuales(escenario.Form, "root", valores);

        if (escenario.Disenador is UcDisenador uc)
        {
            var toolbar = (ToolStrip)escenario.Buscar("tsToolbar");
            foreach (ToolStripItem item in toolbar.Items)
            {
                valores["toolitem:" + item.Name] =
                    $"{item.ForeColor.ToArgb()}|" +
                    $"{(item is ToolStripButton boton ? boton.Checked.ToString() : string.Empty)}|" +
                    $"{Texto(item.Text)}";
            }

            foreach (string campo in new[] { "cvEnc", "cvPie" })
            {
                if (escenario.LeerCampoPrivado(uc, campo) is CanvasPanel canvas)
                {
                    valores["canvas:" + campo] =
                        $"{canvas.BackColor.ToArgb()}|{canvas.Size.Width}x{canvas.Size.Height}";
                }
            }
        }

        return new Dictionary<string, string>(valores, StringComparer.Ordinal);
    }

    private static void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? "#" + padre.Controls.GetChildIndex(hijo)
                : hijo.Name;
            string rutaHija = ruta + "/" + nombre;
            CapturarVisual(hijo, rutaHija, valores);
            CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarVisual(
        Control control,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[clave + ".back"] = control.BackColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[clave + ".fore"] = control.ForeColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[clave + ".font"] = FontTexto(control.Font);
        valores[clave + ".flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{boton.FlatAppearance.BorderColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseOverBackColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseDownBackColor.ToArgb()}|" +
              $"{boton.UseVisualStyleBackColor}"
            : string.Empty;
        valores[clave + ".usovisual"] = control is TabPage pagina
            ? pagina.UseVisualStyleBackColor.ToString()
            : control is CheckBox casilla
                ? casilla.UseVisualStyleBackColor.ToString()
                : control is Button b
                    ? b.UseVisualStyleBackColor.ToString()
                    : string.Empty;
    }

    private static void AssertarDiccionariosIguales(
        IReadOnlyDictionary<string, string> antes,
        IReadOnlyDictionary<string, string> despues,
        string contexto)
    {
        CollectionAssert.AreEquivalent(antes.Keys.ToList(), despues.Keys.ToList(),
            $"{contexto}: mismas claves visuales.");
        foreach (var par in antes)
        {
            Assert.AreEqual(par.Value, despues[par.Key],
                $"{contexto}: '{par.Key}' cambió.");
        }
    }

    private static string FontTexto(Font? font)
        => font is null
            ? string.Empty
            : $"{font.Name}|{font.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{font.Style}|{font.Unit}";

    private static List<string> CapturarEstado(Form form)
    {
        var lineas = new List<string>
        {
            "form:client=" + form.ClientSize.Width + "x" + form.ClientSize.Height +
            ";text=" + Texto(form.Text) +
            ";border=" + form.FormBorderStyle +
            ";min=" + form.MinimumSize.Width + "x" + form.MinimumSize.Height +
            ";autoscale=" + form.AutoScaleMode +
            ";start=" + form.StartPosition,
        };

        CapturarControl(form, "form", lineas);
        return lineas.OrderBy(linea => linea, StringComparer.Ordinal).ToList();
    }

    private static void CapturarControl(Control control, string ruta, List<string> lineas)
    {
        var estado = new StringBuilder();
        estado.Append("ctrl:").Append(ruta)
            .Append(";type=").Append(control.GetType().FullName)
            .Append(";bounds=").Append(control.Bounds.X).Append(',').Append(control.Bounds.Y)
            .Append(',').Append(control.Bounds.Width).Append(',').Append(control.Bounds.Height)
            .Append(";tab=").Append(control.TabIndex)
            .Append(";dock=").Append(control.Dock)
            .Append(";visible=").Append(control.Visible)
            .Append(";enabled=").Append(control.Enabled)
            .Append(";text=").Append(Texto(control.Text));

        switch (control)
        {
            case TabControl tab:
                estado.Append(";tabs=").Append(tab.TabPages.Count)
                    .Append(";tabsel=").Append(tab.SelectedIndex);
                break;
            case TabPage pagina:
                estado.Append(";padding=").Append(pagina.Padding);
                break;
            case SplitContainer split:
                estado.Append(";split=").Append(split.SplitterDistance)
                    .Append(";orientation=").Append(split.Orientation)
                    .Append(";fixed=").Append(split.IsSplitterFixed);
                break;
            case NumericUpDown numerico:
                estado.Append(";value=").Append(numerico.Value.ToString(CultureInfo.InvariantCulture))
                    .Append(";min=").Append(numerico.Minimum.ToString(CultureInfo.InvariantCulture))
                    .Append(";max=").Append(numerico.Maximum.ToString(CultureInfo.InvariantCulture))
                    .Append(";decimals=").Append(numerico.DecimalPlaces)
                    .Append(";increment=").Append(numerico.Increment.ToString(CultureInfo.InvariantCulture));
                break;
            case ComboBox combo:
                estado.Append(";items=").Append(combo.Items.Count)
                    .Append(";sel=").Append(combo.SelectedIndex)
                    .Append(";style=").Append(combo.DropDownStyle);
                break;
            case CheckBox casilla:
                estado.Append(";checked=").Append(casilla.Checked)
                    .Append(";three=").Append(casilla.ThreeState);
                break;
            case ListBox lista:
                estado.Append(";items=").Append(lista.Items.Count)
                    .Append(";sel=").Append(lista.SelectedIndex)
                    .Append(";data=").Append(string.Join("~", lista.Items.Cast<object>()));
                break;
            case TextBox caja:
                estado.Append(";readonly=").Append(caja.ReadOnly)
                    .Append(";multiline=").Append(caja.Multiline)
                    .Append(";scroll=").Append(caja.ScrollBars);
                break;
            case Button boton:
                estado.Append(";dialog=").Append(boton.DialogResult)
                    .Append(";flat=").Append(boton.FlatStyle);
                break;
        }

        lineas.Add(estado.ToString());

        foreach (Control hijo in control.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? "#" + control.Controls.GetChildIndex(hijo)
                : hijo.Name;
            CapturarControl(hijo, ruta + "/" + nombre, lineas);
        }
    }

    private static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static void PrepararParaRender(Control control)
    {
        if (!control.IsHandleCreated)
            control.CreateControl();
        control.Invalidate();
        System.Windows.Forms.Application.DoEvents();
    }

    private static Bitmap Renderizar(Control control)
    {
        Assert.IsTrue(control.Width > 0 && control.Height > 0,
            $"El control '{control.Name}' debe tener tamaño para renderizarse.");

        var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
        return bitmap;
    }

    private static string Hash(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Bmp);
        using SHA256 sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));
    }

    private static bool ContienePixelesNoBlancos(Bitmap bitmap)
    {
        int blanco = Color.White.ToArgb();
        for (int y = 0; y < bitmap.Height; y += 3)
        {
            for (int x = 0; x < bitmap.Width; x += 3)
            {
                if (bitmap.GetPixel(x, y).ToArgb() != blanco)
                    return true;
            }
        }

        return false;
    }

    private static int ContarControles<T>(Control raiz) where T : Control
    {
        int total = raiz is T ? 1 : 0;
        foreach (Control hijo in raiz.Controls)
            total += ContarControles<T>(hijo);
        return total;
    }

    private static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    private static double Contraste(Color a, Color b)
    {
        double la = Luminancia(a);
        double lb = Luminancia(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }
}
