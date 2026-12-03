using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #259 — tema de <see cref="FormEditarTituloReporte"/> sobre el diálogo
/// real en Azul claro, Grafito claro y Verde claro, con una configuración
/// distintiva (título, fuente Consolas, tamaño 21.5, negrita+cursiva y color
/// HTML custom <c>#123456</c>).
///
/// El tema es SOLO pintura: se aplica al final del constructor, después de
/// <c>RefreshPreview()</c>, es idempotente y no altera valores, rangos,
/// geometría, textos, fuentes, visibilidad, habilitación, eventos,
/// <c>DialogResult</c>, <c>AcceptButton</c>/<c>CancelButton</c> ni las salidas
/// públicas. La muestra de color del botón y la tinta de la vista previa son
/// DATOS del usuario: el tema no debe recolorearlos.
///
/// El diálogo no usa base de datos ni archivos y aquí nunca se muestra ni se
/// pulsa ningún botón (por tanto no se abre <see cref="ColorDialog"/>).
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormEditarTituloReporteTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FormEditarTituloReporte construyen controles " +
            "WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaLaConfiguracionYLaVistaPrevia(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        AssertarTemaAplicado(escenario, paleta, contexto);
        AssertarConfiguracionPublica(escenario, contexto);
        AssertarVistaPreviaElegida(escenario, contexto);
        AssertarSwatchElegido(escenario, contexto);
        AssertarBotones(escenario, paleta, contexto);
        AssertarGeometriaYMarco(escenario, contexto);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el diálogo no se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");

        Assert.IsFalse(
            FormEditarTituloReporteTemaEscenario.CapturarVentanas()
                .Any(ventana => ventana.StartsWith(
                    typeof(FormEditarTituloReporte).FullName!, StringComparison.Ordinal)),
            $"{contexto}: construir/tematizar no registra el diálogo en Application.OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeCamposEtiquetasYVistaPrevia_UsanLosTokensDeLaPaleta(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: chrome y campos";

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el cuerpo del diálogo usa CenterBg.");

        foreach (Label etiqueta in escenario.EtiquetasCampo)
        {
            Assert.IsTrue(EsTokenDeTexto(etiqueta.ForeColor, paleta),
                $"{contexto}: el rótulo '{etiqueta.Text}' usa un token de texto del tema " +
                $"(Ink/Ink2/Muted); actual=" +
                $"{FormEditarTituloReporteTemaEscenario.Argb(etiqueta.ForeColor)}.");
            FormEditarTituloReporteTemaEscenario.AssertarContraste(
                etiqueta.ForeColor, FondoEfectivo(etiqueta), 4.5,
                $"{contexto}: rótulo '{etiqueta.Text}'");
        }

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.TxtTitulo.BackColor.ToArgb(),
            $"{contexto}: el título escribe sobre Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.TxtTitulo.ForeColor.ToArgb(),
            $"{contexto}: el texto del título usa Ink.");
        Assert.AreEqual(BorderStyle.Fixed3D, escenario.TxtTitulo.BorderStyle,
            $"{contexto}: el campo del título conserva su borde nativo.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            escenario.TxtTitulo.ForeColor, escenario.TxtTitulo.BackColor, 4.5,
            $"{contexto}: texto del título");

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.CboFuente.BackColor.ToArgb(),
            $"{contexto}: la fuente se elige sobre Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.CboFuente.ForeColor.ToArgb(),
            $"{contexto}: el texto del combo de fuente usa Ink.");
        Assert.AreEqual(ComboBoxStyle.DropDownList, escenario.CboFuente.DropDownStyle,
            $"{contexto}: el combo conserva DropDownList.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            escenario.CboFuente.ForeColor, escenario.CboFuente.BackColor, 4.5,
            $"{contexto}: texto del combo de fuente");

        NumericUpDown tamano = escenario.NudTamano;
        Assert.AreEqual(paleta.Surface.ToArgb(), tamano.BackColor.ToArgb(),
            $"{contexto}: el tamaño usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), tamano.ForeColor.ToArgb(),
            $"{contexto}: el valor del tamaño usa Ink.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            tamano.ForeColor, tamano.BackColor, 4.5, $"{contexto}: valor del tamaño");
        Assert.IsTrue(tamano.Controls.Count > 0,
            $"{contexto}: el editor numérico debe exponer su superficie interna.");
        Assert.AreEqual(paleta.Surface.ToArgb(), tamano.Controls[0].BackColor.ToArgb(),
            $"{contexto}: la superficie interna del editor numérico usa Surface.");

        foreach (CheckBox check in new[] { escenario.ChkNegrita, escenario.ChkCursiva })
        {
            Assert.IsTrue(EsTokenDeTexto(check.ForeColor, paleta),
                $"{contexto}: el checkbox '{check.Text}' usa un token de texto del tema; " +
                $"actual={FormEditarTituloReporteTemaEscenario.Argb(check.ForeColor)}.");
            FormEditarTituloReporteTemaEscenario.AssertarContraste(
                check.ForeColor, FondoEfectivo(check), 4.5,
                $"{contexto}: checkbox '{check.Text}'");
        }

        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.GrpPreview.BackColor.ToArgb(),
            $"{contexto}: el grupo de vista previa usa la banda de encabezado del tema.");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), escenario.GrpPreview.ForeColor.ToArgb(),
            $"{contexto}: el rótulo del grupo usa OnHeader.");
        Assert.AreEqual("Vista previa", escenario.GrpPreview.Text,
            $"{contexto}: el grupo conserva su texto.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            escenario.GrpPreview.ForeColor, escenario.GrpPreview.BackColor, 4.5,
            $"{contexto}: rótulo del grupo de vista previa");
        Assert.AreSame(escenario.GrpPreview, escenario.LblPreview.Parent,
            $"{contexto}: la vista previa sigue dentro de su grupo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GuardarEsPrimarioYCancelarSecundario_ConEstiloYContrasteDeLaPaleta(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: botones";

        Button guardar = escenario.BtnGuardar;
        Assert.AreEqual("Guardar", guardar.Text, $"{contexto}: Guardar conserva su texto.");
        Assert.AreEqual(DialogResult.OK, guardar.DialogResult,
            $"{contexto}: Guardar conserva DialogResult.OK.");
        Assert.AreEqual(FlatStyle.Flat, guardar.FlatStyle,
            $"{contexto}: Guardar usa estilo plano.");
        Assert.IsFalse(guardar.UseVisualStyleBackColor,
            $"{contexto}: Guardar pinta su propio fondo.");
        Assert.AreEqual(0, guardar.FlatAppearance.BorderSize,
            $"{contexto}: Guardar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), guardar.ForeColor.ToArgb(),
            $"{contexto}: Guardar usa OnBrand.");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), guardar.BackColor.ToArgb(),
            $"{contexto}: Guardar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            guardar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Guardar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            guardar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Guardar.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            guardar.ForeColor, guardar.BackColor, 4.5, $"{contexto}: texto de Guardar");

        Button cancelar = escenario.BtnCancelar;
        Assert.AreEqual("Cancelar", cancelar.Text, $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(DialogResult.Cancel, cancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel.");
        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{contexto}: Cancelar usa estilo plano.");
        Assert.IsFalse(cancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar pinta su propio fondo.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar conserva su hairline.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar usa Surface.");
        Assert.IsTrue(
            cancelar.ForeColor.ToArgb() == paleta.Muted.ToArgb()
            || cancelar.ForeColor.ToArgb() == paleta.Ink2.ToArgb(),
            $"{contexto}: Cancelar es una salida neutral (Muted o Ink2); " +
            $"actual={FormEditarTituloReporteTemaEscenario.Argb(cancelar.ForeColor)}.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            cancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            cancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Cancelar.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            cancelar.ForeColor, cancelar.BackColor, 4.5, $"{contexto}: texto de Cancelar");

        Assert.AreSame(guardar, escenario.Form.AcceptButton,
            $"{contexto}: Guardar sigue siendo AcceptButton.");
        Assert.AreSame(cancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar sigue siendo CancelButton.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el formulario no adopta un DialogResult.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void MuestraDeColor_CustomConservaSuFondoElegidoYElPrimerPlanoContrastante(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        string contexto = $"{presetId}: muestra de color";

        AssertarSwatchElegido(escenario, contexto);
        string antes = escenario.CapturarSwatchColor();

        escenario.AplicarTemaDosVeces();

        AssertarSwatchElegido(escenario, contexto + " tras reaplicar");
        Assert.AreEqual(antes, escenario.CapturarSwatchColor(),
            $"{contexto}: reaplicar el tema no altera la muestra ni su contraste.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void VistaPrevia_ConservaTextoFuenteTintaYAlineacionElegidos(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        string contexto = $"{presetId}: vista previa";

        AssertarVistaPreviaElegida(escenario, contexto);
        string antes = escenario.CapturarVistaPrevia();

        escenario.AplicarTemaDosVeces();

        AssertarVistaPreviaElegida(escenario, contexto + " tras reaplicar");
        Assert.AreEqual(antes, escenario.CapturarVistaPrevia(),
            $"{contexto}: reaplicar el tema no altera el texto, la fuente ni la tinta.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);

        string inicial = escenario.CapturarContratoVisual();
        escenario.AplicarTemaDosVeces();
        string final = escenario.CapturarContratoVisual();

        Assert.AreEqual(inicial, final,
            $"{presetId}: reaplicar el tema no debe acumular cambios visuales.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReaplicarTema_NoCambiaValoresGeometriaRangosEventosNiBotones(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        string contexto = $"{presetId}: reaplicar";

        string estructuraAntes = escenario.CapturarEstructura();
        string salidasAntes = escenario.CapturarSalidasPublicas();
        string swatchAntes = escenario.CapturarSwatchColor();
        string previewAntes = escenario.CapturarVistaPrevia();
        List<string> ventanasAntes = FormEditarTituloReporteTemaEscenario.CapturarVentanas();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: el tema no altera geometría, textos, fuentes, visibilidad, " +
            "habilitación, valores, rangos, selección, checkboxes, DialogResult ni eventos.");
        Assert.AreEqual(salidasAntes, escenario.CapturarSalidasPublicas(),
            $"{contexto}: las salidas públicas quedan estables.");
        Assert.AreEqual(swatchAntes, escenario.CapturarSwatchColor(),
            $"{contexto}: la muestra de color elegida queda estable.");
        Assert.AreEqual(previewAntes, escenario.CapturarVistaPrevia(),
            $"{contexto}: la vista previa elegida queda estable.");
        CollectionAssert.AreEqual(ventanasAntes,
            FormEditarTituloReporteTemaEscenario.CapturarVentanas(),
            $"{contexto}: no se abren formularios.");

        Assert.AreSame(escenario.BtnGuardar, escenario.Form.AcceptButton,
            $"{contexto}: AcceptButton sigue apuntando a Guardar.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: CancelButton sigue apuntando a Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el formulario no adopta un DialogResult.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SalidasPublicas_QuedanEstablesAntesYDespuesDeTematizar(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        ConfiguracionTituloReporte cfg = escenario.Configuracion;
        string contexto = $"{presetId}: salidas públicas";

        AssertarConfiguracionPublica(escenario, contexto);
        string antes = escenario.CapturarSalidasPublicas();

        escenario.AplicarTemaDosVeces();

        AssertarConfiguracionPublica(escenario, contexto + " tras reaplicar");
        Assert.AreEqual(antes, escenario.CapturarSalidasPublicas(),
            $"{contexto}: reaplicar el tema no altera TextoTitulo, NombreFuente, " +
            "TamanoFuente, Negrita, Cursiva ni ColorTexto.");

        Assert.AreEqual(cfg.TextoTitulo, escenario.Form.TextoTitulo,
            $"{contexto}: el título público es el configurado.");
        Assert.AreEqual(cfg.NombreFuente, escenario.Form.NombreFuente,
            $"{contexto}: la fuente pública es la configurada.");
        Assert.AreEqual(cfg.TamanoFuente, escenario.Form.TamanoFuente, 0.001f,
            $"{contexto}: el tamaño público es el configurado.");
        Assert.IsTrue(escenario.Form.Negrita, $"{contexto}: la negrita es la configurada.");
        Assert.IsTrue(escenario.Form.Cursiva, $"{contexto}: la cursiva es la configurada.");
        Assert.AreEqual(cfg.ColorTexto, escenario.Form.ColorTexto,
            $"{contexto}: el color HTML público es el configurado.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoAbreFormulariosNiDejaElDialogoModal(string presetId)
    {
        FormEditarTituloReporteTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormEditarTituloReporteTemaEscenario(preset);
        string contexto = $"{presetId}: sin modal";

        List<string> antes = FormEditarTituloReporteTemaEscenario.CapturarVentanas();
        escenario.AplicarTemaDosVeces();
        List<string> despues = FormEditarTituloReporteTemaEscenario.CapturarVentanas();

        CollectionAssert.AreEqual(antes, despues,
            $"{contexto}: invocar la costura no registra ni cierra formularios.");
        Assert.IsFalse(escenario.Form.Visible, $"{contexto}: el diálogo sigue oculto.");
        Assert.IsFalse(escenario.Form.Modal, $"{contexto}: el diálogo no es modal.");
        Assert.IsFalse(escenario.Form.IsDisposed, $"{contexto}: el diálogo sigue vivo.");
        Assert.IsFalse(
            despues.Any(ventana => ventana.StartsWith(
                typeof(FormEditarTituloReporte).FullName!, StringComparison.Ordinal)),
            $"{contexto}: el diálogo no aparece en Application.OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TokensDelTemaUsadosPorElDialogo_SonLegiblesEnLosTresPresets(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // Pares exactos que consume el diálogo. Se validan aquí además de los
        // formularios vivos para que la garantía de contraste no dependa del
        // orden de las pruebas ni de la paleta activa del equipo.
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.Surface, 4.5, $"{presetId}: texto de captura sobre Surface");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.Ink2, paleta.CenterBg, 4.5, $"{presetId}: rótulos sobre el cuerpo");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.CenterBg, 4.5, $"{presetId}: títulos sobre el cuerpo");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.Surface, 4.5, $"{presetId}: Cancelar neutral");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.OnHeader, paleta.HeaderDark, 4.5,
            $"{presetId}: rótulo del grupo de vista previa sobre la banda de encabezado");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonActive, 4.5, $"{presetId}: Guardar en reposo");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5, $"{presetId}: Guardar en hover");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5, $"{presetId}: Guardar presionado");
    }

    [TestMethod]
    public void Escenario_RestauraLaPaletaPreviaDelProceso()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        using (var escenario = new FormEditarTituloReporteTemaEscenario(SoproTemaPreset.Grafito))
        {
            escenario.AplicarTemaDosVeces();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario debe restaurar EXACTAMENTE la paleta previa del proceso.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }

    private static void AssertarTemaAplicado(
        FormEditarTituloReporteTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el constructor deja el cuerpo del diálogo en CenterBg.");
        Assert.AreEqual("Editar título del reporte", escenario.Form.Text,
            $"{contexto}: el título del diálogo no cambia.");
    }

    private static void AssertarConfiguracionPublica(
        FormEditarTituloReporteTemaEscenario escenario,
        string contexto)
    {
        ConfiguracionTituloReporte cfg = escenario.Configuracion;

        Assert.AreEqual(cfg.TextoTitulo, escenario.Form.TextoTitulo,
            $"{contexto}: TextoTitulo refleja la configuración.");
        Assert.AreEqual(cfg.NombreFuente, escenario.Form.NombreFuente,
            $"{contexto}: NombreFuente refleja la configuración.");
        Assert.AreEqual(cfg.TamanoFuente, escenario.Form.TamanoFuente, 0.001f,
            $"{contexto}: TamanoFuente refleja la configuración.");
        Assert.AreEqual(cfg.Negrita, escenario.Form.Negrita,
            $"{contexto}: Negrita refleja la configuración.");
        Assert.AreEqual(cfg.Cursiva, escenario.Form.Cursiva,
            $"{contexto}: Cursiva refleja la configuración.");
        Assert.AreEqual(cfg.ColorTexto, escenario.Form.ColorTexto,
            $"{contexto}: ColorTexto refleja el HTML configurado.");
        Assert.IsTrue(escenario.ChkNegrita.Checked,
            $"{contexto}: el checkbox Negrita refleja la configuración.");
        Assert.IsTrue(escenario.ChkCursiva.Checked,
            $"{contexto}: el checkbox Cursiva refleja la configuración.");
    }

    private static void AssertarVistaPreviaElegida(
        FormEditarTituloReporteTemaEscenario escenario,
        string contexto)
    {
        ConfiguracionTituloReporte cfg = escenario.Configuracion;
        Label preview = escenario.LblPreview;

        Assert.AreEqual(cfg.TextoTitulo, preview.Text,
            $"{contexto}: la vista previa muestra el título elegido.");
        Assert.AreEqual(cfg.NombreFuente, preview.Font.Name,
            $"{contexto}: la vista previa usa la fuente elegida.");
        Assert.AreEqual(cfg.TamanoFuente, preview.Font.Size, 0.05f,
            $"{contexto}: la vista previa usa el tamaño elegido.");
        Assert.AreEqual(FontStyle.Bold | FontStyle.Italic, preview.Font.Style,
            $"{contexto}: la vista previa conserva negrita y cursiva.");
        Assert.AreEqual(ColorTranslator.FromHtml(cfg.ColorTexto).ToArgb(),
            preview.ForeColor.ToArgb(),
            $"{contexto}: la vista previa conserva el color HTML elegido.");
        Assert.AreEqual(ContentAlignment.MiddleCenter, preview.TextAlign,
            $"{contexto}: la vista previa conserva su alineación.");
    }

    private static void AssertarSwatchElegido(
        FormEditarTituloReporteTemaEscenario escenario,
        string contexto)
    {
        ConfiguracionTituloReporte cfg = escenario.Configuracion;
        Color colorElegido = ColorTranslator.FromHtml(cfg.ColorTexto);

        Assert.AreEqual(colorElegido.ToArgb(), escenario.BtnColor.BackColor.ToArgb(),
            $"{contexto}: la muestra conserva EXACTAMENTE el fondo elegido.");
        Assert.AreEqual(Color.White.ToArgb(), escenario.BtnColor.ForeColor.ToArgb(),
            $"{contexto}: el texto de la muestra usa el primer plano contrastante.");
        FormEditarTituloReporteTemaEscenario.AssertarContraste(
            escenario.BtnColor.ForeColor, escenario.BtnColor.BackColor, 4.5,
            $"{contexto}: primer plano sobre la muestra");
    }

    private static void AssertarBotones(
        FormEditarTituloReporteTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual("Color del texto", escenario.BtnColor.Text,
            $"{contexto}: la muestra conserva su texto.");
        Assert.AreEqual("Guardar", escenario.BtnGuardar.Text,
            $"{contexto}: Guardar conserva su texto.");
        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(DialogResult.OK, escenario.BtnGuardar.DialogResult,
            $"{contexto}: Guardar conserva DialogResult.OK.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel.");
        Assert.AreSame(escenario.BtnGuardar, escenario.Form.AcceptButton,
            $"{contexto}: Guardar sigue siendo AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar sigue siendo CancelButton.");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), escenario.BtnGuardar.BackColor.ToArgb(),
            $"{contexto}: Guardar está tematizado como primario.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.BtnCancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar está tematizado como secundario.");
    }

    private static void AssertarGeometriaYMarco(
        FormEditarTituloReporteTemaEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedDialog.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: la posición sigue relativa al padre.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.ShowInTaskbar, $"{contexto}: el diálogo no va a la barra de tareas.");
        Assert.AreEqual(new Size(520, 250), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");

        Assert.AreEqual(new Point(16, 128), escenario.GrpPreview.Location,
            $"{contexto}: el tema no mueve el grupo de vista previa.");
        Assert.AreEqual(new Size(484, 72), escenario.GrpPreview.Size,
            $"{contexto}: el tema no redimensiona el grupo de vista previa.");
        Assert.AreEqual(new Point(316, 210), escenario.BtnGuardar.Location,
            $"{contexto}: el tema no mueve Guardar.");
        Assert.AreEqual(new Size(88, 32), escenario.BtnGuardar.Size,
            $"{contexto}: el tema no redimensiona Guardar.");
        Assert.AreEqual(new Point(412, 210), escenario.BtnCancelar.Location,
            $"{contexto}: el tema no mueve Cancelar.");
        Assert.AreEqual(new Size(88, 32), escenario.BtnCancelar.Size,
            $"{contexto}: el tema no redimensiona Cancelar.");
    }

    private static bool EsTokenDeTexto(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink.ToArgb()
           || color.ToArgb() == paleta.Ink2.ToArgb()
           || color.ToArgb() == paleta.Muted.ToArgb();

    private static Color FondoEfectivo(Control control)
        => control.BackColor == Color.Transparent
            ? control.Parent?.BackColor ?? SystemColors.Control
            : control.BackColor;
}
