using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Issue #255 — tema del selector de vínculos de la calculadora de costo
/// horario. Se compone el árbol REAL que usa <c>SeleccionarVinculo&lt;T&gt;</c>
/// (formulario, lista, banda vacía, pie y botones Cancelar/Vincular) y se
/// invoca DIRECTAMENTE la costura interna <c>AplicarTemaSelectorVinculo</c>,
/// sin mostrar el diálogo, sin clics y sin abrir ningún MessageBox.
///
/// Cobertura: los tres presets (Azul claro, Grafito claro, Verde claro) × lista
/// vacía y lista poblada con un elemento seleccionado. Se validan tokens y
/// contraste WCAG AA, el estilo plano de los botones y sus estados, la
/// idempotencia y que el tema no altere estructura/texto/geometría/fuente/
/// Visible/Enabled/items/DisplayMember/selección/DialogResult ni el parenting.
///
/// LÍMITES EXPLÍCITOS: el resaltado de selección de la <see cref="ListBox"/> lo
/// dibuja Windows y NO se afirma que quede tematizado; la lista se mantiene en
/// <see cref="DrawMode.Normal"/>. Tampoco se asertan los píxeles nativos de los
/// botones habilitados/deshabilitados.
///
/// La paleta es GLOBAL al proceso: la clase es [DoNotParallelize] y cada
/// escenario restaura el preset previo en su Dispose.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y compone controles WinForms reales.
public class FormCalculoCostoHorarioSelectorVinculoTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests del selector de vínculos construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void AplicarTema_VisteFormularioListaBandaVaciaYPie(string presetId, bool conElementos)
    {
        SoproTemaPreset preset = ResolverPreset(presetId);
        using var escenario = new FormCalculoCostoHorarioSelectorVinculoTemaEscenario(preset, conElementos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{(conElementos ? "poblada" : "vacia")}";

        escenario.AplicarTema();

        AssertarColor(paleta.CenterBg, escenario.Dialog.BackColor,
            $"{contexto}: fondo del diálogo");
        AssertarColor(paleta.Surface, escenario.Lista.BackColor,
            $"{contexto}: fondo de la lista");
        AssertarColor(paleta.Ink, escenario.Lista.ForeColor,
            $"{contexto}: tinta de la lista");
        AssertarContraste(escenario.Lista.ForeColor, escenario.Lista.BackColor, 4.5,
            $"{contexto}: texto de la lista sobre su superficie");

        // El resaltado de selección es nativo: no hay owner draw.
        Assert.AreEqual(DrawMode.Normal, escenario.Lista.DrawMode,
            $"{contexto}: la lista no usa owner draw; el resaltado de selección lo pinta el SO.");

        AssertarColor(paleta.SecondaryBg, escenario.Pie.BackColor,
            $"{contexto}: fondo del pie de acciones");

        AssertarColor(paleta.CenterBg, escenario.Vacio.BackColor,
            $"{contexto}: fondo de la banda vacía");
        AssertarColor(paleta.Muted, escenario.Vacio.ForeColor,
            $"{contexto}: rótulo de la banda vacía");
        AssertarContraste(escenario.Vacio.ForeColor, escenario.Vacio.BackColor, 4.5,
            $"{contexto}: banda vacía sobre el fondo del diálogo");

        AssertarColor(paleta.RibbonActive, escenario.Vincular.BackColor,
            $"{contexto}: relleno de Vincular");
        AssertarColor(paleta.OnBrand, escenario.Vincular.ForeColor,
            $"{contexto}: texto de Vincular");
        AssertarContraste(escenario.Vincular.ForeColor, escenario.Vincular.BackColor, 4.5,
            $"{contexto}: texto de Vincular sobre su relleno de marca");

        AssertarColor(paleta.Surface, escenario.Cancelar.BackColor,
            $"{contexto}: relleno de Cancelar");
        AssertarColor(paleta.Ink2, escenario.Cancelar.ForeColor,
            $"{contexto}: texto de Cancelar");
        AssertarContraste(escenario.Cancelar.ForeColor, escenario.Cancelar.BackColor, 4.5,
            $"{contexto}: texto de Cancelar sobre su superficie");

        Assert.IsFalse(escenario.Dialog.Visible,
            $"{contexto}: el diálogo nunca se muestra.");
        Assert.IsFalse(escenario.Dialog.IsDisposed,
            $"{contexto}: el diálogo queda vivo para el resto del test.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Botones_UsanEstiloPlanoConEstadosYConservanDialogResult(string presetId, bool conElementos)
    {
        SoproTemaPreset preset = ResolverPreset(presetId);
        using var escenario = new FormCalculoCostoHorarioSelectorVinculoTemaEscenario(preset, conElementos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{(conElementos ? "poblada" : "vacia")}";

        escenario.AplicarTema();

        foreach (Button boton in new[] { escenario.Cancelar, escenario.Vincular })
        {
            Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
                $"{contexto}: '{boton.Text}' debe ser plano.");
            Assert.IsFalse(boton.UseVisualStyleBackColor,
                $"{contexto}: '{boton.Text}' debe desactivar el fondo visual del sistema.");
        }

        // Vincular: acción primaria de marca, sin borde y con estados de marca.
        Assert.AreEqual(0, escenario.Vincular.FlatAppearance.BorderSize,
            $"{contexto}: Vincular no dibuja borde propio.");
        AssertarColor(paleta.BrandHover, escenario.Vincular.FlatAppearance.MouseOverBackColor,
            $"{contexto}: hover de Vincular");
        AssertarColor(paleta.RibbonDown, escenario.Vincular.FlatAppearance.MouseDownBackColor,
            $"{contexto}: presionado de Vincular");

        // Cancelar: secundario neutro con hairline y estados suaves.
        Assert.AreEqual(1, escenario.Cancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar conserva su hairline.");
        AssertarColor(paleta.SurfaceBorder, escenario.Cancelar.FlatAppearance.BorderColor,
            $"{contexto}: borde de Cancelar");
        AssertarColor(paleta.HoverBg, escenario.Cancelar.FlatAppearance.MouseOverBackColor,
            $"{contexto}: hover de Cancelar");
        AssertarColor(paleta.SelBg, escenario.Cancelar.FlatAppearance.MouseDownBackColor,
            $"{contexto}: presionado de Cancelar");

        // Contrato del diálogo: refs, DialogResult y formulario sin resultado.
        Assert.AreEqual(DialogResult.None, escenario.Dialog.DialogResult,
            $"{contexto}: el formulario no gana DialogResult.");
        Assert.AreSame(escenario.Vincular, escenario.Dialog.AcceptButton,
            $"{contexto}: AcceptButton sigue siendo Vincular.");
        Assert.AreSame(escenario.Cancelar, escenario.Dialog.CancelButton,
            $"{contexto}: CancelButton sigue siendo Cancelar.");
        Assert.AreEqual(DialogResult.OK, escenario.Vincular.DialogResult,
            $"{contexto}: Vincular devuelve OK.");
        Assert.AreEqual(DialogResult.Cancel, escenario.Cancelar.DialogResult,
            $"{contexto}: Cancelar devuelve Cancel.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Tema_EsIdempotenteYNoAlteraEstructuraNiAbreVentanas(string presetId, bool conElementos)
    {
        SoproTemaPreset preset = ResolverPreset(presetId);
        using var escenario = new FormCalculoCostoHorarioSelectorVinculoTemaEscenario(preset, conElementos);
        string contexto = $"{presetId}/{(conElementos ? "poblada" : "vacia")}";

        string estructuraAntes = escenario.CapturarEstructura();
        List<string> ventanasAntes = FormCalculoCostoHorarioSelectorVinculoTemaEscenario.CapturarVentanas();

        escenario.AplicarTema();
        string estructuraTrasPrimera = escenario.CapturarEstructura();
        string temaTrasPrimera = escenario.CapturarTema();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(estructuraAntes, estructuraTrasPrimera,
            $"{contexto}: aplicar el tema no cambia texto/geometría/fuente/Visible/Enabled/items/DisplayMember/selección/DialogResult/parenting.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: reaplicar el tema tampoco altera la estructura.");
        Assert.AreEqual(temaTrasPrimera, escenario.CapturarTema(),
            $"{contexto}: los tokens y estilos de botón son idempotentes.");

        CollectionAssert.AreEquivalent(ventanasAntes,
            FormCalculoCostoHorarioSelectorVinculoTemaEscenario.CapturarVentanas(),
            $"{contexto}: el tema no abre ni cierra ventanas.");

        Assert.IsFalse(escenario.Dialog.Visible,
            $"{contexto}: el diálogo sigue sin mostrarse.");
        Assert.IsFalse(escenario.Dialog.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void EstructuraYEstado_CoincidenConElSelectorInlineYNoCambian(string presetId, bool conElementos)
    {
        SoproTemaPreset preset = ResolverPreset(presetId);
        using var escenario = new FormCalculoCostoHorarioSelectorVinculoTemaEscenario(preset, conElementos);
        string contexto = $"{presetId}/{(conElementos ? "poblada" : "vacia")}";

        // Contrato estructural del selector inline.
        Assert.AreEqual(FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TituloDialogo,
            escenario.Dialog.Text, $"{contexto}: título del diálogo.");
        Assert.AreEqual(FormStartPosition.CenterParent, escenario.Dialog.StartPosition,
            $"{contexto}: el diálogo se centra en el padre.");
        Assert.AreEqual(520, escenario.Dialog.Width, $"{contexto}: ancho del diálogo.");
        Assert.AreEqual(390, escenario.Dialog.Height, $"{contexto}: alto del diálogo.");

        Assert.AreEqual(DockStyle.Fill, escenario.Lista.Dock,
            $"{contexto}: la lista ocupa el cuerpo.");
        Assert.AreEqual("Text", escenario.Lista.DisplayMember,
            $"{contexto}: DisplayMember de la lista.");
        Assert.AreEqual(DockStyle.Top, escenario.Vacio.Dock,
            $"{contexto}: la banda vacía va arriba.");
        Assert.AreEqual(ContentAlignment.MiddleLeft, escenario.Vacio.TextAlign,
            $"{contexto}: alineación de la banda vacía.");

        Assert.AreEqual(DockStyle.Bottom, escenario.Pie.Dock,
            $"{contexto}: el pie va abajo.");
        Assert.AreEqual(42, escenario.Pie.Height, $"{contexto}: alto del pie.");
        Assert.AreEqual(FlowDirection.RightToLeft, escenario.Pie.FlowDirection,
            $"{contexto}: el pie fluye de derecha a izquierda.");
        Assert.AreEqual(2, escenario.Pie.Controls.Count,
            $"{contexto}: el pie contiene Cancelar y Vincular.");
        Assert.AreSame(escenario.Cancelar, escenario.Pie.Controls[0],
            $"{contexto}: orden del pie (Cancelar).");
        Assert.AreSame(escenario.Vincular, escenario.Pie.Controls[1],
            $"{contexto}: orden del pie (Vincular).");

        Assert.AreEqual(90, escenario.Cancelar.Width, $"{contexto}: ancho de Cancelar.");
        Assert.AreEqual(90, escenario.Vincular.Width, $"{contexto}: ancho de Vincular.");
        Assert.AreEqual(FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TextoCancelar,
            escenario.Cancelar.Text, $"{contexto}: texto de Cancelar.");
        Assert.AreEqual(FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TextoVincular,
            escenario.Vincular.Text, $"{contexto}: texto de Vincular.");

        Assert.AreSame(escenario.Dialog, escenario.Lista.Parent,
            $"{contexto}: la lista está parentada al diálogo.");
        Assert.AreSame(escenario.Dialog, escenario.Vacio.Parent,
            $"{contexto}: la banda vacía está parentada al diálogo.");
        Assert.AreSame(escenario.Dialog, escenario.Pie.Parent,
            $"{contexto}: el pie está parentado al diálogo.");
        Assert.AreSame(escenario.Pie, escenario.Cancelar.Parent,
            $"{contexto}: Cancelar está parentado al pie.");
        Assert.AreSame(escenario.Pie, escenario.Vincular.Parent,
            $"{contexto}: Vincular está parentado al pie.");

        // Estado según lista vacía o poblada, antes y después del tema.
        VerificarEstadoLista(escenario, contexto);
        string estructuraAntes = escenario.CapturarEstructura();
        string temaAntes = escenario.CapturarTema();

        escenario.AplicarTema();

        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: el tema no altera items, selección ni habilitación.");
        Assert.AreNotEqual(temaAntes, escenario.CapturarTema(),
            $"{contexto}: el tema sí aplica tokens sobre el estado previo.");
        VerificarEstadoLista(escenario, contexto);

        Assert.AreEqual(FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TextoVincular,
            escenario.Vincular.Text,
            $"{contexto}: el tema no cambia el texto de Vincular.");

        if (conElementos)
        {
            Assert.IsTrue(escenario.Vincular.Enabled,
                $"{contexto}: con elementos, Vincular permanece habilitado.");
            Assert.AreEqual(string.Empty, escenario.Vacio.Text,
                $"{contexto}: con elementos, la banda vacía no muestra mensaje.");
        }
        else
        {
            Assert.IsFalse(escenario.Vincular.Enabled,
                $"{contexto}: sin elementos, Vincular permanece deshabilitado.");
            Assert.AreEqual(FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TextoVacio,
                escenario.Vacio.Text,
                $"{contexto}: sin elementos, la banda vacía conserva su mensaje.");
        }
    }

    // ═════════════════════════ Helpers ═════════════════════════

    private static void VerificarEstadoLista(
        FormCalculoCostoHorarioSelectorVinculoTemaEscenario escenario,
        string contexto)
    {
        if (escenario.ConElementos)
        {
            Assert.AreEqual(
                FormCalculoCostoHorarioSelectorVinculoTemaEscenario.TextosPoblados.Count,
                escenario.Lista.Items.Count,
                $"{contexto}: la lista poblada conserva todos sus items.");
            Assert.AreEqual(1, escenario.Lista.SelectedIndex,
                $"{contexto}: la selección inicial se conserva.");
            Assert.IsTrue(
                ReferenceEquals(escenario.Lista.SelectedItem, escenario.Filas[1]),
                $"{contexto}: el item seleccionado es la MISMA instancia.");
        }
        else
        {
            Assert.AreEqual(0, escenario.Lista.Items.Count,
                $"{contexto}: la lista vacía no gana items.");
            Assert.AreEqual(-1, escenario.Lista.SelectedIndex,
                $"{contexto}: la lista vacía no gana selección.");
            Assert.IsNull(escenario.Lista.SelectedItem,
                $"{contexto}: la lista vacía no tiene item seleccionado.");
        }
    }

    private static SoproTemaPreset ResolverPreset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return preset;
    }

    private static void AssertarColor(Color esperado, Color real, string contexto)
        => Assert.AreEqual(esperado.ToArgb(), real.ToArgb(),
            $"{contexto} (esperado {FormCalculoCostoHorarioSelectorVinculoTemaEscenario.Argb(esperado)}, " +
            $"real {FormCalculoCostoHorarioSelectorVinculoTemaEscenario.Argb(real)}).");

    private static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
        => FormCalculoCostoHorarioSelectorVinculoTemaEscenario.AssertarContraste(frente, fondo, minimo, contexto);
}
