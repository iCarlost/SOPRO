using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.UI.Controls;

namespace SOPRO.Tests.WinForms.Indirectos;

/// <summary>
/// Tematización del diálogo de entrada de texto de Indirectos (issue #274):
/// <see cref="FormIndirectos.PedirTexto"/> ahora delega en
/// <see cref="DialogoPedirTexto"/>, que compone el cromo compartido del editor
/// (<c>SoproDialogTheme.AplicarCromoEditor</c>) con la paleta activa.
///
/// Se verifica el cromo por preset (tokens, botones Aceptar/Cancelar,
/// Accept/Cancel, accesibilidad) y la semántica del valor (texto recortado).
/// Los tests NO mutan la paleta activa sin restaurarla y no abren ShowDialog
/// (nada bloquea el hilo STA); PedirTexto conserva su firma privada y sus dos
/// usos ("Nombre del nuevo grupo:" / "Nombre del concepto:") no cambian.
/// </summary>
[STATestClass]
[DoNotParallelize]
public class FormIndirectosPedirTextoTemaTests
{
    private static readonly SoproTemaPreset[] Presets =
    {
        SoproTemaPreset.ClaroAzul,
        SoproTemaPreset.Grafito,
        SoproTemaPreset.ClaroVerde,
    };

    private SoproTemaPreset _presetAnterior;

    [TestInitialize]
    public void GuardarPresetPrevio()
        => _presetAnterior = SoproTheme.CurrentPalette.Preset;

    [TestCleanup]
    public void RestaurarPresetPrevio()
        => SoproTheme.InitializePalette(_presetAnterior);

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_ConCadaPreset_CromoDelEditorTematizado(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out var preset));
        SoproTheme.InitializePalette(preset);
        var paleta = SoproTheme.GetPalette(preset);

        using var dialog = new DialogoPedirTexto("Nombre del nuevo grupo:");

        // Marco del editor compartido: funcional igual que el InputBox
        // reemplazado y con escala por DPI.
        Assert.AreEqual(FormBorderStyle.FixedDialog, dialog.FormBorderStyle, $"{preset}: borde de diálogo");
        Assert.IsFalse(dialog.MaximizeBox, $"{preset}: sin maximizar");
        Assert.IsFalse(dialog.MinimizeBox, $"{preset}: sin minimizar");
        Assert.IsFalse(dialog.ShowInTaskbar, $"{preset}: fuera de la barra de tareas");
        Assert.AreEqual(FormStartPosition.CenterParent, dialog.StartPosition, $"{preset}: CenterParent");
        Assert.AreEqual(new Size(DialogoPedirTexto.AnchoCliente, DialogoPedirTexto.AltoCliente),
            dialog.ClientSize, $"{preset}: tamaño cliente funcional ~420 de ancho");
        Assert.AreEqual(paleta.CenterBg, dialog.BackColor, $"{preset}: fondo del cuerpo");
        Assert.AreEqual("SOPRO", dialog.Text, $"{preset}: título de ventana conservado");

        // Encabezado flotante con la banda HeaderDark.
        var host = Buscar(dialog, "encabezadoEditorHost");
        Assert.AreEqual(paleta.CenterBg, host.BackColor, $"{preset}: aire del host captura el fondo tematizado");
        var banda = (TableLayoutPanel)host.Controls[0];
        Assert.AreEqual(paleta.HeaderDark, banda.BackColor, $"{preset}: banda de encabezado");
        var titulo = banda.Controls.OfType<Label>().Single();
        Assert.AreEqual("SOPRO", titulo.Text, $"{preset}: título del encabezado");
        Assert.AreEqual(paleta.OnHeader, titulo.ForeColor, $"{preset}: título sobre HeaderDark");

        // Tarjeta del editor (dentro del cuerpo de relleno) con el campo.
        var cuerpo = dialog.Controls.OfType<Panel>().First(p => p.Dock == DockStyle.Fill);
        var tarjeta = cuerpo.Controls.OfType<Panel>().First(p => p.Dock == DockStyle.Fill);
        Assert.AreEqual(paleta.Surface, tarjeta.BackColor, $"{preset}: tarjeta en superficie");
        var rotulo = tarjeta.Controls.OfType<TableLayoutPanel>().Single()
            .Controls.OfType<Label>().Single();
        Assert.AreEqual("Nombre del nuevo grupo:", rotulo.Text, $"{preset}: prompt conservado");
        Assert.AreEqual(paleta.Muted, rotulo.ForeColor, $"{preset}: rótulo apagado pero legible");

        var campo = (TextBox)Buscar(dialog, "campoPedirTexto");
        Assert.AreEqual("Nombre del nuevo grupo:", campo.AccessibleName, $"{preset}: el campo expone el prompt");
        Assert.AreEqual(paleta.Ink, campo.ForeColor, $"{preset}: texto del campo");
        Assert.AreEqual(paleta.Surface, campo.BackColor, $"{preset}: fondo del campo");
        Assert.AreEqual(SoproTheme.Fonts.DialogBody, campo.Font, $"{preset}: tipografía de diálogo");

        // Pie con Aceptar (primario) a la derecha y Cancelar (secundario).
        var pie = dialog.Controls.OfType<Panel>().Single(p => p.Height == SoproDialogTheme.AltoPie);
        Assert.AreEqual(paleta.HeaderBg, pie.BackColor, $"{preset}: banda de pie");

        var aceptar = (SoproButton)Buscar(dialog, "btnAceptarPedirTexto");
        Assert.AreEqual("Aceptar", aceptar.Text, $"{preset}: texto del botón primario conservado");
        Assert.AreEqual(DialogResult.OK, aceptar.DialogResult, $"{preset}: DialogResult OK");
        Assert.AreEqual(paleta.RibbonActive, aceptar.BackColor, $"{preset}: primario en acento de marca");
        Assert.AreEqual(paleta.OnBrand, aceptar.ForeColor, $"{preset}: texto sobre primario");
        Assert.AreSame(aceptar, dialog.AcceptButton, $"{preset}: AcceptButton conservado");

        var cancelar = (SoproButton)Buscar(dialog, "btnCancelarPedirTexto");
        Assert.AreEqual("Cancelar", cancelar.Text, $"{preset}: texto del botón secundario conservado");
        Assert.AreEqual(DialogResult.Cancel, cancelar.DialogResult, $"{preset}: DialogResult Cancel");
        Assert.AreEqual(paleta.Surface, cancelar.BackColor, $"{preset}: secundario en superficie");
        Assert.AreEqual(paleta.Ink2, cancelar.ForeColor, $"{preset}: texto del secundario");
        Assert.AreSame(cancelar, dialog.CancelButton, $"{preset}: CancelButton (Esc) conservado");

        // Ambos alineados al pie a la derecha: primario en el extremo.
        Assert.IsTrue(cancelar.Left < aceptar.Left, $"{preset}: Cancelar a la izquierda de Aceptar");
        Assert.IsTrue(aceptar.Left + aceptar.Width <= pie.ClientSize.Width, $"{preset}: primario alineado a la derecha");
        Assert.IsTrue(aceptar.Top >= 0 && aceptar.Bottom <= pie.Height, $"{preset}: botón dentro del pie");

        Assert.IsFalse(string.IsNullOrEmpty(aceptar.AccessibleName), $"{preset}: primario accesible");
        Assert.IsFalse(string.IsNullOrEmpty(cancelar.AccessibleName), $"{preset}: secundario accesible");
    }

    [TestMethod]
    public void Dialogo_Valor_DevuelveElTextoRecortado()
    {
        using var dialog = new DialogoPedirTexto("Nombre del concepto:");
        dialog.Campo.Text = "  Materiales menores  ";
        Assert.AreEqual("Materiales menores", dialog.Valor,
            "El contrato del InputBox reemplazado devuelve el texto recortado.");
    }

    [TestMethod]
    public void PedirTexto_ConservaFirmaYDosUsos()
    {
        var metodo = typeof(FormIndirectos).GetMethod(
            "PedirTexto", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(metodo, "FormIndirectos.PedirTexto sigue existiendo.");
        Assert.HasCount(1, metodo!.GetParameters(), "La firma sigue siendo (string prompt).");

        // Los dos usos del módulo siguen en EdicionGrupos (fuente de verdad).
        var fuente = File.ReadAllText(RutaFuenteEdicionGrupos());
        StringAssert.Contains(fuente, "PedirTexto(\"Nombre del nuevo grupo:\")",
            "Alta de grupo sigue pidiendo el nombre por PedirTexto.");
        StringAssert.Contains(fuente, "PedirTexto(\"Nombre del concepto:\")",
            "Alta de concepto sigue pidiendo el nombre por PedirTexto.");
    }

    // =====================================================================
    // Legibilidad de los roles consumidos, por preset
    // =====================================================================

    [TestMethod]
    public void Tema_RolesDelDialogoLegiblesEnLosTresPresets()
    {
        foreach (var preset in Presets)
        {
            var p = SoproTheme.GetPalette(preset);

            AssertContraste(p.OnHeader, p.HeaderDark, 4.5, $"{preset}: título sobre header");
            AssertContraste(p.Muted, p.Surface, 4.5, $"{preset}: rótulo del prompt sobre tarjeta");
            AssertContraste(p.Ink, p.Surface, 4.5, $"{preset}: texto del campo sobre tarjeta");
            AssertContraste(p.Muted, p.HeaderBg, 4.5, $"{preset}: pie sobre banda");
            AssertContraste(p.OnBrand, p.RibbonActive, 4.5, $"{preset}: primario en reposo");
            AssertContraste(p.OnBrand, p.BrandHover, 4.5, $"{preset}: primario en hover");
            AssertContraste(p.OnBrand, p.RibbonDown, 4.5, $"{preset}: primario en presionado");
            AssertContraste(p.Ink2, p.Surface, 4.5, $"{preset}: secundario en reposo");
            AssertContraste(p.Ink2, p.HoverBg, 4.5, $"{preset}: secundario en hover");
        }
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    private static string RutaFuenteEdicionGrupos()
    {
        // El proyecto de pruebas corre desde su propia carpeta: la fuente de
        // WinForms se resuelve subiendo al repositorio.
        var directorio = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (directorio != null &&
               !File.Exists(Path.Combine(directorio.FullName, "SOPRO.sln")))
            directorio = directorio.Parent;

        Assert.IsNotNull(directorio, "No se encontró la raíz de la solución.");
        return Path.Combine(directorio.FullName,
            "SOPRO.WinForms", "Forms", "FormIndirectos.EdicionGrupos.cs");
    }

    private static Control Buscar(Form form, string nombre)
        => form.Controls.Find(nombre, true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    private static void AssertContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= minimo, $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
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
