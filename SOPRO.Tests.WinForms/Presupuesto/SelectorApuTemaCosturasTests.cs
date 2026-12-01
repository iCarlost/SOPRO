using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #243 — costuras obligatorias del tema del selector APU. El producto
/// debe exponer una operación de tema sin parámetros en el host embebido
/// (<see cref="SelectorApuEmbebidoControl"/>) y en el formulario compartido
/// (<see cref="FormSeleccionarAPU"/>). Si alguna falta, estos tests FALLAN: no
/// se simula el tema ni se marca Inconclusive.
///
/// También cubre el caso del host recién construido (sin formulario interno):
/// aplicar el tema debe vestir la barra sin lanzar ni exigir composición.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye controles reales.
public class SelectorApuTemaCosturasTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del selector APU construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    public void Costuras_Obligatorias_ExistenEnHostYFormularioCompartido()
    {
        SelectorApuTemaEscenario.RequerirCosturas();

        MethodInfo host = SelectorApuTemaEscenario.MetodoTemaHost!;
        MethodInfo formulario = SelectorApuTemaEscenario.MetodoTemaFormulario!;

        Assert.AreEqual(typeof(void), host.ReturnType,
            "La costura del host debe devolver void.");
        Assert.AreEqual(typeof(void), formulario.ReturnType,
            "La costura del formulario debe devolver void.");
        Assert.AreEqual(0, host.GetParameters().Length,
            "La costura del host no debe exigir parámetros.");
        Assert.AreEqual(0, formulario.GetParameters().Length,
            "La costura del formulario no debe exigir parámetros.");
        Assert.IsFalse(host.IsStatic,
            "La costura del host debe aplicarse sobre la instancia real.");
        Assert.IsFalse(formulario.IsStatic,
            "La costura del formulario debe aplicarse sobre la instancia real.");
        Assert.IsTrue(host.Name.StartsWith("AplicarTema", StringComparison.Ordinal),
            $"Nombre inesperado de la costura del host: {host.Name}.");
        Assert.IsTrue(formulario.Name.StartsWith("AplicarTema", StringComparison.Ordinal),
            $"Nombre inesperado de la costura del formulario: {formulario.Name}.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void HostSinFormularioInterno_AplicarTemaNoLanzaYVisteLaBarra(string presetId)
    {
        SelectorApuTemaEscenario.RequerirCosturas();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        SoproTemaPreset previo = SoproTheme.CurrentPalette.Preset;
        try
        {
            SoproTheme.InitializePalette(preset);
            using var selector = new SelectorApuEmbebidoControl();

            var toolbar = (Panel)typeof(SelectorApuEmbebidoControl)
                .GetField("pnlToolbar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(selector)!;
            var host = (Panel)typeof(SelectorApuEmbebidoControl)
                .GetField("pnlHost", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(selector)!;
            var titulo = (ToolStripLabel)typeof(SelectorApuEmbebidoControl)
                .GetField("lblTitulo", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(selector)!;
            var strip = selector.StripAcciones;
            var asignar = (ToolStripItem)typeof(SelectorApuEmbebidoControl)
                .GetField("btnAsignar", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(selector)!;

            Assert.AreEqual(0, host.Controls.Count,
                $"{preset}: el host recién construido no tiene formulario interno.");

            // Aplicar el tema sin composición no debe lanzar.
            SelectorApuTemaEscenario.InvocarTemaPublico(selector);

            SelectorApuTemaEscenario.AssertColor(paleta.SecondaryBg, toolbar.BackColor,
                $"{preset}: banda de la toolbar del host sin formulario interno");
            SelectorApuTemaEscenario.AssertColor(paleta.SecondaryBg, strip.BackColor,
                $"{preset}: ToolStrip de acciones sin formulario interno");
            foreach (ToolStripItem item in strip.Items)
            {
                SelectorApuTemaEscenario.AssertColor(paleta.SecondaryBg, item.BackColor,
                    $"{preset}: fondo del ítem '{item.Name}' sin formulario interno");
            }

            SelectorApuTemaEscenario.AssertColor(paleta.Brand, titulo.ForeColor,
                $"{preset}: título 'Selector APU'");
            SelectorApuTemaEscenario.AssertColor(paleta.Brand, selector.BtnNuevaMatrizItem.ForeColor,
                $"{preset}: comando primario Nueva Matriz");
            SelectorApuTemaEscenario.AssertColor(paleta.Ink2, selector.BtnEditarItem.ForeColor,
                $"{preset}: comando Editar");
            SelectorApuTemaEscenario.AssertColor(paleta.Ink2, asignar.ForeColor,
                $"{preset}: comando Asignar");
            SelectorApuTemaEscenario.AssertColor(paleta.Muted, selector.BtnVolverItem.ForeColor,
                $"{preset}: salida Volver");

            SelectorApuTemaEscenario.AssertContraste(titulo.ForeColor, toolbar.BackColor, 4.5,
                $"{preset}: título sobre la banda del selector");
            SelectorApuTemaEscenario.AssertContraste(selector.BtnNuevaMatrizItem.ForeColor, toolbar.BackColor, 4.5,
                $"{preset}: Nueva Matriz sobre la banda del selector");
            SelectorApuTemaEscenario.AssertContraste(selector.BtnEditarItem.ForeColor, toolbar.BackColor, 4.5,
                $"{preset}: Editar sobre la banda del selector");
            SelectorApuTemaEscenario.AssertContraste(selector.BtnVolverItem.ForeColor, toolbar.BackColor, 4.5,
                $"{preset}: Volver sobre la banda del selector");

            // No aparecen controles por tematizar y los comandos conservan sus
            // invariantes de barra (sin overflow, Editar bloqueado sin selección).
            Assert.AreEqual(0, host.Controls.Count,
                $"{preset}: el tema no debe crear el formulario interno.");
            Assert.AreEqual(0, selector.Controls.OfType<FormSeleccionarAPU>().Count(),
                $"{preset}: el host no debe hospedar formularios sin composición.");
            Assert.AreEqual(ToolStripItemOverflow.Never, selector.BtnNuevaMatrizItem.Overflow,
                $"{preset}: Nueva Matriz no debe colapsar al overflow.");
            Assert.AreEqual(ToolStripItemOverflow.Never, selector.BtnEditarItem.Overflow,
                $"{preset}: Editar no debe colapsar al overflow.");
            Assert.AreEqual(ToolStripItemOverflow.Never, selector.BtnVolverItem.Overflow,
                $"{preset}: Volver no debe colapsar al overflow.");
            Assert.IsFalse(selector.BtnEditarItem.Enabled,
                $"{preset}: Editar sigue bloqueado sin selección.");

            // Idempotencia mínima sobre el host vacío.
            string contrato = ContratoMinimo(selector, toolbar, strip, titulo, asignar);
            SelectorApuTemaEscenario.InvocarTemaPublico(selector);
            Assert.AreEqual(contrato, ContratoMinimo(selector, toolbar, strip, titulo, asignar),
                $"{preset}: reaplicar el tema sobre el host vacío no debe cambiar el contrato.");
        }
        finally
        {
            SoproTheme.InitializePalette(previo);
        }
    }

    private static string ContratoMinimo(
        SelectorApuEmbebidoControl selector,
        Panel toolbar,
        ToolStrip strip,
        ToolStripLabel titulo,
        ToolStripItem asignar)
        => string.Join("|",
            SelectorApuTemaEscenario.Argb(toolbar.BackColor),
            SelectorApuTemaEscenario.Argb(strip.BackColor),
            SelectorApuTemaEscenario.Argb(titulo.ForeColor),
            SelectorApuTemaEscenario.Argb(selector.BtnNuevaMatrizItem.ForeColor),
            SelectorApuTemaEscenario.Argb(selector.BtnEditarItem.ForeColor),
            SelectorApuTemaEscenario.Argb(selector.BtnVolverItem.ForeColor),
            SelectorApuTemaEscenario.Argb(asignar.ForeColor),
            SelectorApuTemaEscenario.Argb(asignar.BackColor),
            selector.StripAcciones.Items.Count.ToString(),
            selector.StripAcciones.Padding.ToString(),
            selector.StripAcciones.CanOverflow.ToString());
}
