using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.UI.Controls;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Tematización del diálogo de inconsistencias de <see cref="FormPresupuesto"/>
/// (issue #274): la fábrica interna <c>CrearDialogoInconsistencias</c> compone
/// el cromo compartido de diálogos SOPRO con la paleta activa y conserva el
/// comportamiento histórico (textos, truncado de línea, doble clic al concepto,
/// botón "Corregir"/"Aceptar", AcceptButton, modalidad y tamaño funcional).
///
/// Los tests NO mutan la paleta activa sin restaurarla (patrón #205/#271) y
/// usan la fábrica directamente: nada bloquea el hilo STA con ShowDialog.
/// El seam <c>InterceptorDialogoInconsistencias</c> no se toca aquí.
/// </summary>
[STATestClass]
[DoNotParallelize]
public class FormPresupuestoDialogoInconsistenciasTemaTests
{
    private const string MensajeBloqueante = "Se detectaron inconsistencias en el presupuesto. Corrija antes de continuar.";
    private const string MensajeAviso = "Se detectaron inconsistencias en el presupuesto.";
    private const string Hint = "Doble clic en una línea para ir al concepto.";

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
    public void Dialogo_ConCadaPreset_CromoCompartidoTematizado(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out var preset));
        SoproTheme.InitializePalette(preset);
        var paleta = SoproTheme.GetPalette(preset);

        using var dialog = FormPresupuesto.CrearDialogoInconsistencias(
            CrearIssues(3), "Validación de presupuesto", bloquear: true, IrANada);

        // Marco del diálogo compartido (AplicarCromoDialogo): funcional igual
        // que el histórico y con escala por DPI.
        Assert.AreEqual(FormBorderStyle.FixedDialog, dialog.FormBorderStyle, $"{preset}: borde de diálogo");
        Assert.IsFalse(dialog.MaximizeBox, $"{preset}: sin maximizar");
        Assert.IsFalse(dialog.MinimizeBox, $"{preset}: sin minimizar");
        Assert.IsFalse(dialog.ShowInTaskbar, $"{preset}: fuera de la barra de tareas");
        Assert.AreEqual(FormStartPosition.CenterParent, dialog.StartPosition, $"{preset}: CenterParent");
        Assert.AreEqual(FormPresupuesto.TamanoClienteInconsistencias, dialog.ClientSize, $"{preset}: tamaño cliente funcional 760×480");
        Assert.AreEqual(paleta.CenterBg, dialog.BackColor, $"{preset}: fondo del cuerpo");

        // Encabezado flotante: banda HeaderDark con título y mensaje.
        var host = Buscar(dialog, "encabezadoInconsistenciasHost");
        Assert.AreEqual(paleta.CenterBg, host.BackColor, $"{preset}: aire del host captura el fondo tematizado");
        var banda = (TableLayoutPanel)host.Controls[0];
        Assert.AreEqual(paleta.HeaderDark, banda.BackColor, $"{preset}: banda de encabezado");
        var rotulos = banda.Controls.OfType<Label>().ToList();
        Assert.HasCount(2, rotulos, $"{preset}: título y mensaje en el encabezado");
        var titulo = rotulos.Single(r => r.Font == SoproTheme.Fonts.DialogTitle);
        Assert.AreEqual("Validación de presupuesto", titulo.Text, $"{preset}: título conservado");
        Assert.AreEqual(paleta.OnHeader, titulo.ForeColor, $"{preset}: título sobre HeaderDark");
        var mensaje = rotulos.Single(r => r.Font == SoproTheme.Fonts.Subtitle);
        Assert.AreEqual(MensajeBloqueante, mensaje.Text, $"{preset}: mensaje conservado");
        Assert.AreEqual(paleta.SubtitleText, mensaje.ForeColor, $"{preset}: mensaje sobre HeaderDark");

        // Tarjeta y lista de inconsistencias con tokens de la paleta activa.
        var tarjeta = Buscar(dialog, "tarjetaInconsistencias");
        Assert.AreEqual(paleta.Surface, tarjeta.BackColor, $"{preset}: tarjeta en superficie");
        var lista = (ListBox)Buscar(dialog, "listInconsistencias");
        Assert.AreEqual(3, lista.Items.Count, $"{preset}: las inconsistencias llegan completas");
        Assert.AreEqual(paleta.Surface, lista.BackColor, $"{preset}: fondo de la lista");
        Assert.AreEqual(paleta.Ink, lista.ForeColor, $"{preset}: texto de la lista");
        Assert.AreEqual(SoproTheme.Fonts.DialogBody, lista.Font, $"{preset}: tipografía de diálogo");
        Assert.IsFalse(string.IsNullOrEmpty(lista.AccessibleName), $"{preset}: lista accesible");
        Assert.AreEqual(Hint, lista.AccessibleDescription, $"{preset}: la lista describe la interacción");

        var hint = Buscar(dialog, "lblHintInconsistencias");
        Assert.AreEqual(Hint, hint.Text, $"{preset}: hint conservado");
        Assert.AreEqual(paleta.Muted, hint.ForeColor, $"{preset}: hint apagado pero legible");

        // Pie con la acción primaria de la paleta activa.
        var pie = Buscar(dialog, "pieInconsistencias");
        Assert.AreEqual(paleta.HeaderBg, pie.BackColor, $"{preset}: banda de pie");
        var boton = pie.Controls.OfType<SoproButton>().Single();
        Assert.AreEqual("Corregir", boton.Text, $"{preset}: botón bloqueante conservado");
        Assert.AreEqual(DialogResult.OK, boton.DialogResult, $"{preset}: DialogResult OK");
        Assert.AreEqual(paleta.RibbonActive, boton.BackColor, $"{preset}: primario en acento de marca");
        Assert.AreEqual(paleta.OnBrand, boton.ForeColor, $"{preset}: texto sobre primario");
        Assert.AreSame(boton, dialog.AcceptButton, $"{preset}: AcceptButton conservado");
        Assert.IsTrue(boton.Left + boton.Width <= pie.ClientSize.Width, $"{preset}: botón alineado a la derecha del pie");
    }

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_AvisoNoBloqueante_ConservaTextoYBotonAceptar(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out var preset));
        SoproTheme.InitializePalette(preset);

        using var dialog = FormPresupuesto.CrearDialogoInconsistencias(
            CrearIssues(1), "Advertencia de presupuesto", bloquear: false, IrANada);

        var rotulos = Buscar(dialog, "encabezadoInconsistenciasHost").Controls[0]
            .Controls.OfType<Label>().ToList();
        Assert.AreEqual(MensajeAviso, rotulos.Single(r => r.Font == SoproTheme.Fonts.Subtitle).Text,
            $"{preset}: el aviso de apertura no exige corregir");

        var boton = Buscar(dialog, "pieInconsistencias").Controls.OfType<SoproButton>().Single();
        Assert.AreEqual("Aceptar", boton.Text, $"{preset}: botón no bloqueante conservado");
    }

    [TestMethod]
    public void Dialogo_DobleCliqueEnLinea_NavegaAlConceptoYCierraConOk()
    {
        var issues = CrearIssues(2);
        var navegadas = new List<PresupuestoValidationService.ValidationIssue>();

        using var dialog = FormPresupuesto.CrearDialogoInconsistencias(
            issues, "Validación de presupuesto", bloquear: true, navegadas.Add);

        var lista = (ListBox)Buscar(dialog, "listInconsistencias");
        lista.SelectedIndex = 1;

        // Doble clic simulado: el comportamiento queda registrado en el
        // manejador DoubleClick real del control.
        typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(lista, new object[] { EventArgs.Empty });

        Assert.HasCount(1, navegadas, "El doble clic navega una sola vez.");
        Assert.AreSame(issues[1], navegadas[0], "Navega a la inconsistencia seleccionada.");
        Assert.AreEqual(DialogResult.OK, dialog.DialogResult, "El diálogo cierra con OK al navegar.");
    }

    [TestMethod]
    public void Dialogo_DobleCliqueFueraDeUnaLinea_NoNavegaNiCierra()
    {
        var issues = CrearIssues(1);
        var navegadas = new List<PresupuestoValidationService.ValidationIssue>();

        using var dialog = FormPresupuesto.CrearDialogoInconsistencias(
            issues, "Validación de presupuesto", bloquear: true, navegadas.Add);

        var lista = (ListBox)Buscar(dialog, "listInconsistencias");
        lista.SelectedIndex = -1;

        typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(lista, new object[] { EventArgs.Empty });

        Assert.HasCount(0, navegadas, "Sin línea seleccionada no hay navegación.");
        Assert.AreEqual(DialogResult.None, dialog.DialogResult, "El diálogo no cierra sin selección.");
    }

    [TestMethod]
    public void Dialogo_FabricaNoTocaElSeamNiLaValidacion()
    {
        // La tematización no altera el contrato: el seam de producción y el
        // método de validación siguen siendo los puntos de entrada.
        Assert.IsNotNull(typeof(FormPresupuesto).GetProperty(
                "InterceptorDialogoInconsistencias",
                BindingFlags.Static | BindingFlags.NonPublic),
            "El seam del diálogo sigue existiendo.");
        Assert.IsNotNull(typeof(FormPresupuesto).GetMethod(
                "ValidarPresupuestoAntesDeContinuar",
                BindingFlags.Instance | BindingFlags.NonPublic),
            "El contrato de validación sigue existiendo.");
        Assert.IsNotNull(typeof(FormPresupuesto).GetMethod(
                "IrAConceptoConInconsistencia",
                BindingFlags.Instance | BindingFlags.NonPublic),
            "La navegación al concepto sigue existiendo.");
    }

    // =====================================================================
    // Área útil de la lista (ajuste por revisión visual del issue #274)
    // =====================================================================

    [TestMethod]
    public void Dialogo_AreaUtilDeLista_MuestraDelOrdenDeUnaDocenaDeFilas()
    {
        // La revisión visual (#274) mostró ~4 filas con el alto histórico
        // (300): el cromo consume ~213px lógicos (header flotante, pie, aire
        // del cuerpo y hint). Con 480 la lista rinde ~267px ≈ 10-11 filas
        // (más del doble del área histórica).
        using var dialog = FormPresupuesto.CrearDialogoInconsistencias(
            CrearIssues(20), "Validación de presupuesto", bloquear: true, IrANada);
        dialog.Show();
        System.Windows.Forms.Application.DoEvents();
        try
        {
            var lista = (ListBox)Buscar(dialog, "listInconsistencias");

            Assert.IsTrue(lista.Height >= 260,
                $"Área útil de lista: {lista.Height}px con cliente {dialog.ClientSize.Height}.");
            Assert.IsTrue(lista.Height >= 10 * lista.ItemHeight,
                $"Filas visibles: {lista.Height / Math.Max(1, lista.ItemHeight)} con item de {lista.ItemHeight}px.");
            Assert.AreEqual(20, lista.Items.Count, "Las inconsistencias completas siguen cargadas.");
        }
        finally
        {
            dialog.Close();
        }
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
            AssertContraste(p.SubtitleText, p.HeaderDark, 4.5, $"{preset}: mensaje sobre header");
            AssertContraste(p.Ink, p.Surface, 4.5, $"{preset}: lista sobre superficie");
            AssertContraste(p.Muted, p.Surface, 4.5, $"{preset}: hint sobre superficie");
            AssertContraste(p.Muted, p.HeaderBg, 4.5, $"{preset}: pie sobre banda");
            AssertContraste(p.OnBrand, p.RibbonActive, 4.5, $"{preset}: primario en reposo");
            AssertContraste(p.OnBrand, p.BrandHover, 4.5, $"{preset}: primario en hover");
            AssertContraste(p.OnBrand, p.RibbonDown, 4.5, $"{preset}: primario en presionado");
        }
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    private static void IrANada(PresupuestoValidationService.ValidationIssue issue)
    {
        // Espía nulo: la fábrica no exige un formulario vivo para navegar.
    }

    private static List<PresupuestoValidationService.ValidationIssue> CrearIssues(int cantidad)
    {
        var issues = new List<PresupuestoValidationService.ValidationIssue>();
        for (int i = 1; i <= cantidad; i++)
        {
            issues.Add(new PresupuestoValidationService.ValidationIssue
            {
                ConceptoId = i,
                Tipo = "Cantidad",
                ClaveConcepto = $"1.{i}",
                DescripcionConcepto = $"Concepto de prueba {i}",
                Mensaje = "Cantidad en cero.",
            });
        }
        return issues;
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
