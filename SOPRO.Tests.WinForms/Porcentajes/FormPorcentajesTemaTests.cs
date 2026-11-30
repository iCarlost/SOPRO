using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Porcentajes;

/// <summary>
/// Issue #229 — tema de <see cref="FormPorcentajes"/> sobre el formulario vivo
/// en ClaroAzul, Grafito claro y ClaroVerde.
///
/// El formulario se construye SIN <c>Show()</c>/<c>Load</c>: el Load recarga
/// desde la base y se suscribe a los eventos estáticos de transferencia; aquí
/// solo se valida que el tema sea pintura y que no ejecute cálculo, preview,
/// persistencia ni eventos. Los textos de la vista previa se sustituyen por
/// centinelas antes de reaplicar para demostrar que el tema no llama a
/// <c>ActualizarPreview</c>.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset y el proyecto global de FormatoHelper.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormPorcentajesTemaTests
{
    private static readonly string[] EtiquetasVistaPrevia =
    {
        "lblCDLabel", "lblOCLabel", "lblCampoLabel", "lblSub1Label",
        "lblFinLabel", "lblSub2Label", "lblUtilLabel", "lblSub3Label",
        "lblCALabel", "lblPUTotalLabel", "lblSeparador",
        "lblCDValor", "lblOCMonto", "lblCampoMonto", "lblSub1Valor",
        "lblFinMonto", "lblSub2Valor", "lblUtilMonto", "lblSub3Valor",
        "lblCargosMonto", "lblPUValor",
    };

    private static readonly string[] RotulosVistaPrevia =
    {
        "lblCDLabel", "lblOCLabel", "lblCampoLabel", "lblSub1Label",
        "lblFinLabel", "lblSub2Label", "lblUtilLabel", "lblSub3Label",
        "lblCALabel",
    };

    private static readonly string[] ValoresVistaPrevia =
    {
        "lblCDValor", "lblOCMonto", "lblCampoMonto", "lblSub1Valor",
        "lblFinMonto", "lblSub2Valor", "lblUtilMonto", "lblSub3Valor",
        "lblCargosMonto",
    };

    private static readonly string[] Numericos =
    {
        "nudCDRef", "nudOC", "nudCampo", "nudFin", "nudUtil", "nudCargos",
    };

    private static readonly string[] Checks =
    {
        "chkOC", "chkCampo", "chkFin", "chkUtil", "chkCargos",
    };

    private static readonly string[] Radios = { "rbSobreCD", "rbAcumulables" };

    private static readonly string[] Botones = { "btnAplicar", "btnCancelar", "btnDesdeIndirectos" };

    private static readonly string[] Grupos =
    {
        "grpReferencia", "grpPorcentajes", "grpModoCalculo", "grpPreview",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Porcentajes construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYHost_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{preset}: el fondo central del formulario es CenterBg.");

        // Exactamente el host existente del header; el tema no agrega ni
        // reparenta hosts y el formulario fija BackColor antes de hospedarlo.
        Assert.AreEqual(1, ContarHosts(escenario.Form),
            $"{preset}: el formulario debe conservar exactamente un ChromeFlotanteHost.");
        ChromeFlotanteHost host = escenario.Host;
        Assert.AreSame(escenario.Form, host.Parent,
            $"{preset}: el host del header vive directamente en el formulario.");
        Assert.AreSame(escenario.Buscar("panelTop"), host.Superficie,
            $"{preset}: el host sigue alojando panelTop.");
        Assert.AreEqual(DockStyle.Top, host.Dock,
            $"{preset}: el host conserva su acople superior.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), host.BackColor.ToArgb(),
            $"{preset}: el aire del host captura el CenterBg tematizado.");

        int dpi = host.DeviceDpi;
        Assert.AreEqual(
            new Padding(
                ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.InsetHorizontalLogico, dpi),
                ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.InsetSuperiorLogico, dpi),
                ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.InsetHorizontalLogico, dpi),
                ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.SeparacionInferiorLogica, dpi)),
            host.Padding,
            $"{preset}: aire lógico del host escalado al DPI real.");

        Control panelTop = escenario.Buscar("panelTop");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), panelTop.BackColor.ToArgb(),
            $"{preset}: la banda del encabezado usa HeaderDark.");

        var titulo = (Label)escenario.Buscar("lblTitulo");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), titulo.ForeColor.ToArgb(),
            $"{preset}: el título estático usa OnHeader.");
        Assert.AreEqual(Color.Transparent.ToArgb(), titulo.BackColor.ToArgb(),
            $"{preset}: el título estático es transparente sobre la banda.");
        Assert.AreEqual("PORCENTAJES", titulo.Text,
            $"{preset}: el tema no cambia el texto del título.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GruposEtiquetasYEntradas_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        foreach (string nombre in Grupos)
        {
            var grupo = (GroupBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), grupo.BackColor.ToArgb(),
                $"{preset}: la tarjeta '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), grupo.ForeColor.ToArgb(),
                $"{preset}: el rótulo heredado de '{nombre}' usa Ink2.");
        }

        Control rotuloReferencia = escenario.Buscar("lblCDRef");
        Assert.AreEqual(paleta.Ink2.ToArgb(), rotuloReferencia.ForeColor.ToArgb(),
            $"{preset}: el rótulo 'Costo Directo:' usa Ink2.");
        AssertarContraste(rotuloReferencia.ForeColor, paleta.Surface, 4.5,
            $"{preset}: rótulo sobre la superficie de la tarjeta");

        foreach (string nombre in Numericos)
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), nud.BackColor.ToArgb(),
                $"{preset}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), nud.ForeColor.ToArgb(),
                $"{preset}: el texto del editor '{nombre}' usa Ink.");
            AssertarContraste(nud.ForeColor, nud.BackColor, 4.5,
                $"{preset}: texto de '{nombre}'");

            Assert.IsTrue(nud.Controls.Count > 0,
                $"{preset}: '{nombre}' debe exponer su superficie interna de edición.");
            Assert.AreEqual(paleta.Surface.ToArgb(), nud.Controls[0].BackColor.ToArgb(),
                $"{preset}: la superficie interna de edición de '{nombre}' usa Surface.");
        }

        foreach (string nombre in Checks.Concat(Radios))
        {
            Control eleccion = escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), eleccion.BackColor.ToArgb(),
                $"{preset}: '{nombre}' se apoya en la Surface de la tarjeta.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), eleccion.ForeColor.ToArgb(),
                $"{preset}: el texto de '{nombre}' usa Ink2.");
            AssertarContraste(eleccion.ForeColor, eleccion.BackColor, 4.5,
                $"{preset}: texto de '{nombre}'");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void VistaPrevia_ConservaLaJerarquiaRotuloValorYResultadoFinal(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        int? colorRotulo = null;
        foreach (string nombre in RotulosVistaPrevia)
        {
            Color color = escenario.Buscar(nombre).ForeColor;
            Assert.IsTrue(EsTokenSecundario(color, paleta),
                $"{preset}: el rótulo de preview '{nombre}' debe usar Ink2 o Muted.");
            AssertarContraste(color, paleta.Surface, 4.5,
                $"{preset}: rótulo de preview '{nombre}'");

            colorRotulo ??= color.ToArgb();
            Assert.AreEqual(colorRotulo.Value, color.ToArgb(),
                $"{preset}: todos los rótulos de preview comparten el mismo token secundario.");
        }

        foreach (string nombre in ValoresVistaPrevia)
        {
            Color color = escenario.Buscar(nombre).ForeColor;
            Assert.AreEqual(paleta.Ink.ToArgb(), color.ToArgb(),
                $"{preset}: el valor de preview '{nombre}' usa Ink.");
            AssertarContraste(color, paleta.Surface, 4.5,
                $"{preset}: valor de preview '{nombre}'");
        }

        // Resultado final: el único valor con acento de marca, para que la
        // jerarquía no dependa solo de la posición.
        Color colorFinal = escenario.Buscar("lblPUValor").ForeColor;
        Assert.AreEqual(paleta.Brand.ToArgb(), colorFinal.ToArgb(),
            $"{preset}: el precio unitario final usa Brand.");
        AssertarContraste(colorFinal, paleta.Surface, 4.5,
            $"{preset}: precio unitario final");

        Color colorRotuloTotal = escenario.Buscar("lblPUTotalLabel").ForeColor;
        Assert.IsTrue(
            colorRotuloTotal.ToArgb() == paleta.Ink.ToArgb()
            || colorRotuloTotal.ToArgb() == paleta.Ink2.ToArgb()
            || colorRotuloTotal.ToArgb() == paleta.Muted.ToArgb(),
            $"{preset}: el rótulo del total usa un token de texto del tema.");

        Color colorSeparador = escenario.Buscar("lblSeparador").ForeColor;
        Assert.IsTrue(
            colorSeparador.ToArgb() == paleta.SurfaceBorder.ToArgb()
            || EsTokenSecundario(colorSeparador, paleta),
            $"{preset}: el separador de preview usa un token discreto del tema.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Botones_ConservanLaJerarquiaPrimarioSecundarioYNeutral(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        var aplicar = (Button)escenario.Buscar("btnAplicar");
        Assert.AreEqual(FlatStyle.Flat, aplicar.FlatStyle,
            $"{preset}: 'Aplicar' conserva el estilo plano del tema.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), aplicar.ForeColor.ToArgb(),
            $"{preset}: 'Aplicar' es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), aplicar.BackColor.ToArgb(),
            $"{preset}: 'Aplicar' usa el relleno de marca.");
        Assert.AreEqual(0, aplicar.FlatAppearance.BorderSize,
            $"{preset}: 'Aplicar' no lleva hairline.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(), aplicar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{preset}: hover de 'Aplicar'.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(), aplicar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{preset}: presionado de 'Aplicar'.");
        AssertarContraste(aplicar.ForeColor, aplicar.BackColor, 4.5,
            $"{preset}: texto de 'Aplicar'");

        var desdeIndirectos = (Button)escenario.Buscar("btnDesdeIndirectos");
        Assert.AreEqual(FlatStyle.Flat, desdeIndirectos.FlatStyle,
            $"{preset}: 'Desde Indirectos' conserva el estilo plano.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), desdeIndirectos.ForeColor.ToArgb(),
            $"{preset}: 'Desde Indirectos' es la acción secundaria (Ink2).");
        Assert.AreEqual(paleta.Surface.ToArgb(), desdeIndirectos.BackColor.ToArgb(),
            $"{preset}: 'Desde Indirectos' usa la superficie clara.");
        Assert.AreEqual(1, desdeIndirectos.FlatAppearance.BorderSize,
            $"{preset}: 'Desde Indirectos' lleva hairline.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), desdeIndirectos.FlatAppearance.BorderColor.ToArgb(),
            $"{preset}: borde de 'Desde Indirectos'.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(), desdeIndirectos.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{preset}: hover de 'Desde Indirectos'.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), desdeIndirectos.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{preset}: presionado de 'Desde Indirectos'.");
        AssertarContraste(desdeIndirectos.ForeColor, desdeIndirectos.BackColor, 4.5,
            $"{preset}: texto de 'Desde Indirectos'");

        var cancelar = (Button)escenario.Buscar("btnCancelar");
        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{preset}: 'Cancelar' conserva el estilo plano.");
        Assert.AreEqual(paleta.Muted.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{preset}: 'Cancelar' es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{preset}: 'Cancelar' usa la superficie clara del diálogo.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{preset}: 'Cancelar' conserva su hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{preset}: borde neutral de 'Cancelar'.");
        AssertarContraste(cancelar.ForeColor, cancelar.BackColor, 4.5,
            $"{preset}: texto de 'Cancelar'");

        Assert.AreNotEqual(aplicar.BackColor.ToArgb(), desdeIndirectos.BackColor.ToArgb(),
            $"{preset}: primario y secundario no comparten relleno.");
        Assert.AreNotEqual(desdeIndirectos.ForeColor.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{preset}: secundario (Ink2) y neutral (Muted) se distinguen por el texto.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);

        escenario.AplicarTema();
        Dictionary<string, string> primera = CapturarContratoVisual(escenario);

        escenario.AplicarTema();
        Dictionary<string, string> segunda = CapturarContratoVisual(escenario);

        AssertarDiccionariosIguales(primera, segunda,
            $"{preset}: reaplicar el tema debe ser idempotente");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReaplicarTema_NoCambiaValoresEstadosPreviewGeometriaNiPersistencia(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);

        SembrarTextosCentinela(escenario);

        List<string> antes = CapturarEstado(escenario);
        escenario.AplicarTema();
        escenario.AplicarTema();
        List<string> despues = CapturarEstado(escenario);

        CollectionAssert.AreEqual(antes, despues,
            $"{preset}: el tema no debe alterar valores, estados, preview, geometría, " +
            "orden de tabulación, proyecto ni filas de la base.");

        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el tema no debe dejar cambios pendientes en el DbContext.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoDisparaEventosEstaticosNiLoadNiModificaPreview(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new PorcentajesTemaEscenario(preset);

        SembrarTextosCentinela(escenario);
        Dictionary<string, string> previewAntes = CapturarTextosPreview(escenario);

        int porcentajes = 0;
        int indirectos = 0;
        int financiamiento = 0;
        int utilidad = 0;
        int cargas = 0;

        EventHandler onPorcentajes = (_, _) => porcentajes++;
        EventHandler onIndirectos = (_, _) => indirectos++;
        EventHandler onFinanciamiento = (_, _) => financiamiento++;
        EventHandler onUtilidad = (_, _) => utilidad++;
        EventHandler onLoad = (_, _) => cargas++;

        FormPorcentajes.PorcentajesActualizados += onPorcentajes;
        FormIndirectos.IndirectosTransferidos += onIndirectos;
        FormFinanciamiento.FinanciamientoTransferido += onFinanciamiento;
        FormUtilidad.UtilidadTransferida += onUtilidad;
        escenario.Form.Load += onLoad;

        try
        {
            escenario.AplicarTema();
            escenario.AplicarTema();
        }
        finally
        {
            FormPorcentajes.PorcentajesActualizados -= onPorcentajes;
            FormIndirectos.IndirectosTransferidos -= onIndirectos;
            FormFinanciamiento.FinanciamientoTransferido -= onFinanciamiento;
            FormUtilidad.UtilidadTransferida -= onUtilidad;
            escenario.Form.Load -= onLoad;
        }

        Assert.AreEqual(0, porcentajes, $"{preset}: el tema no dispara PorcentajesActualizados.");
        Assert.AreEqual(0, indirectos, $"{preset}: el tema no dispara IndirectosTransferidos.");
        Assert.AreEqual(0, financiamiento, $"{preset}: el tema no dispara FinanciamientoTransferido.");
        Assert.AreEqual(0, utilidad, $"{preset}: el tema no dispara UtilidadTransferida.");
        Assert.AreEqual(0, cargas, $"{preset}: el tema no dispara el ciclo Load.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{preset}: reaplicar el tema no cierra ni libera el formulario.");

        Dictionary<string, string> previewDespues = CapturarTextosPreview(escenario);
        AssertarDiccionariosIguales(previewAntes, previewDespues,
            $"{preset}: el tema no puede llamar a ActualizarPreview");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TokensDelTemaUsadosPorElFormulario_SonLegiblesEnLosTresPresets(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // Pares exactos que consume el formulario. Se validan aquí además de
        // los formularios vivos para que la garantía de contraste no dependa
        // del orden de las pruebas ni de la paleta activa del equipo.
        AssertarContraste(paleta.OnHeader, paleta.HeaderDark, 4.5, $"{preset}: título sobre header");
        AssertarContraste(paleta.Ink2, paleta.Surface, 4.5, $"{preset}: rótulos sobre tarjeta");
        AssertarContraste(paleta.Ink, paleta.Surface, 4.5, $"{preset}: valores sobre tarjeta");
        AssertarContraste(paleta.Muted, paleta.Surface, 4.5, $"{preset}: texto discreto sobre tarjeta");
        AssertarContraste(paleta.OnBrand, paleta.RibbonActive, 4.5, $"{preset}: primario en reposo");
        AssertarContraste(paleta.OnBrand, paleta.BrandHover, 4.5, $"{preset}: primario en hover");
        AssertarContraste(paleta.OnBrand, paleta.RibbonDown, 4.5, $"{preset}: primario presionado");
        AssertarContraste(paleta.Muted, paleta.Surface, 4.5, $"{preset}: acción neutral");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void SembrarTextosCentinela(PorcentajesTemaEscenario escenario)
    {
        foreach (string nombre in EtiquetasVistaPrevia)
            escenario.Buscar(nombre).Text = $"__{nombre}__";
    }

    private static Dictionary<string, string> CapturarTextosPreview(PorcentajesTemaEscenario escenario)
        => EtiquetasVistaPrevia.ToDictionary(
            nombre => nombre,
            nombre => escenario.Buscar(nombre).Text,
            StringComparer.Ordinal);

    private static List<string> CapturarEstado(PorcentajesTemaEscenario escenario)
    {
        var lineas = new List<string>
        {
            $"form.client={escenario.Form.ClientSize.Width}x{escenario.Form.ClientSize.Height}",
            $"form.text={Texto(escenario.Form.Text)}",
            $"formato.decimales={FormatoHelper.DecimalesCantidad}|" +
            $"{FormatoHelper.DecimalesImporte}|{FormatoHelper.DecimalesPorcentaje}",
            $"hosts={ContarHosts(escenario.Form)}",
        };

        ChromeFlotanteHost host = escenario.Host;
        lineas.Add($"host.parent={host.Parent?.Name}");
        lineas.Add($"host.superficie={host.Superficie.Name}");
        lineas.Add($"host.dock={host.Dock}");
        lineas.Add($"host.padding={PaddingTexto(host.Padding)}");
        lineas.Add($"host.bounds={BoundsTexto(host.Bounds)}");

        CapturarControles(escenario.Form, "root", lineas);

        foreach (string nombre in Numericos)
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            lineas.Add(
                $"nud:{nombre}:value={nud.Value.ToString(CultureInfo.InvariantCulture)}" +
                $":min={nud.Minimum.ToString(CultureInfo.InvariantCulture)}" +
                $":max={nud.Maximum.ToString(CultureInfo.InvariantCulture)}" +
                $":decimales={nud.DecimalPlaces}" +
                $":incremento={nud.Increment.ToString(CultureInfo.InvariantCulture)}" +
                $":enabled={nud.Enabled}:tab={nud.TabIndex}" +
                $":text={Texto(nud.Text)}");
        }

        foreach (string nombre in Checks)
        {
            var casilla = (CheckBox)escenario.Buscar(nombre);
            lineas.Add(
                $"check:{nombre}:checked={casilla.Checked}:enabled={casilla.Enabled}" +
                $":tab={casilla.TabIndex}:text={Texto(casilla.Text)}");
        }

        foreach (string nombre in Radios)
        {
            var radio = (RadioButton)escenario.Buscar(nombre);
            lineas.Add(
                $"radio:{nombre}:checked={radio.Checked}:enabled={radio.Enabled}" +
                $":tab={radio.TabIndex}:text={Texto(radio.Text)}");
        }

        foreach (string nombre in Botones)
        {
            var boton = (Button)escenario.Buscar(nombre);
            lineas.Add(
                $"boton:{nombre}:text={Texto(boton.Text)}:dialog={boton.DialogResult}" +
                $":enabled={boton.Enabled}:visible={boton.Visible}" +
                $":tab={boton.TabIndex}:bounds={BoundsTexto(boton.Bounds)}");
        }

        Dictionary<string, string> preview = CapturarTextosPreview(escenario);
        foreach (var par in preview.OrderBy(par => par.Key, StringComparer.Ordinal))
            lineas.Add($"preview:{par.Key}:text={Texto(par.Value)}");

        Proyecto proyecto = escenario.Proyecto;
        lineas.Add($"proyecto.objeto={ProyectoTexto(proyecto)}");
        lineas.Add($"contexto.hasChanges={escenario.Contexto.ChangeTracker.HasChanges()}");

        using var ctx = new SOPROContext(escenario.DbPath);
        Proyecto enBase = ctx.Proyectos.AsNoTracking().Single(p => p.Id == proyecto.Id);
        lineas.Add($"proyecto.db={ProyectoTexto(enBase)}");
        lineas.Add($"filas={ctx.Proyectos.Count()}|" +
                   $"{ctx.ConceptosPresupuesto.Count()}|{ctx.ConfiguracionesIndirectos.Count()}");

        return lineas.OrderBy(linea => linea, StringComparer.Ordinal).ToList();
    }

    private static void CapturarControles(Control padre, string ruta, List<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            lineas.Add(
                $"ctrl:{rutaHija}:type={hijo.GetType().FullName}" +
                $":bounds={BoundsTexto(hijo.Bounds)}" +
                $":tab={hijo.TabIndex}:dock={hijo.Dock}" +
                $":visible={hijo.Visible}:enabled={hijo.Enabled}" +
                $":text={Texto(hijo.Text)}");

            CapturarControles(hijo, rutaHija, lineas);
        }
    }

    private static Dictionary<string, string> CapturarContratoVisual(PorcentajesTemaEscenario escenario)
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarControlVisual(escenario.Form, "form", valores);
        CapturarControlVisual(escenario.Host, "panelTopHost", valores);
        CapturarControlesVisuales(escenario.Form, "root", valores);
        valores["host.padding"] = PaddingTexto(escenario.Host.Padding);
        return new Dictionary<string, string>(valores, StringComparer.Ordinal);
    }

    private static void CapturarControlesVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";
            CapturarControlVisual(hijo, rutaHija, valores);
            CapturarControlesVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarControlVisual(
        Control control,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[$"{clave}.back"] = control.BackColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.fore"] = control.ForeColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.font"] = FontTexto(control.Font);
        valores[$"{clave}.flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{boton.FlatAppearance.BorderColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseOverBackColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseDownBackColor.ToArgb()}|" +
              $"{boton.UseVisualStyleBackColor}"
            : string.Empty;
        valores[$"{clave}.region"] = (control.Region is not null).ToString();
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

    private static bool EsTokenSecundario(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink2.ToArgb()
           || color.ToArgb() == paleta.Muted.ToArgb();

    private static int ContarHosts(Control raiz)
        => (raiz is ChromeFlotanteHost ? 1 : 0)
           + raiz.Controls.Cast<Control>().Sum(ContarHosts);

    private static string ProyectoTexto(Proyecto proyecto)
        => $"{proyecto.Id}|{proyecto.PorcentajeIndirectosCentral}|" +
           $"{proyecto.PorcentajeIndirectosCampo}|{proyecto.PorcentajeFinanciamiento}|" +
           $"{proyecto.PorcentajeUtilidad}|{proyecto.PorcentajeCargosAdicionales}|" +
           $"{proyecto.ModoCalculoPorcentajes}";

    private static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    private static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

    private static string FontTexto(Font? font)
        => font is null
            ? string.Empty
            : $"{font.Name}|{font.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{font.Style}|{font.Unit}";

    private static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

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
