using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.ExternalProjects;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #261 — tema de <see cref="SOPRO.WinForms.Forms.FormPreviewImportacionInsumos"/>
/// en los tres presets y con preview limpio (/sin conflictos/) y con conflictos.
/// El formulario se construye con su constructor real, sin mostrar, sin pulsar
/// botones, sin importar ni persistir nada.
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente y
/// no altera contenido, orden, geometría, textos, visibilidad, habilitación,
/// selección nativa de las listas, <c>SelectedPolicy</c>, <c>AcceptButton</c>/
/// <c>CancelButton</c> ni <c>DialogResult</c>.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormPreviewImportacionInsumosTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FormPreviewImportacionInsumos construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Constructor_AplicaTemaYConservaContenidoYNativas(string presetId, bool conConflictos)
    {
        FormPreviewImportacionInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionInsumosTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: constructor";

        AssertarSuperficiesYListas(escenario, paleta, contexto);
        AssertarContenido(escenario, contexto);
        PreviewImportacionTemaSoporte.AssertarContratoBotones(escenario.BtnPrincipal, escenario.BtnCancelar, escenario.BtnReemplazar, paleta, contexto);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el formulario no se muestra.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el formulario no se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el formulario queda vivo.");
        Assert.IsFalse(
            FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas()
                .Any(ventana => ventana.StartsWith(
                    escenario.Form.GetType().FullName!, StringComparison.Ordinal)),
            $"{contexto}: construir/tematizar no registra el formulario en Application.OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Listas_ConservanItemsSeleccionYNativosTrasInvocarAplicarTema(string presetId, bool conConflictos)
    {
        FormPreviewImportacionInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionInsumosTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: listas";

        ListBox items = escenario.ListaItems;
        ListBox conflictos = escenario.ListaConflictos;

        items.SelectedIndex = 2;
        conflictos.SelectedIndex = conConflictos ? 1 : 0;

        string itemsAntes = string.Join("|", items.Items.Cast<object>());
        string conflictosAntes = string.Join("|", conflictos.Items.Cast<object>());
        string seleccionItemsAntes = $"{items.SelectedIndex}:{items.SelectedItem}";
        string seleccionConflictosAntes = $"{conflictos.SelectedIndex}:{conflictos.SelectedItem}";

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(itemsAntes, string.Join("|", items.Items.Cast<object>()),
            $"{contexto}: el tema no altera los elementos seleccionados.");
        Assert.AreEqual(conflictosAntes, string.Join("|", conflictos.Items.Cast<object>()),
            $"{contexto}: el tema no altera las líneas de conflicto.");
        Assert.AreEqual(seleccionItemsAntes, $"{items.SelectedIndex}:{items.SelectedItem}",
            $"{contexto}: el tema conserva la selección de la lista de elementos.");
        Assert.AreEqual(seleccionConflictosAntes, $"{conflictos.SelectedIndex}:{conflictos.SelectedItem}",
            $"{contexto}: el tema conserva la selección de la lista de conflictos.");

        foreach (ListBox lista in new[] { items, conflictos })
        {
            Assert.AreEqual(DrawMode.Normal, lista.DrawMode,
                $"{contexto}: '{lista.Parent?.Text}' conserva el dibujado nativo (sin owner-draw).");
            Assert.AreEqual(SelectionMode.One, lista.SelectionMode,
                $"{contexto}: '{lista.Parent?.Text}' conserva selección simple.");
            Assert.IsTrue(lista.HorizontalScrollbar,
                $"{contexto}: '{lista.Parent?.Text}' conserva su scroll horizontal.");
            Assert.AreEqual(paleta.Surface.ToArgb(), lista.BackColor.ToArgb(),
                $"{contexto}: '{lista.Parent?.Text}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), lista.ForeColor.ToArgb(),
                $"{contexto}: '{lista.Parent?.Text}' usa Ink.");
            PreviewImportacionTemaSoporte.AssertarContraste(
                lista.ForeColor, lista.BackColor, 4.5,
                $"{contexto}: texto de '{lista.Parent?.Text}'");
        }
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void AplicarTema_EsIdempotenteYNoAlteraEstructuraNiDisparaClics(string presetId, bool conConflictos)
    {
        FormPreviewImportacionInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionInsumosTemaEscenario(preset, conConflictos);
        string contexto = $"{presetId}/conflictos={conConflictos}: reaplicar";

        string visualAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        List<string> ventanasAntes = FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas();

        int clics = 0;
        foreach (Button boton in escenario.Botones)
            boton.Click += (_, __) => clics++;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(visualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes, textos y presentación de botones quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: contenido, orden, bounds, visibilidad, habilitación, valores y selección quedan idénticos.");
        CollectionAssert.AreEqual(ventanasAntes,
            FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");
        Assert.AreEqual(0, clics,
            $"{contexto}: el tema no dispara clics ni importaciones.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el formulario.");
        Assert.IsNull(escenario.Form.SelectedPolicy,
            $"{contexto}: reaplicar el tema no elige una política.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: reaplicar el tema no cierra el formulario con un resultado.");
        Assert.IsNull(escenario.Form.AcceptButton,
            $"{contexto}: Insumos mantiene AcceptButton nulo.");
        Assert.IsNull(escenario.Form.CancelButton,
            $"{contexto}: Insumos mantiene CancelButton nulo.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Botones_ConservanDialogResultYContrasteTematico(string presetId, bool conConflictos)
    {
        FormPreviewImportacionInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionInsumosTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: botones";

        PreviewImportacionTemaSoporte.AssertarContratoBotones(escenario.BtnPrincipal, escenario.BtnCancelar, escenario.BtnReemplazar, paleta, contexto);
        Assert.AreEqual(conConflictos, PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.BtnReemplazar),
            $"{contexto}: Reemplazar sólo se declara visible con conflictos.");
        Assert.IsTrue(escenario.Botones.All(boton => boton.Enabled),
            $"{contexto}: los botones quedan habilitados.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoAbreVentanasYRestauraLaPaletaGlobal(string presetId)
    {
        FormPreviewImportacionInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        List<string> ventanasAntes = FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas();
        string contexto = $"{presetId}: aislamiento";

        var escenario = new FormPreviewImportacionInsumosTemaEscenario(preset, conConflictos: true);
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.IsFalse(escenario.Form.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas.");

            escenario.AplicarTemaDosVeces();

            CollectionAssert.AreEquivalent(ventanasAntes,
                FormPreviewImportacionInsumosTemaEscenario.CapturarVentanas(),
                $"{contexto}: tematizar no abre ventanas.");
            Assert.IsFalse(escenario.Form.IsDisposed,
                $"{contexto}: tematizar no cierra el formulario.");
            Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
                $"{contexto}: tematizar no cierra el formulario con un resultado.");
        }
        finally
        {
            escenario.Dispose();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            $"{contexto}: el escenario restaura la paleta global previa.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarSuperficiesYListas(
        FormPreviewImportacionInsumosTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del formulario es CenterBg.");

        foreach (GroupBox grupo in new[] { escenario.GrupoItems, escenario.GrupoConflictos })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), grupo.BackColor.ToArgb(),
                $"{contexto}: el grupo '{grupo.Text}' usa Surface.");
            Assert.IsTrue(PreviewImportacionTemaSoporte.EsTokenDeTexto(grupo.ForeColor, paleta),
                $"{contexto}: el rótulo de '{grupo.Text}' usa un token de texto del tema; " +
                $"actual={PreviewImportacionTemaSoporte.Argb(grupo.ForeColor)}.");
            PreviewImportacionTemaSoporte.AssertarContraste(
                grupo.ForeColor, grupo.BackColor, 4.5,
                $"{contexto}: rótulo del grupo '{grupo.Text}'");
        }

        Label resumen = escenario.Resumen;
        Assert.IsTrue(PreviewImportacionTemaSoporte.EsTokenDeTexto(resumen.ForeColor, paleta),
            $"{contexto}: el resumen usa un token de texto del tema; " +
            $"actual={PreviewImportacionTemaSoporte.Argb(resumen.ForeColor)}.");
        PreviewImportacionTemaSoporte.AssertarContraste(
            resumen.ForeColor, PreviewImportacionTemaSoporte.FondoEfectivo(resumen), 4.5,
            $"{contexto}: resumen sobre el cuerpo");

        foreach (ListBox lista in new[] { escenario.ListaItems, escenario.ListaConflictos })
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), lista.BackColor.ToArgb(),
                $"{contexto}: la lista de '{lista.Parent?.Text}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), lista.ForeColor.ToArgb(),
                $"{contexto}: la lista de '{lista.Parent?.Text}' usa Ink.");
            Assert.AreEqual(DrawMode.Normal, lista.DrawMode,
                $"{contexto}: la lista de '{lista.Parent?.Text}' conserva el dibujado nativo.");
            PreviewImportacionTemaSoporte.AssertarContraste(
                lista.ForeColor, lista.BackColor, 4.5,
                $"{contexto}: texto de la lista de '{lista.Parent?.Text}'");
        }
    }

    private static void AssertarContenido(
        FormPreviewImportacionInsumosTemaEscenario escenario,
        string contexto)
    {
        ExternalInsumoImportPreview preview = escenario.Preview;

        Assert.AreEqual("Preview de importación de insumos", escenario.Form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(FormStartPosition.CenterParent, escenario.Form.StartPosition,
            $"{contexto}: conserva su posición relativa al padre.");

        string resumenEsperado =
            $"Proyecto origen: {preview.SourceProjectName}\n" +
            $"Elementos seleccionados: {preview.SelectedItems}\n" +
            $"Matrices auxiliares dependientes: {preview.MatrixDependencies}\n" +
            $"Conflictos totales: {preview.TotalConflicts}";
        Assert.AreEqual(resumenEsperado, escenario.Resumen.Text,
            $"{contexto}: el resumen refleja el preview y no cambia con el tema.");

        CollectionAssert.AreEqual(preview.Items, escenario.ListaItems.Items.Cast<object>().ToList(),
            $"{contexto}: los elementos del preview están completos y en orden.");

        if (preview.ConflictLines.Count == 0)
        {
            CollectionAssert.AreEqual(
                new[] { "Sin conflictos detectados." },
                escenario.ListaConflictos.Items.Cast<object>().ToList(),
                $"{contexto}: sin conflictos se muestra el texto neutro.");
        }
        else
        {
            CollectionAssert.AreEqual(preview.ConflictLines, escenario.ListaConflictos.Items.Cast<object>().ToList(),
                $"{contexto}: las líneas de conflicto están completas y en orden.");
        }

        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(
            preview.TotalConflicts == 0 ? "Importar" : "Mantener ambas (TEMP)",
            escenario.BtnPrincipal.Text,
            $"{contexto}: la acción principal refleja si hay conflictos.");
        Assert.AreEqual("Reemplazar existentes", escenario.BtnReemplazar.Text,
            $"{contexto}: Reemplazar conserva su texto.");
        Assert.AreEqual(preview.TotalConflicts == 0, !PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.BtnReemplazar),
            $"{contexto}: Reemplazar sólo se declara visible cuando hay conflictos.");
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }
}
