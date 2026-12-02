using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Reportes;

/// <summary>
/// Issue #245 — tema del diálogo <see cref="FormExportarReporte"/> en los dos
/// modos del constructor (Excel/PDF) y los tres presets (ClaroAzul, Grafito
/// claro y ClaroVerde).
///
/// El tema es SOLO pintura del diálogo: debe aplicarse en el constructor
/// después de fijar el título y el texto del botón dependientes del modo. No
/// puede escribir en la base, crear archivos, disparar eventos, abrir ventanas,
/// mostrar diálogos ni alterar geometría, fuentes, orden de tabulación,
/// DialogResult, Checked, textos ni selección. La paleta es GLOBAL al proceso:
/// la clase está marcada [DoNotParallelize] y cada escenario restaura el preset
/// al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso, muestra formularios reales y pulsa handlers.
public class FormExportarReporteTemaTests
{
    private const string TituloFijo = "Selecciona el tipo de reporte a exportar:";
    private const string TextoCancelar = "Cancelar";

    private static readonly string[] ControlesEsperados =
    {
        "lblTitulo", "grpTipo", "rdoPresupuesto", "rdoPU", "btnExportar", "btnCancelar",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del diálogo de exportación construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void Constructor_AplicaElTemaDelDialogoYConservaElContenidoDelModo(
        bool exportarPdf,
        string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        // El constructor no consulta la base ni deja nada guardado; el tema
        // tampoco puede crear el archivo temporal.
        Assert.AreEqual(0, escenario.SaveCount,
            $"{contexto}: construir el diálogo no debe guardar en la base.");
        Assert.AreEqual(0, escenario.SavingCount,
            $"{contexto}: construir el diálogo no debe iniciar guardados.");
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{contexto}: el constructor no debe dejar cambios pendientes.");
        Assert.IsFalse(File.Exists(escenario.DbPath),
            $"{contexto}: el constructor/tema no debe crear la base temporal.");
        Assert.AreEqual(0, escenario.CapturarArchivos().Count,
            $"{contexto}: el constructor/tema no debe crear archivos.");

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el aire del diálogo usa CenterBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.LblTitulo.ForeColor.ToArgb(),
            $"{contexto}: el rótulo introductorio usa tinta de dato (Ink).");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.GrpTipo.BackColor.ToArgb(),
            $"{contexto}: el grupo de tipo usa Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.GrpTipo.ForeColor.ToArgb(),
            $"{contexto}: el rótulo del grupo usa Ink2.");

        foreach (RadioButton radio in new[] { escenario.RdoPresupuesto, escenario.RdoPU })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), radio.BackColor.ToArgb(),
                $"{contexto}: el radio '{radio.Name}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), radio.ForeColor.ToArgb(),
                $"{contexto}: el radio '{radio.Name}' usa Ink2.");
        }

        Assert.AreEqual(FlatStyle.Flat, escenario.BtnExportar.FlatStyle,
            $"{contexto}: Exportar conserva el estilo plano.");
        Assert.IsFalse(escenario.BtnExportar.UseVisualStyleBackColor,
            $"{contexto}: Exportar conserva el relevo del BackColor temático.");
        Assert.AreEqual(0, escenario.BtnExportar.FlatAppearance.BorderSize,
            $"{contexto}: Exportar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), escenario.BtnExportar.ForeColor.ToArgb(),
            $"{contexto}: Exportar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), escenario.BtnExportar.BackColor.ToArgb(),
            $"{contexto}: Exportar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            escenario.BtnExportar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Exportar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            escenario.BtnExportar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Exportar.");

        Assert.AreEqual(FlatStyle.Flat, escenario.BtnCancelar.FlatStyle,
            $"{contexto}: Cancelar conserva el estilo plano.");
        Assert.IsFalse(escenario.BtnCancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar releva su BackColor al tema.");
        Assert.AreEqual(1, escenario.BtnCancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            escenario.BtnCancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.BtnCancelar.ForeColor.ToArgb(),
            $"{contexto}: Cancelar es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.BtnCancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            escenario.BtnCancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            escenario.BtnCancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Cancelar.");

        AssertarTextosDelModo(escenario, exportarPdf, contexto);
        Assert.IsTrue(escenario.RdoPresupuesto.Checked,
            $"{contexto}: Presupuesto sigue seleccionado por omisión.");
        Assert.IsFalse(escenario.RdoPU.Checked,
            $"{contexto}: Precios Unitarios no queda seleccionado por omisión.");

        Assert.AreEqual(ControlesEsperados.Length, escenario.ContarControles(),
            $"{contexto}: el tema no agrega ni quita controles.");
        CollectionAssert.AreEquivalent(ControlesEsperados, escenario.NombresControles(),
            $"{contexto}: el árbol de controles es el del Designer.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void ChromeYContraste_ConCadaPreset_SonLegibles(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        escenario.AplicarTemaDosVeces();

        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.LblTitulo.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: rótulo introductorio sobre el cuerpo");
        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.GrpTipo.ForeColor, escenario.GrpTipo.BackColor, 4.5,
            $"{contexto}: rótulo del grupo sobre Surface");
        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.RdoPresupuesto.ForeColor, escenario.RdoPresupuesto.BackColor, 4.5,
            $"{contexto}: texto de Presupuesto");
        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.RdoPU.ForeColor, escenario.RdoPU.BackColor, 4.5,
            $"{contexto}: texto de Precios Unitarios");
        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.BtnExportar.ForeColor, escenario.BtnExportar.BackColor, 4.5,
            $"{contexto}: texto de Exportar");
        FormExportarReporteTemaEscenario.AssertarContraste(
            escenario.BtnCancelar.ForeColor, escenario.BtnCancelar.BackColor, 4.5,
            $"{contexto}: texto de Cancelar");

        FormExportarReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonActive, 4.5, $"{contexto}: primario en reposo");
        FormExportarReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5, $"{contexto}: primario en hover");
        FormExportarReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5, $"{contexto}: primario presionado");
        FormExportarReporteTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HoverBg, 4.5, $"{contexto}: neutral en hover");
        FormExportarReporteTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.SelBg, 4.5, $"{contexto}: neutral presionado");

        Assert.AreNotEqual(escenario.BtnExportar.BackColor.ToArgb(),
            escenario.BtnCancelar.BackColor.ToArgb(),
            $"{contexto}: primario y neutral no comparten relleno.");
        Assert.AreNotEqual(escenario.BtnExportar.ForeColor.ToArgb(),
            escenario.BtnCancelar.ForeColor.ToArgb(),
            $"{contexto}: primario y neutral se distinguen por el texto.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void AplicarTema_EsIdempotenteYNoAlteraLaEstructura(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        string estructuraAntes = escenario.CapturarEstructura();
        string contratoVisualAntes = escenario.CapturarContratoVisual();
        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormExportarReporteTemaEscenario.CapturarVentanas();
        int controlesAntes = escenario.ContarControles();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: reaplicar el tema no puede mover controles, cambiar fuentes, " +
            "TabIndex, DialogResult, Checked, Enabled, Visible ni textos.");
        Assert.AreEqual(contratoVisualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: el contrato visual debe quedar idéntico tras reaplicar el tema.");
        Assert.AreEqual(controlesAntes, escenario.ContarControles(),
            $"{contexto}: el tema no agrega ni quita controles.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: reaplicar el tema no crea ni modifica archivos.");
        CollectionAssert.AreEquivalent(ventanasAntes, FormExportarReporteTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no cierra ni libera el diálogo.");
        Assert.IsFalse(File.Exists(escenario.DbPath),
            $"{contexto}: reaplicar el tema no crea la base temporal.");
        Assert.AreEqual(0, escenario.SaveCount,
            $"{contexto}: reaplicar el tema no guarda en la base.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void AplicarTema_NoDisparaEventosNiExportaciones(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        escenario.SuscribirEspias();
        escenario.ReiniciarEspias();

        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormExportarReporteTemaEscenario.CapturarVentanas();
        int savesAntes = escenario.SaveCount;
        int savingsAntes = escenario.SavingCount;
        int controlesAntes = escenario.ContarControles();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(0, escenario.EventosClicExportar,
            $"{contexto}: el tema no debe pulsar Exportar.");
        Assert.AreEqual(0, escenario.EventosClicCancelar,
            $"{contexto}: el tema no debe pulsar Cancelar.");
        Assert.AreEqual(0, escenario.EventosCheckedPresupuesto,
            $"{contexto}: el tema no debe cambiar la selección de Presupuesto.");
        Assert.AreEqual(0, escenario.EventosCheckedPU,
            $"{contexto}: el tema no debe cambiar la selección de Precios Unitarios.");
        Assert.AreEqual(0, escenario.EventosLoad,
            $"{contexto}: el tema no debe disparar Load.");
        Assert.AreEqual(0, escenario.EventosShown,
            $"{contexto}: el tema no debe mostrar el diálogo.");
        Assert.AreEqual(0, escenario.EventosFormClosing,
            $"{contexto}: el tema no debe iniciar el cierre.");
        Assert.AreEqual(0, escenario.EventosFormClosed,
            $"{contexto}: el tema no debe cerrar el diálogo.");

        Assert.AreEqual(savesAntes, escenario.SaveCount,
            $"{contexto}: el tema no debe guardar en la base.");
        Assert.AreEqual(savingsAntes, escenario.SavingCount,
            $"{contexto}: el tema no debe iniciar guardados.");
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{contexto}: el tema no debe dejar cambios pendientes.");
        Assert.IsFalse(File.Exists(escenario.DbPath),
            $"{contexto}: el tema no debe crear la base temporal.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: el tema no debe exportar ni crear archivos.");
        CollectionAssert.AreEquivalent(ventanasAntes, FormExportarReporteTemaEscenario.CapturarVentanas(),
            $"{contexto}: el tema no debe abrir ventanas ni diálogos.");
        Assert.AreEqual(controlesAntes, escenario.ContarControles(),
            $"{contexto}: el tema no reconstruye controles.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el tema no cierra el diálogo.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void TextosDelTituloYBoton_SiguenSiendoLosDelModo(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        AssertarTextosDelModo(escenario, exportarPdf, contexto);

        escenario.AplicarTemaDosVeces();

        AssertarTextosDelModo(escenario, exportarPdf, contexto);
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnExportar.FlatStyle,
            $"{contexto}: el tema no cambia el estilo del botón Exportar.");
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnCancelar.FlatStyle,
            $"{contexto}: el tema no cambia el estilo del botón Cancelar.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void CambiarLaSeleccionDelRadio_SeConservaAlAplicarElTema(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        escenario.SuscribirEspias();

        Assert.IsTrue(escenario.RdoPresupuesto.Checked, $"{contexto}: estado inicial de Presupuesto.");
        Assert.IsFalse(escenario.RdoPU.Checked, $"{contexto}: estado inicial de Precios Unitarios.");

        // Cambio de selección real del usuario (mismo estado que produce el
        // clic nativo; no depende del routing de PerformClick sin ventana).
        escenario.RdoPU.Checked = true;
        Assert.IsTrue(escenario.RdoPU.Checked,
            $"{contexto}: la selección cambia a Precios Unitarios.");
        Assert.IsFalse(escenario.RdoPresupuesto.Checked,
            $"{contexto}: la selección deselecciona Presupuesto.");
        AssertarExactamenteUnRadioSeleccionado(escenario, contexto);

        escenario.ReiniciarEspias();
        escenario.AplicarTemaDosVeces();
        Assert.IsTrue(escenario.RdoPU.Checked,
            $"{contexto}: el tema conserva la selección real de Precios Unitarios.");
        Assert.IsFalse(escenario.RdoPresupuesto.Checked,
            $"{contexto}: el tema no reactiva Presupuesto.");
        Assert.AreEqual(0, escenario.EventosCheckedPU,
            $"{contexto}: el tema no dispara CheckedChanged en el radio seleccionado.");
        Assert.AreEqual(0, escenario.EventosCheckedPresupuesto,
            $"{contexto}: el tema no dispara CheckedChanged en el radio no seleccionado.");
        AssertarExactamenteUnRadioSeleccionado(escenario, contexto);

        escenario.RdoPresupuesto.Checked = true;
        Assert.IsTrue(escenario.RdoPresupuesto.Checked,
            $"{contexto}: la selección vuelve a Presupuesto.");
        Assert.IsFalse(escenario.RdoPU.Checked,
            $"{contexto}: la selección deselecciona Precios Unitarios.");

        escenario.ReiniciarEspias();
        escenario.AplicarTemaDosVeces();
        Assert.IsTrue(escenario.RdoPresupuesto.Checked,
            $"{contexto}: el tema conserva la selección real de Presupuesto.");
        Assert.IsFalse(escenario.RdoPU.Checked,
            $"{contexto}: el tema no reactiva Precios Unitarios.");
        Assert.AreEqual(0, escenario.EventosCheckedPU,
            $"{contexto}: el tema no dispara CheckedChanged tras el segundo cambio.");
        Assert.AreEqual(0, escenario.EventosCheckedPresupuesto,
            $"{contexto}: el tema no dispara CheckedChanged tras el segundo cambio.");
        AssertarExactamenteUnRadioSeleccionado(escenario, contexto);
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void Cancelar_PulsaElHandlerRealSinExportarNiEscribir(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        escenario.Mostrar();
        escenario.SuscribirEspias();
        escenario.ReiniciarEspias();
        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(0, escenario.EventosClicExportar,
            $"{contexto}: reaplicar el tema no pulsa Exportar.");
        Assert.AreEqual(0, escenario.EventosClicCancelar,
            $"{contexto}: reaplicar el tema no pulsa Cancelar.");

        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormExportarReporteTemaEscenario.CapturarVentanas();
        int savesAntes = escenario.SaveCount;
        int savingsAntes = escenario.SavingCount;

        escenario.PulsarCancelar();
        System.Windows.Forms.Application.DoEvents();

        Assert.IsTrue(escenario.Form.IsDisposed,
            $"{contexto}: el handler real de Cancelar cierra el diálogo.");
        Assert.AreEqual(1, escenario.EventosClicCancelar,
            $"{contexto}: Cancelar ejecuta su handler exactamente una vez.");
        Assert.AreEqual(0, escenario.EventosClicExportar,
            $"{contexto}: Cancelar no despacha la exportación.");
        Assert.AreEqual(DialogResult.None, escenario.DialogResultAlCerrar,
            $"{contexto}: el handler de Cancelar actual no fija DialogResult.");
        Assert.AreEqual(savesAntes, escenario.SaveCount,
            $"{contexto}: Cancelar no guarda en la base.");
        Assert.AreEqual(savingsAntes, escenario.SavingCount,
            $"{contexto}: Cancelar no inicia guardados.");
        Assert.IsFalse(File.Exists(escenario.DbPath),
            $"{contexto}: Cancelar no crea la base temporal.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: Cancelar no exporta ni crea archivos.");
        AssertNoHayVentanasNuevas(ventanasAntes, contexto);
        Assert.IsFalse(FormExportarReporteTemaEscenario.HayPresupuestoAbierto(),
            $"{contexto}: el escenario no debe dejar un FormPresupuesto abierto.");
    }

    [TestMethod]
    [DataRow(false, "claro-azul")]
    [DataRow(false, "grafito")]
    [DataRow(false, "claro-verde")]
    [DataRow(true, "claro-azul")]
    [DataRow(true, "grafito")]
    [DataRow(true, "claro-verde")]
    public void Exportar_SinPadreNoGeneraArchivosNiVentanas(bool exportarPdf, string presetId)
    {
        FormExportarReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormExportarReporteTemaEscenario(preset, exportarPdf);
        string contexto = $"{Modo(exportarPdf)}/{presetId}";

        escenario.Mostrar();

        // Aislamiento obligatorio: si hay un FormPresupuesto abierto, el
        // handler real abriría SaveFileDialog y bloquearía la suite. El test
        // falla de forma explícita en vez de quedarse colgado.
        Assert.IsFalse(FormExportarReporteTemaEscenario.HayPresupuestoAbierto(),
            $"{contexto}: no debe haber FormPresupuesto abierto antes de pulsar Exportar.");

        escenario.SuscribirEspias();
        escenario.ReiniciarEspias();
        escenario.AplicarTemaDosVeces();

        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormExportarReporteTemaEscenario.CapturarVentanas();
        int savesAntes = escenario.SaveCount;
        int savingsAntes = escenario.SavingCount;

        escenario.PulsarExportar();
        System.Windows.Forms.Application.DoEvents();

        Assert.IsTrue(escenario.Form.IsDisposed,
            $"{contexto}: Exportar cierra el diálogo aunque no haya padre.");
        Assert.AreEqual(1, escenario.EventosClicExportar,
            $"{contexto}: Exportar ejecuta su handler exactamente una vez.");
        Assert.AreEqual(0, escenario.EventosClicCancelar,
            $"{contexto}: Exportar no pulsa Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.DialogResultAlCerrar,
            $"{contexto}: Exportar no fija DialogResult.");
        Assert.AreEqual(savesAntes, escenario.SaveCount,
            $"{contexto}: Exportar sin padre no guarda en la base.");
        Assert.AreEqual(savingsAntes, escenario.SavingCount,
            $"{contexto}: Exportar sin padre no inicia guardados.");
        Assert.IsFalse(File.Exists(escenario.DbPath),
            $"{contexto}: Exportar sin padre no crea la base temporal.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: Exportar sin padre no genera PDF ni Excel.");
        AssertNoHayVentanasNuevas(ventanasAntes, contexto);
        Assert.AreEqual(0, escenario.EventosCheckedPresupuesto,
            $"{contexto}: Exportar no altera la selección de Presupuesto.");
        Assert.AreEqual(0, escenario.EventosCheckedPU,
            $"{contexto}: Exportar no altera la selección de Precios Unitarios.");
    }

    private static void AssertarTextosDelModo(
        FormExportarReporteTemaEscenario escenario,
        bool exportarPdf,
        string contexto)
    {
        Assert.AreEqual(TituloEsperado(exportarPdf), escenario.Form.Text,
            $"{contexto}: el título de la ventana depende del modo y el tema no lo pisa.");
        Assert.AreEqual(TextoBotonEsperado(exportarPdf), escenario.BtnExportar.Text,
            $"{contexto}: el texto del botón Exportar depende del modo y el tema no lo pisa.");
        Assert.AreEqual(TituloFijo, escenario.LblTitulo.Text,
            $"{contexto}: el rótulo introductorio no cambia.");
        Assert.AreEqual("\U0001F4CB  Presupuesto  \u2014  lista de conceptos con cantidades y precios",
            escenario.RdoPresupuesto.Text,
            $"{contexto}: el texto de Presupuesto no cambia.");
        Assert.AreEqual("\U0001F4D0  Precios Unitarios  \u2014  un APU por concepto",
            escenario.RdoPU.Text,
            $"{contexto}: el texto de Precios Unitarios no cambia.");
        Assert.AreEqual(TextoCancelar, escenario.BtnCancelar.Text,
            $"{contexto}: el texto de Cancelar no cambia.");
    }

    private static void AssertarExactamenteUnRadioSeleccionado(
        FormExportarReporteTemaEscenario escenario,
        string contexto)
    {
        int seleccionados = (escenario.RdoPresupuesto.Checked ? 1 : 0)
                            + (escenario.RdoPU.Checked ? 1 : 0);
        Assert.AreEqual(1, seleccionados,
            $"{contexto}: debe quedar exactamente un radio seleccionado.");
    }

    private static void AssertNoHayVentanasNuevas(List<string> ventanasAntes, string contexto)
    {
        List<string> ventanasDespues = FormExportarReporteTemaEscenario.CapturarVentanas();
        List<string> nuevas = ventanasDespues
            .Where(ventana => !ventanasAntes.Contains(ventana, StringComparer.Ordinal))
            .ToList();

        Assert.AreEqual(0, nuevas.Count,
            $"{contexto}: no deben aparecer ventanas nuevas: {string.Join(" | ", nuevas)}");
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }

    private static string Modo(bool exportarPdf) => exportarPdf ? "PDF" : "Excel";

    private static string TituloEsperado(bool exportarPdf)
        => exportarPdf ? "Exportar a PDF" : "Exportar a Excel";

    private static string TextoBotonEsperado(bool exportarPdf)
        => exportarPdf ? "\U0001F4C4 Exportar" : "\U0001F4CA Exportar";
}
