using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Models;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #257 — tema de <see cref="FormConfiguracionVisualGantt"/> en
/// ClaroAzul, Grafito claro y ClaroVerde sobre el diálogo real, con un
/// <see cref="GanttVisualSettings"/> de valores personalizados y distintivos.
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente
/// y no altera geometría, textos, fuentes de estructura, visibilidad,
/// habilitación, AutoSize, jerarquía/orden de controles, AcceptButton,
/// CancelButton ni DialogResult. La vista previa conserva su fondo blanco
/// exacto y sus manejadores de Paint; las muestras de color conservan el
/// ForeColor de los ajustes.
///
/// No se muestra el formulario ni se hace clic en ningún botón: los botones de
/// fuente/color abren diálogos modales nativos. La paleta es GLOBAL al
/// proceso: la clase está marcada [DoNotParallelize] y cada escenario restaura
/// el preset previo al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormConfiguracionVisualGanttTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del Gantt construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaAjustesMuestrasYVistaPrevia(string presetId)
    {
        FormConfiguracionVisualGanttTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConfiguracionVisualGanttTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        // Cuerpo del diálogo: aire central del tema. La vista previa NO se
        // tematiza: sigue siendo el lienzo blanco donde se muestra el formato.
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del diálogo es CenterBg.");
        Assert.AreEqual(Color.White.ToArgb(), escenario.Preview.BackColor.ToArgb(),
            $"{contexto}: la vista previa conserva el blanco exacto.");
        Assert.AreEqual(BorderStyle.FixedSingle, escenario.Preview.BorderStyle,
            $"{contexto}: la vista previa conserva su borde nativo.");
        Assert.IsTrue(escenario.PaintHandlersPreview > 0,
            $"{contexto}: la vista previa conserva al menos un manejador de Paint.");
        Assert.IsFalse(string.IsNullOrEmpty(escenario.FirmaPaintPreview),
            $"{contexto}: se puede leer la firma del pintado de la vista previa.");

        AssertarRotulos(escenario, paleta, contexto);

        // Jerarquía de acciones: Aceptar primaria; Cancelar, Restablecer y el
        // selector de fuente secundarios.
        AssertarBotonPrimario(escenario.BtnAceptar, paleta, contexto);
        AssertarBotonSecundario(escenario.BtnCancelar, paleta, contexto);
        AssertarBotonSecundario(escenario.BtnRestablecer, paleta, contexto);
        AssertarBotonSecundario(escenario.BtnFuente, paleta, contexto);

        // Las muestras de color son DATO del usuario: conservan el ForeColor
        // de los ajustes, no un token de texto del tema.
        foreach ((string nombre, Button boton, Color esperado) in escenario.Muestras)
            AssertarBotonMuestra(nombre, boton, esperado, paleta, contexto);

        AssertarCabeceraYTextos(escenario, contexto);
        AssertarAjustesDelFormulario(escenario, contexto);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotenteYConservaContratoAjustesYVistaPrevia(string presetId)
    {
        FormConfiguracionVisualGanttTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConfiguracionVisualGanttTemaEscenario(preset);
        string contexto = $"{presetId}: reaplicar tema";

        string contratoAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        string ajustesFormularioAntes = escenario.CapturarAjustesDelFormulario();
        string ajustesEntradaAntes = escenario.CapturarAjustes();
        int paintAntes = escenario.PaintHandlersPreview;
        string firmaPaintAntes = escenario.FirmaPaintPreview;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(contratoAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, relieve y ForeColor de muestras quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: geometría, textos, fuentes, orden y estados quedan idénticos.");
        Assert.AreEqual(ajustesFormularioAntes, escenario.CapturarAjustesDelFormulario(),
            $"{contexto}: Settings devuelve los mismos valores y fuente.");
        Assert.AreEqual(ajustesEntradaAntes, escenario.CapturarAjustes(),
            $"{contexto}: la entrada original no se muta.");
        Assert.AreEqual(paintAntes, escenario.PaintHandlersPreview,
            $"{contexto}: no se acumulan manejadores de Paint en la vista previa.");
        Assert.AreEqual(firmaPaintAntes, escenario.FirmaPaintPreview,
            $"{contexto}: el pintado original de la vista previa no se reemplaza.");

        // El contrato reaplicado sigue cumpliendo el tema, no sólo es estable.
        Assert.AreEqual(Color.White.ToArgb(), escenario.Preview.BackColor.ToArgb(),
            $"{contexto}: la vista previa sigue blanca.");
        foreach ((string nombre, Button boton, Color esperado) in escenario.Muestras)
            AssertarBotonMuestra(nombre, boton, esperado, SoproTheme.GetPalette(preset), contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoAlteraEstructuraNiAbreVentanasNiMutaLaEntrada(string presetId)
    {
        FormConfiguracionVisualGanttTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        string contexto = $"{presetId}: aislamiento";
        List<string> ventanasAntes = FormConfiguracionVisualGanttTemaEscenario.CapturarVentanas();
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        var escenario = new FormConfiguracionVisualGanttTemaEscenario(preset);
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.IsFalse(escenario.Form.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            Assert.IsFalse(System.Windows.Forms.Application.OpenForms.Cast<Form>().Contains(escenario.Form),
                $"{contexto}: el formulario no entra en OpenForms.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormConfiguracionVisualGanttTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas.");

            string estructuraAntes = escenario.CapturarEstructura();
            string ajustesEntradaAntes = escenario.CapturarAjustes();

            escenario.AplicarTemaDosVeces();

            Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
                $"{contexto}: la estructura no cambia al tematizar.");
            Assert.AreEqual(ajustesEntradaAntes, escenario.CapturarAjustes(),
                $"{contexto}: la entrada original no se muta al tematizar.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormConfiguracionVisualGanttTemaEscenario.CapturarVentanas(),
                $"{contexto}: tematizar no abre ventanas ni diálogos nativos.");
            Assert.IsFalse(string.IsNullOrEmpty(escenario.FirmaPaintPreview),
                $"{contexto}: el pintado de la vista previa sigue registrado.");
            Assert.IsFalse(escenario.Form.IsDisposed,
                $"{contexto}: tematizar no cierra el diálogo.");
        }
        finally
        {
            escenario.Dispose();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            $"{contexto}: el escenario restaura la paleta global previa.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Settings_ConservaTodosLosValoresPersonalizadosYLaFuente(string presetId)
    {
        FormConfiguracionVisualGanttTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConfiguracionVisualGanttTemaEscenario(preset);
        string contexto = $"{presetId}: Settings";

        escenario.AplicarTemaDosVeces();

        GanttVisualSettings devueltos = escenario.Settings;
        Assert.AreEqual("Times New Roman", devueltos.FontFamilyName,
            $"{contexto}: conserva la familia personalizada.");
        Assert.AreEqual(FontStyle.Bold | FontStyle.Italic, devueltos.FontStyle,
            $"{contexto}: conserva el estilo personalizado.");
        Assert.AreEqual(Color.FromArgb(0x11, 0x22, 0x33).ToArgb(),
            devueltos.TextColor.ToArgb(), $"{contexto}: conserva TextColor.");
        Assert.AreEqual(Color.FromArgb(0x44, 0x55, 0x66).ToArgb(),
            devueltos.OutlineColor.ToArgb(), $"{contexto}: conserva OutlineColor.");
        Assert.AreEqual(Color.FromArgb(0x77, 0x88, 0x99).ToArgb(),
            devueltos.NormalBarColor.ToArgb(), $"{contexto}: conserva NormalBarColor.");
        Assert.AreEqual(Color.FromArgb(0xAA, 0xBB, 0xCC).ToArgb(),
            devueltos.CriticalBarColor.ToArgb(), $"{contexto}: conserva CriticalBarColor.");
        Assert.AreEqual(Color.FromArgb(0xDD, 0xEE, 0xFF).ToArgb(),
            devueltos.SummaryBarColor.ToArgb(), $"{contexto}: conserva SummaryBarColor.");

        using Font fuente = devueltos.CreateFinancialTextFont(8f);
        Assert.AreEqual("Times New Roman", fuente.Name,
            $"{contexto}: la fuente devuelta usa la familia personalizada.");
        Assert.AreEqual(FontStyle.Bold | FontStyle.Italic, fuente.Style,
            $"{contexto}: la fuente devuelta usa el estilo personalizado.");
        Assert.AreEqual(8f, fuente.Size,
            $"{contexto}: la fuente devuelta conserva el tamaño solicitado.");

        // Dos lecturas de Settings devuelven instantáneas independientes con
        // los mismos valores (el formulario clona en cada salida).
        GanttVisualSettings otra = escenario.Settings;
        Assert.AreNotSame(devueltos, otra,
            $"{contexto}: Settings devuelve una instantánea, no la instancia mutable.");
        Assert.AreEqual(FormConfiguracionVisualGanttTemaEscenario.CapturarAjustes(devueltos),
            FormConfiguracionVisualGanttTemaEscenario.CapturarAjustes(otra),
            $"{contexto}: dos instantáneas consecutivas coinciden.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════════

    private static void AssertarRotulos(
        FormConfiguracionVisualGanttTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(2, escenario.Rotulos.Count,
            $"{contexto}: el tema no agrega ni quita rótulos.");
        Assert.IsTrue(escenario.Rotulos.Any(rotulo => rotulo.Text == "Fuente importes:"),
            $"{contexto}: existe el rótulo de fuente.");
        Assert.IsTrue(escenario.Rotulos.Contains(escenario.LblFuenteValor),
            $"{contexto}: el valor de la fuente pertenece a los rótulos del diálogo.");

        foreach (Label rotulo in escenario.Rotulos)
        {
            Assert.IsTrue(
                FormConfiguracionVisualGanttTemaEscenario.EsTokenDeTexto(rotulo.ForeColor, paleta),
                $"{contexto}: el rótulo '{rotulo.Text}' usa un token de texto del tema " +
                $"(Ink/Ink2/Muted); actual=" +
                $"{FormConfiguracionVisualGanttTemaEscenario.Argb(rotulo.ForeColor)}.");
            FormConfiguracionVisualGanttTemaEscenario.AssertarContraste(
                rotulo.ForeColor, escenario.Form.BackColor, 4.5,
                $"{contexto}: rótulo '{rotulo.Text}' sobre CenterBg");
        }
    }

    private static void AssertarBotonPrimario(Button boton, SoproTemaPaleta paleta, string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: '{boton.Text}' es plano.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: '{boton.Text}' releva su BackColor al tema.");
        Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
            $"{contexto}: '{boton.Text}' no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), boton.ForeColor.ToArgb(),
            $"{contexto}: '{boton.Text}' es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: '{boton.Text}' usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de '{boton.Text}'.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de '{boton.Text}'.");
        FormConfiguracionVisualGanttTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: texto de '{boton.Text}'");
    }

    private static void AssertarBotonSecundario(Button boton, SoproTemaPaleta paleta, string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: '{boton.Text}' es plano.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: '{boton.Text}' releva su BackColor al tema.");
        Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
            $"{contexto}: '{boton.Text}' lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            boton.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de '{boton.Text}'.");
        Assert.IsTrue(
            boton.ForeColor.ToArgb() == paleta.Ink2.ToArgb()
            || boton.ForeColor.ToArgb() == paleta.Muted.ToArgb(),
            $"{contexto}: '{boton.Text}' es secundaria (Ink2 o Muted); actual=" +
            $"{FormConfiguracionVisualGanttTemaEscenario.Argb(boton.ForeColor)}.");
        Assert.AreEqual(paleta.Surface.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: '{boton.Text}' usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de '{boton.Text}'.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de '{boton.Text}'.");
        FormConfiguracionVisualGanttTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: texto de '{boton.Text}'");
    }

    /// <summary>
    /// Muestra de color: superficie/relieve del tema como botón secundario,
    /// pero su ForeColor es el color personalizado del ajuste (no se contrasta
    /// como texto: es una ficha de color, no una etiqueta).
    /// </summary>
    private static void AssertarBotonMuestra(
        string nombre,
        Button boton,
        Color esperado,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(esperado.ToArgb(), boton.ForeColor.ToArgb(),
            $"{contexto}: la muestra {nombre} conserva su color de ajuste.");
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: la muestra {nombre} usa relieve plano.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: la muestra {nombre} releva su BackColor al tema.");
        Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
            $"{contexto}: la muestra {nombre} lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            boton.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de la muestra {nombre}.");
        Assert.AreEqual(paleta.Surface.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: la muestra {nombre} usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de la muestra {nombre}.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de la muestra {nombre}.");
    }

    private static void AssertarCabeceraYTextos(
        FormConfiguracionVisualGanttTemaEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual("Configurar apariencia del Gantt", form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedDialog.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: el diálogo conserva su posición relativa al padre.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.IsFalse(form.ShowInTaskbar, $"{contexto}: el diálogo no aparece en la barra de tareas.");
        Assert.AreEqual(new Size(430, 355), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(DialogResult.None, form.DialogResult,
            $"{contexto}: el tema no cambia el DialogResult inicial.");

        Assert.AreSame(escenario.BtnAceptar, form.AcceptButton,
            $"{contexto}: Aceptar sigue siendo el AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, form.CancelButton,
            $"{contexto}: Cancelar sigue siendo el CancelButton.");

        Assert.AreEqual("Aceptar", escenario.BtnAceptar.Text,
            $"{contexto}: el texto de Aceptar no cambia.");
        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: el texto de Cancelar no cambia.");
        Assert.AreEqual("Restablecer", escenario.BtnRestablecer.Text,
            $"{contexto}: el texto de Restablecer no cambia.");
        Assert.AreEqual("Cambiar tipo de fuente...", escenario.BtnFuente.Text,
            $"{contexto}: el texto del selector de fuente no cambia.");
        Assert.AreEqual("Color texto importes...", escenario.BtnTexto.Text,
            $"{contexto}: el texto de la muestra de texto no cambia.");
        Assert.AreEqual("Color contorno texto...", escenario.BtnContorno.Text,
            $"{contexto}: el texto de la muestra de contorno no cambia.");
        Assert.AreEqual("Color barra normal...", escenario.BtnBarraNormal.Text,
            $"{contexto}: el texto de la muestra normal no cambia.");
        Assert.AreEqual("Color barra crítica...", escenario.BtnBarraCritica.Text,
            $"{contexto}: el texto de la muestra crítica no cambia.");
        Assert.AreEqual("Color barra resumen...", escenario.BtnBarraResumen.Text,
            $"{contexto}: el texto de la muestra de resumen no cambia.");

        string fuenteEsperada = $"{escenario.Ajustes.FontFamilyName}, {escenario.Ajustes.FontStyle}";
        Assert.AreEqual(fuenteEsperada, escenario.LblFuenteValor.Text,
            $"{contexto}: el valor visible de la fuente corresponde a los ajustes.");
    }

    private static void AssertarAjustesDelFormulario(
        FormConfiguracionVisualGanttTemaEscenario escenario,
        string contexto)
    {
        Assert.AreEqual(
            FormConfiguracionVisualGanttTemaEscenario.CapturarAjustes(escenario.Ajustes),
            escenario.CapturarAjustesDelFormulario(),
            $"{contexto}: Settings conserva todos los valores personalizados y la fuente.");
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }
}
