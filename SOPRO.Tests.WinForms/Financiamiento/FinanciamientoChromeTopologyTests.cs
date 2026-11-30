using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Financiamiento;

/// <summary>
/// Regresión de topología del chrome flotante de Financiamiento: el módulo
/// hospeda EXACTAMENTE el header (panelTop) y la toolbar (panelToolbar). El
/// grid de flujo, el panel de parámetros, el panel de resultado y la barra de
/// estado conservan padre, acople y ausencia de Region.
///
/// No depende del seam de tema: valida la topología del constructor actual.
/// </summary>
[STATestClass]
[DoNotParallelize] // Construye un formulario real y restaura la paleta/proyecto global.
public class FinanciamientoChromeTopologyTests
{
    [TestMethod]
    public void Formulario_HospedaSoloHeaderYToolbar_YCuerpoQuedaIntacto()
    {
        using var escenario = new FinanciamientoTemaEscenario(SoproTemaPreset.ClaroAzul);
        Form form = escenario.Form;

        AssertarHost(escenario, "panelTopHost", "panelTop", ChromeFlotanteHost.InsetSuperiorLogico);
        AssertarHost(escenario, "panelToolbarHost", "panelToolbar", aireExteriorLogico: 0);
        AssertarSinMasHosts(form, hosts: 2);

        AssertarBandaIntacta(escenario, "dgvFlujo", DockStyle.Fill);
        AssertarBandaIntacta(escenario, "panelParams", DockStyle.Left);
        AssertarBandaIntacta(escenario, "panelResultado", DockStyle.Bottom);
        AssertarBandaIntacta(escenario, "statusStrip", DockStyle.Bottom);

        Control.ControlCollection controles = form.Controls;
        var indices = controles.Cast<Control>().ToDictionary(c => c.Name, controles.GetChildIndex);

        Assert.IsTrue(indices["panelTopHost"] > indices["panelToolbarHost"],
            "El header debe acoplarse antes (quedar más arriba) que la toolbar.");
    }

    private static void AssertarHost(
        FinanciamientoTemaEscenario escenario,
        string nombreHost,
        string nombreSuperficie,
        int aireExteriorLogico)
    {
        var host = (ChromeFlotanteHost)escenario.Buscar(nombreHost);
        Assert.AreSame(escenario.Form, host.Parent, $"{nombreHost} vive en el formulario.");
        Assert.AreEqual(nombreSuperficie, host.Superficie.Name, "El host aloja la superficie correcta.");
        Assert.AreSame(host, host.Superficie.Parent, "La superficie vive dentro del host.");
        Assert.AreEqual(DockStyle.Top, host.Dock, $"{nombreHost}: acople del host.");
        Assert.AreEqual(DockStyle.Top, host.Superficie.Dock, $"{nombreHost}: acople original de la superficie.");
        Assert.AreEqual(escenario.Form.BackColor.ToArgb(), host.BackColor.ToArgb(),
            $"{nombreHost}: el host captura el BackColor del formulario.");

        Region? region = host.Superficie.Region;
        Assert.IsNotNull(region, $"{nombreSuperficie} conserva su Region redondeada.");
        Assert.IsFalse(region!.IsVisible(0, 0), $"{nombreSuperficie}: esquina redondeada.");
        Assert.IsTrue(region.IsVisible(host.Superficie.Width / 2, host.Superficie.Height / 2),
            $"{nombreSuperficie}: centro visible.");

        int dpi = host.DeviceDpi;
        int lados = ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.InsetHorizontalLogico, dpi);
        int exterior = ChromeFlotanteHost.EscalarPixeles(aireExteriorLogico, dpi);
        int interior = ChromeFlotanteHost.EscalarPixeles(ChromeFlotanteHost.SeparacionInferiorLogica, dpi);

        Assert.AreEqual(
            new Padding(lados, exterior, lados, interior),
            host.Padding,
            $"{nombreHost}: aire lógico (10 lateral, {aireExteriorLogico} exterior, 6 interior) escalado a {dpi} DPI.");
        Assert.AreEqual(host.Superficie.Height + host.Padding.Vertical, host.Height,
            $"{nombreHost}: alto = superficie + aire vertical.");
    }

    private static void AssertarBandaIntacta(
        FinanciamientoTemaEscenario escenario,
        string nombre,
        DockStyle dock)
    {
        Control banda = escenario.Buscar(nombre);
        Assert.AreSame(escenario.Form, banda.Parent, $"{nombre}: conserva su contenedor (sin reparenteo).");
        Assert.IsNull(banda.Region, $"{nombre}: sin recorte redondeado (queda fuera del criterio flotante).");
        Assert.AreEqual(dock, banda.Dock, $"{nombre}: conserva su acople.");
    }

    private static void AssertarSinMasHosts(Control raiz, int hosts)
    {
        Assert.AreEqual(hosts, ContarHosts(raiz),
            $"El módulo gana exactamente {hosts} host(s) de primer nivel; nada más se reparenta.");
    }

    private static int ContarHosts(Control raiz)
        => (raiz is ChromeFlotanteHost ? 1 : 0)
           + raiz.Controls.Cast<Control>().Sum(ContarHosts);
}
