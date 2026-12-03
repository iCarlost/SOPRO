using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #265 — tema de <see cref="FormRendimiento"/> sobre el diálogo real en
/// Azul claro, Grafito claro y Verde claro, con un nombre y una cantidad
/// distintivos (<c>Insumo prueba R-265</c>, <c>4</c>).
///
/// El tema es SOLO pintura: se aplica al final de <c>InitializeComponent</c>,
/// es idempotente y no altera el nombre ni los textos dinámicos, la geometría,
/// las fuentes, <c>Cantidad</c>, <c>DialogResult</c>,
/// <c>AcceptButton</c>/<c>CancelButton</c>, el TextChanged recíproco ni la
/// validación de Aceptar. Nunca se muestra el diálogo ni se pulsan sus
/// botones, así que no se abre el <c>MessageBox</c> de valor inválido.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar (o al fallar el setup).
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormRendimientoTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FormRendimiento construyen controles WinForms " +
            "y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaNombreTextosGeometriaYContrato(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        AssertarTemaAplicado(escenario, paleta, contexto);
        AssertarTextosIniciales(escenario, contexto);
        AssertarContratoDeBotones(escenario, contexto);
        AssertarGeometriaYMarco(escenario, contexto);

        Assert.AreEqual(0m, escenario.Form.Cantidad,
            $"{contexto}: la cantidad sólo se publica al aceptar; el constructor deja el valor por omisión.");
        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el diálogo no se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");

        Assert.IsFalse(
            FormRendimientoTemaEscenario.CapturarVentanas()
                .Any(ventana => ventana.StartsWith(
                    typeof(FormRendimiento).FullName!, StringComparison.Ordinal)),
            $"{contexto}: construir/tematizar no registra el diálogo en Application.OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeEtiquetasYCampos_UsanTokensDeLaPaletaYContraste(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: chrome y campos";

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el cuerpo del diálogo usa CenterBg.");

        AssertarEtiqueta(escenario.LblNombre, paleta.Ink, contexto + ": nombre del insumo");
        AssertarEtiqueta(escenario.LblRendH, paleta.Ink2, contexto + ": rótulo Rendimiento");
        AssertarEtiqueta(escenario.Lbl1RH, paleta.Ink2, contexto + ": rótulo 1 / Rendimiento");

        foreach (TextBox campo in new[] { escenario.TxtRendMedio, escenario.Txt1RMedio })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), campo.BackColor.ToArgb(),
                $"{contexto}: el campo '{campo.Name}' escribe sobre Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), campo.ForeColor.ToArgb(),
                $"{contexto}: el texto del campo '{campo.Name}' usa Ink.");
            Assert.AreEqual(HorizontalAlignment.Right, campo.TextAlign,
                $"{contexto}: el campo '{campo.Name}' conserva su alineación derecha.");
            FormRendimientoTemaEscenario.AssertarContraste(
                campo.ForeColor, campo.BackColor, 4.5,
                $"{contexto}: texto de '{campo.Name}'");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Botones_ConservanSuContratoYAdoptanElEstiloDeLaPaleta(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: botones";

        AssertarContratoDeBotones(escenario, contexto);
        AssertarBotonPrimario(escenario.BtnAceptar, paleta, contexto + ": Aceptar");
        AssertarBotonNeutral(escenario.BtnCancelar, paleta, contexto + ": Cancelar");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TextosDinamicos_RespetanLaCulturaYSeSincronizanEnAmbosSentidos(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        string contexto = $"{presetId}: textos dinámicos";

        AssertarTextosIniciales(escenario, contexto);
        string inicial = escenario.CapturarTextosDinamicos();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(inicial, escenario.CapturarTextosDinamicos(),
            $"{contexto}: reaplicar el tema no altera el nombre ni los textos recíprocos.");

        // "2" y "4" no llevan separador decimal en ninguna cultura: el
        // formulario formatea el recíproco con la cultura actual.
        escenario.Txt1RMedio.Text = "2";
        Assert.AreEqual("2", escenario.Txt1RMedio.Text,
            $"{contexto}: el texto mecanografiado se conserva.");
        Assert.AreEqual(
            FormRendimientoTemaEscenario.FormatearInverso(2m),
            escenario.TxtRendMedio.Text,
            $"{contexto}: 1 / 2 se publica con el formato de la cultura actual.");
        Assert.AreEqual(0m, escenario.Form.Cantidad,
            $"{contexto}: editar un campo no publica Cantidad.");

        escenario.TxtRendMedio.Text = "4";
        Assert.AreEqual("4", escenario.TxtRendMedio.Text,
            $"{contexto}: el texto mecanografiado se conserva.");
        Assert.AreEqual(
            FormRendimientoTemaEscenario.FormatearInverso(4m),
            escenario.Txt1RMedio.Text,
            $"{contexto}: 1 / 4 se publica con el formato de la cultura actual.");
        Assert.AreEqual(0m, escenario.Form.Cantidad,
            $"{contexto}: editar un campo no publica Cantidad.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: editar un campo no acepta ni cancela el diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReaplicarTema_EsIdempotenteYNoAlteraEstructuraGeometriaFuentesTextosNiEventos(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        string contexto = $"{presetId}: reaplicar";

        string visualAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        string textosAntes = escenario.CapturarTextosDinamicos();
        List<string> ventanasAntes = FormRendimientoTemaEscenario.CapturarVentanas();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(visualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: reaplicar el tema no acumula cambios de color, fuente ni relieve.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: el tema no altera geometría, textos, fuentes, bordes, " +
            "alineación, DialogResult, AcceptButton/CancelButton ni eventos.");
        Assert.AreEqual(textosAntes, escenario.CapturarTextosDinamicos(),
            $"{contexto}: el nombre y los textos recíprocos quedan estables.");
        Assert.AreEqual(0m, escenario.Form.Cantidad,
            $"{contexto}: reaplicar el tema no publica Cantidad.");
        CollectionAssert.AreEqual(ventanasAntes,
            FormRendimientoTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra formularios.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el formulario no adopta un DialogResult.");
        Assert.AreSame(escenario.BtnAceptar, escenario.Form.AcceptButton,
            $"{contexto}: AcceptButton sigue apuntando a Aceptar.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: CancelButton sigue apuntando a Cancelar.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoMuestraElDialogoNiRegistraVentanasNiPulsaBotones(string presetId)
    {
        FormRendimientoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormRendimientoTemaEscenario(preset);
        string contexto = $"{presetId}: sin modal";

        List<string> antes = FormRendimientoTemaEscenario.CapturarVentanas();
        Assert.IsFalse(
            antes.Any(ventana => ventana.StartsWith(
                typeof(FormRendimiento).FullName!, StringComparison.Ordinal)),
            $"{contexto}: el diálogo no aparece en Application.OpenForms antes de tematizar.");

        escenario.AplicarTemaDosVeces();

        List<string> despues = FormRendimientoTemaEscenario.CapturarVentanas();
        CollectionAssert.AreEqual(antes, despues,
            $"{contexto}: invocar la costura no registra ni cierra formularios.");
        Assert.IsFalse(escenario.Form.Visible, $"{contexto}: el diálogo sigue oculto.");
        Assert.IsFalse(escenario.Form.Modal, $"{contexto}: el diálogo no es modal.");
        Assert.IsFalse(escenario.Form.IsDisposed, $"{contexto}: el diálogo sigue vivo.");
        Assert.IsFalse(
            despues.Any(ventana => ventana.StartsWith(
                typeof(FormRendimiento).FullName!, StringComparison.Ordinal)),
            $"{contexto}: el diálogo no aparece en Application.OpenForms.");
        Assert.AreEqual(0m, escenario.Form.Cantidad,
            $"{contexto}: no se pulsa Aceptar ni se publica Cantidad.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: no se pulsa ningún botón.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TokensUsadosPorElDialogo_SonLegiblesEnLosTresPresets(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.Surface, 4.5, $"{presetId}: texto de captura sobre Surface");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Ink2, paleta.CenterBg, 4.5, $"{presetId}: rótulos de campo sobre el cuerpo");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.CenterBg, 4.5, $"{presetId}: nombre del insumo sobre el cuerpo");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.Surface, 4.5, $"{presetId}: Cancelar neutral");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HoverBg, 4.5, $"{presetId}: Cancelar en hover");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.SelBg, 4.5, $"{presetId}: Cancelar presionado");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonActive, 4.5, $"{presetId}: Aceptar en reposo");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5, $"{presetId}: Aceptar en hover");
        FormRendimientoTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5, $"{presetId}: Aceptar presionado");
    }

    [TestMethod]
    public void Escenario_RestauraLaPaletaPreviaDelProceso()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        using (var escenario = new FormRendimientoTemaEscenario(SoproTemaPreset.Grafito))
        {
            escenario.AplicarTemaDosVeces();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario debe restaurar EXACTAMENTE la paleta previa del proceso.");
    }

    [TestMethod]
    public void Escenario_RestauraLaPaletaSiFallaElSetup()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTemaPreset presetObjetivo = presetPrevio == SoproTemaPreset.ClaroAzul
            ? SoproTemaPreset.Grafito
            : SoproTemaPreset.ClaroAzul;

        Assert.ThrowsExactly<InvalidOperationException>(
            () => new FormRendimientoTemaEscenario(
                presetObjetivo,
                () => throw new InvalidOperationException("fallo de setup deliberado")));

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "Si falla el setup, el escenario debe restaurar la paleta previa antes de propagar.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }

    private static void AssertarTemaAplicado(
        FormRendimientoTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el constructor deja el cuerpo del diálogo en CenterBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.LblNombre.ForeColor.ToArgb(),
            $"{contexto}: el nombre del insumo usa Ink.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.LblRendH.ForeColor.ToArgb(),
            $"{contexto}: el rótulo Rendimiento usa Ink2.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.Lbl1RH.ForeColor.ToArgb(),
            $"{contexto}: el rótulo 1 / Rendimiento usa Ink2.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.TxtRendMedio.BackColor.ToArgb(),
            $"{contexto}: el campo Rendimiento usa Surface.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Txt1RMedio.BackColor.ToArgb(),
            $"{contexto}: el campo 1 / Rendimiento usa Surface.");
    }

    private static void AssertarTextosIniciales(
        FormRendimientoTemaEscenario escenario,
        string contexto)
    {
        Assert.AreEqual(FormRendimientoTemaEscenario.NombreInsumo, escenario.LblNombre.Text,
            $"{contexto}: el nombre del insumo es el recibido por el constructor.");
        Assert.AreEqual("Rendimiento", escenario.LblRendH.Text,
            $"{contexto}: el rótulo Rendimiento no cambia.");
        Assert.AreEqual("1 / Rendimiento", escenario.Lbl1RH.Text,
            $"{contexto}: el rótulo 1 / Rendimiento no cambia.");
        Assert.AreEqual(
            FormRendimientoTemaEscenario.Formatear(FormRendimientoTemaEscenario.CantidadActual),
            escenario.Txt1RMedio.Text,
            $"{contexto}: la cantidad actual se formatea con la cultura vigente.");
        Assert.AreEqual(
            FormRendimientoTemaEscenario.FormatearInverso(FormRendimientoTemaEscenario.CantidadActual),
            escenario.TxtRendMedio.Text,
            $"{contexto}: el rendimiento inicial es el recíproco exacto de la cantidad actual.");
    }

    private static void AssertarContratoDeBotones(
        FormRendimientoTemaEscenario escenario,
        string contexto)
    {
        Assert.AreEqual("Aceptar", escenario.BtnAceptar.Text,
            $"{contexto}: Aceptar conserva su texto.");
        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(DialogResult.None, escenario.BtnAceptar.DialogResult,
            $"{contexto}: Aceptar conserva DialogResult.None.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel (lo asigna Form.CancelButton).");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el formulario conserva DialogResult.None.");
        Assert.AreSame(escenario.BtnAceptar, escenario.Form.AcceptButton,
            $"{contexto}: Aceptar sigue siendo AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar sigue siendo CancelButton.");
    }

    private static void AssertarGeometriaYMarco(
        FormRendimientoTemaEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual("Rendimiento", form.Text,
            $"{contexto}: el título del diálogo no cambia.");
        Assert.AreEqual(new Size(245, 135), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(FormStartPosition.CenterScreen, form.StartPosition,
            $"{contexto}: la posición inicial no cambia.");
        Assert.AreEqual(AutoScaleMode.Font, form.AutoScaleMode,
            $"{contexto}: el modo de autoescala no cambia.");
    }

    private static void AssertarEtiqueta(Label etiqueta, Color colorEsperado, string contexto)
    {
        Assert.AreEqual(colorEsperado.ToArgb(), etiqueta.ForeColor.ToArgb(),
            $"{contexto}: usa el token de texto esperado; actual=" +
            $"{FormRendimientoTemaEscenario.Argb(etiqueta.ForeColor)}.");
        FormRendimientoTemaEscenario.AssertarContraste(
            etiqueta.ForeColor, FormRendimientoTemaEscenario.FondoEfectivo(etiqueta), 4.5,
            contexto);
    }

    private static void AssertarBotonPrimario(
        Button boton,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: usa el estilo plano del tema.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: releva su BackColor al tema.");
        Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
            $"{contexto}: no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), boton.ForeColor.ToArgb(),
            $"{contexto}: usa OnBrand.");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de la marca.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de la marca.");
        FormRendimientoTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, contexto);
    }

    private static void AssertarBotonNeutral(
        Button boton,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: usa el estilo plano del tema.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: releva su BackColor al tema.");
        Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
            $"{contexto}: conserva su hairline.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            boton.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral del tema.");
        Assert.AreEqual(paleta.Muted.ToArgb(), boton.ForeColor.ToArgb(),
            $"{contexto}: es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover neutral.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado neutral.");
        FormRendimientoTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, contexto);
    }
}
