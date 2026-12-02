using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Issue #247 — tema de <see cref="FormConsolidarInsumos"/> en ClaroAzul,
/// Grafito claro y ClaroVerde sobre el diálogo real, con items en memoria y una
/// fábrica de previsualización falsa que cuenta invocaciones (sin SQLite, sin
/// archivos y sin ShowDialog).
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente
/// y no altera layout, tamaños, coordenadas, fuentes, textos, enlace/Items/
/// SelectedIndex, insumo base, fábrica/conteo de previsualización, DialogResult,
/// AcceptButton/CancelButton ni el comportamiento nativo de la lista.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormConsolidarInsumosTemaTests
{
    private const string TipoNombre = "Materiales";
    private const string ResumenEsperado =
        "Se consolidarán 3 registros seleccionados. Elija cuál quedará como base. " +
        "Los demás serán reemplazados en sus referencias y eliminados automáticamente.";

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de consolidación de insumos construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaElContenidoDelDialogo(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        // Tema aplicado por el constructor, sin invocar la costura.
        AssertarTema(escenario, paleta, contexto);
        AssertarGeometriaYTextos(escenario, contexto);
        AssertarBotones(escenario, paleta, contexto);
        AssertarListaYComboNativos(escenario, contexto);

        Assert.AreEqual(1, escenario.PreviewCount,
            $"{contexto}: el constructor previsualiza exactamente una vez.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.InsumoBaseId,
            $"{contexto}: la base inicial es el primer item.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[0].Id),
            escenario.Impacto.Text,
            $"{contexto}: el resumen de impacto corresponde a la base inicial.");

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
        Assert.AreEqual(0, escenario.CapturarArchivos().Count,
            $"{contexto}: construir/tematizar no crea archivos.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void RotuloBase_UsaUnTokenDeTextoDelTemaYConservaSuEstado(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: rótulo del elemento base";

        Label rotulo = escenario.RotuloBase;
        Assert.IsTrue(EsTokenDeTexto(rotulo.ForeColor, paleta),
            $"{contexto}: debe tematizarse con Ink2 o Ink; " +
            $"actual={FormConsolidarInsumosTemaEscenario.Argb(rotulo.ForeColor)}.");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            rotulo.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: texto sobre CenterBg");

        // El tema no debe pisar su texto, negrita ni posición.
        Assert.AreEqual("Elemento que gobernará la consolidación", rotulo.Text,
            $"{contexto}: el texto no cambia.");
        Assert.IsTrue(rotulo.Font.Bold, $"{contexto}: conserva la negrita.");
        Assert.AreEqual(new Point(18, 317), rotulo.Location,
            $"{contexto}: conserva su posición.");

        escenario.AplicarTemaDosVeces();

        Assert.IsTrue(EsTokenDeTexto(rotulo.ForeColor, paleta),
            $"{contexto}: reaplicar el tema conserva el token de texto.");
        Assert.AreEqual("Elemento que gobernará la consolidación", rotulo.Text,
            $"{contexto}: reaplicar el tema no pisa el texto.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotenteYNoAlteraEstructuraEnlaceNiPreview(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        string contexto = $"{presetId}: reaplicar tema";

        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormConsolidarInsumosTemaEscenario.CapturarVentanas();
        string contratoAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        int previewAntes = escenario.PreviewCount;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(contratoAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes, textos, geometría y estado nativo quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: no se mueven controles ni cambian enlace, selección, textos o estructura.");
        Assert.AreEqual(previewAntes, escenario.PreviewCount,
            $"{contexto}: reaplicar el tema no invoca la fábrica de previsualización.");
        Assert.AreEqual(3, escenario.Items.Count,
            $"{contexto}: la lista de items conserva su tamaño.");
        Assert.AreEqual(3, escenario.Combo.Items.Count,
            $"{contexto}: el combo conserva sus items.");
        Assert.AreEqual(0, escenario.Combo.SelectedIndex,
            $"{contexto}: el combo conserva el índice seleccionado.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.InsumoBaseId,
            $"{contexto}: el insumo base no cambia.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: reaplicar el tema no crea ni modifica archivos.");
        CollectionAssert.AreEquivalent(ventanasAntes,
            FormConsolidarInsumosTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Seleccion_DisparaPreviewUnaVezPorCambioYActualizaElImpacto(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        string contexto = $"{presetId}: selección";

        Assert.AreEqual(1, escenario.PreviewCount,
            $"{contexto}: una invocación al construir.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.LlamadasPreview[0],
            $"{contexto}: la primera invocación usa el primer item.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[0].Id),
            escenario.Impacto.Text,
            $"{contexto}: impacto inicial.");

        escenario.Combo.SelectedIndex = 1;
        Assert.AreEqual(2, escenario.PreviewCount,
            $"{contexto}: un cambio de selección agrega exactamente una invocación.");
        Assert.AreEqual(escenario.Items[1].Id, escenario.LlamadasPreview[1],
            $"{contexto}: la nueva invocación usa el item seleccionado.");
        Assert.AreEqual(escenario.Items[1].Id, escenario.InsumoBaseId,
            $"{contexto}: el insumo base sigue al combo.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[1].Id),
            escenario.Impacto.Text,
            $"{contexto}: impacto tras el primer cambio.");

        // Reaplicar el tema no debe disparar preview ni alterar el texto.
        int previewTrasCambio = escenario.PreviewCount;
        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(previewTrasCambio, escenario.PreviewCount,
            $"{contexto}: el tema no invoca la fábrica.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[1].Id),
            escenario.Impacto.Text,
            $"{contexto}: el tema no pisa el resumen de impacto.");

        escenario.Combo.SelectedIndex = 2;
        Assert.AreEqual(3, escenario.PreviewCount,
            $"{contexto}: segundo cambio de selección, una invocación más.");
        Assert.AreEqual(escenario.Items[2].Id, escenario.LlamadasPreview[2],
            $"{contexto}: la tercera invocación usa el tercer item.");
        Assert.AreEqual(escenario.Items[2].Id, escenario.InsumoBaseId,
            $"{contexto}: el insumo base sigue al segundo cambio.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[2].Id),
            escenario.Impacto.Text,
            $"{contexto}: impacto tras el segundo cambio.");

        escenario.Combo.SelectedIndex = 0;
        Assert.AreEqual(4, escenario.PreviewCount,
            $"{contexto}: volver a la base agrega una invocación.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.LlamadasPreview[3],
            $"{contexto}: la cuarta invocación vuelve al primer item.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.InsumoBaseId,
            $"{contexto}: el insumo base vuelve al primer item.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[0].Id),
            escenario.Impacto.Text,
            $"{contexto}: impacto tras volver a la base.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Botones_ConservanResultadoGeometriaYReferenciasDeAceptarCancelar(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: botones";

        AssertarBotones(escenario, paleta, contexto);
        Assert.AreEqual(DialogResult.OK, escenario.BtnAceptar.DialogResult,
            $"{contexto}: Consolidar conserva DialogResult.OK.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel.");
        Assert.AreSame(escenario.BtnAceptar, escenario.Form.AcceptButton,
            $"{contexto}: Consolidar sigue siendo el AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar sigue siendo el CancelButton.");
        Assert.AreEqual("Consolidar", escenario.BtnAceptar.Text,
            $"{contexto}: el texto de Consolidar no cambia.");
        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: el texto de Cancelar no cambia.");

        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(escenario.BtnAceptar.Bounds),
            $"{contexto}: Consolidar queda dentro del área cliente.");
        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(escenario.BtnCancelar.Bounds),
            $"{contexto}: Cancelar queda dentro del área cliente.");
        Assert.AreEqual(new Point(544, 438), escenario.BtnAceptar.Location,
            $"{contexto}: el tema no mueve Consolidar.");
        Assert.AreEqual(new Size(92, 28), escenario.BtnAceptar.Size,
            $"{contexto}: el tema no redimensiona Consolidar.");
        Assert.AreEqual(new Point(642, 438), escenario.BtnCancelar.Location,
            $"{contexto}: el tema no mueve Cancelar.");
        Assert.AreEqual(new Size(92, 28), escenario.BtnCancelar.Size,
            $"{contexto}: el tema no redimensiona Cancelar.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ListaYCombo_ConservanEnlaceItemsSeleccionYBaseTrasElTema(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        string contexto = $"{presetId}: enlace";

        ListBox lista = escenario.Lista;
        ComboBox combo = escenario.Combo;

        Assert.AreEqual(nameof(ConsolidacionInsumoItem.TextoLista), lista.DisplayMember,
            $"{contexto}: la lista conserva DisplayMember.");
        Assert.AreEqual(nameof(ConsolidacionInsumoItem.TextoLista), combo.DisplayMember,
            $"{contexto}: el combo conserva DisplayMember.");
        Assert.AreEqual(escenario.Items.Count, combo.Items.Count,
            $"{contexto}: el combo conserva todos los items.");

        IEnumerable<ConsolidacionInsumoItem>? dataSource =
            lista.DataSource as IEnumerable<ConsolidacionInsumoItem>;
        Assert.IsNotNull(dataSource, $"{contexto}: la lista conserva su DataSource.");
        List<ConsolidacionInsumoItem> itemsEnlazados = dataSource!.ToList();
        Assert.AreEqual(escenario.Items.Count, itemsEnlazados.Count,
            $"{contexto}: la lista conserva todos los items enlazados.");
        CollectionAssert.AreEqual(escenario.Items.ToList(), itemsEnlazados,
            $"{contexto}: el orden de los items enlazados no cambia.");

        for (int indice = 0; indice < escenario.Items.Count; indice++)
        {
            ConsolidacionInsumoItem item = escenario.Items[indice];
            Assert.AreEqual(item, itemsEnlazados[indice],
                $"{contexto}: el item {indice} de la lista no cambia.");
            Assert.AreEqual(item.TextoLista, lista.GetItemText(item),
                $"{contexto}: el texto visible {indice} de la lista no cambia.");
            Assert.AreEqual(item, combo.Items[indice],
                $"{contexto}: el item {indice} del combo no cambia.");
            Assert.AreEqual(item.TextoLista, combo.GetItemText(combo.Items[indice]),
                $"{contexto}: el texto visible {indice} del combo no cambia.");
        }

        Assert.AreEqual(0, combo.SelectedIndex,
            $"{contexto}: la base inicial sigue seleccionada.");
        Assert.AreSame(escenario.Items[0], combo.SelectedItem,
            $"{contexto}: el item base inicial no cambia.");
        Assert.AreEqual(escenario.Items[0].Id, escenario.InsumoBaseId,
            $"{contexto}: InsumoBaseId refleja el item inicial.");

        // La selección real del usuario del combo se conserva al tematizar.
        combo.SelectedIndex = 2;
        int previewAntes = escenario.PreviewCount;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(2, combo.SelectedIndex,
            $"{contexto}: el tema conserva la selección del combo.");
        Assert.AreSame(escenario.Items[2], combo.SelectedItem,
            $"{contexto}: el item base seleccionado no cambia.");
        Assert.AreEqual(escenario.Items[2].Id, escenario.InsumoBaseId,
            $"{contexto}: InsumoBaseId conserva la base elegida.");
        Assert.AreEqual(previewAntes, escenario.PreviewCount,
            $"{contexto}: el tema no invoca la fábrica de previsualización.");
        Assert.AreEqual(escenario.TextoImpactoEsperado(escenario.Items[2].Id),
            escenario.Impacto.Text,
            $"{contexto}: el impacto visible sigue siendo el de la base elegida.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoEscribeArchivosNiAbreVentanasYRestauraLaPaletaGlobal(string presetId)
    {
        FormConsolidarInsumosTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        List<string> ventanasAntes = FormConsolidarInsumosTemaEscenario.CapturarVentanas();
        string contexto = $"{presetId}: aislamiento";

        var escenario = new FormConsolidarInsumosTemaEscenario(preset, TipoNombre);
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.IsFalse(escenario.Form.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            Assert.IsFalse(System.Windows.Forms.Application.OpenForms.Cast<Form>().Contains(escenario.Form),
                $"{contexto}: el formulario no entra en OpenForms.");
            Assert.AreEqual(0, escenario.CapturarArchivos().Count,
                $"{contexto}: construir no crea archivos.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormConsolidarInsumosTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas.");

            int previewAntes = escenario.PreviewCount;
            escenario.AplicarTemaDosVeces();

            Assert.AreEqual(0, escenario.CapturarArchivos().Count,
                $"{contexto}: tematizar no crea archivos.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormConsolidarInsumosTemaEscenario.CapturarVentanas(),
                $"{contexto}: tematizar no abre ventanas ni diálogos.");
            Assert.AreEqual(previewAntes, escenario.PreviewCount,
                $"{contexto}: tematizar no invoca la fábrica de previsualización.");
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

    // ═════════════════════════════ Aserciones compartidas ═════════════════════════════

    private static void AssertarTema(
        FormConsolidarInsumosTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del diálogo es CenterBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Titulo.ForeColor.ToArgb(),
            $"{contexto}: el título usa Ink.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Resumen.ForeColor.ToArgb(),
            $"{contexto}: el resumen usa Muted.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.RotuloLista.ForeColor.ToArgb(),
            $"{contexto}: el rótulo de la lista usa Ink2.");
        Assert.IsTrue(EsTokenDeTexto(escenario.RotuloBase.ForeColor, paleta),
            $"{contexto}: el rótulo del elemento base debe usar un token de texto del tema " +
            $"(Ink2/Ink), no el color nativo; actual={FormConsolidarInsumosTemaEscenario.Argb(escenario.RotuloBase.ForeColor)}.");

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Lista.BackColor.ToArgb(),
            $"{contexto}: la lista usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Lista.ForeColor.ToArgb(),
            $"{contexto}: el texto de la lista usa Ink.");

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Combo.BackColor.ToArgb(),
            $"{contexto}: el combo usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Combo.ForeColor.ToArgb(),
            $"{contexto}: el texto del combo usa Ink.");

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Impacto.BackColor.ToArgb(),
            $"{contexto}: el resumen de impacto usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Impacto.ForeColor.ToArgb(),
            $"{contexto}: el resumen de impacto usa Ink.");
        Assert.AreEqual(BorderStyle.FixedSingle, escenario.Impacto.BorderStyle,
            $"{contexto}: el resumen de impacto conserva su borde nativo.");
        Assert.IsFalse(escenario.Impacto.AutoSize,
            $"{contexto}: el resumen de impacto conserva su alto fijo.");

        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.Titulo.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: título sobre el cuerpo");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.Resumen.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: resumen sobre el cuerpo");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.RotuloLista.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: rótulo de la lista sobre el cuerpo");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.RotuloBase.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: rótulo del elemento base sobre el cuerpo");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.Lista.ForeColor, escenario.Lista.BackColor, 4.5,
            $"{contexto}: texto de la lista");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.Combo.ForeColor, escenario.Combo.BackColor, 4.5,
            $"{contexto}: texto del combo");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            escenario.Impacto.ForeColor, escenario.Impacto.BackColor, 4.5,
            $"{contexto}: texto del resumen de impacto");
    }

    private static void AssertarGeometriaYTextos(
        FormConsolidarInsumosTemaEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual($"Consolidar {TipoNombre}", form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedDialog.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.IsFalse(form.ShowInTaskbar, $"{contexto}: el diálogo no aparece en la barra de tareas.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: el diálogo conserva su posición relativa al padre.");
        Assert.AreEqual(new Size(760, 470), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(new Padding(0), form.Padding,
            $"{contexto}: el tema no agrega padding al formulario.");

        Assert.AreEqual(9F, form.Font.Size,
            $"{contexto}: la fuente base del diálogo conserva 9pt.");
        Assert.AreEqual(FontStyle.Regular, form.Font.Style,
            $"{contexto}: la fuente base del diálogo conserva su estilo.");
        Assert.AreEqual(9F, escenario.Resumen.Font.Size,
            $"{contexto}: el resumen hereda la fuente base.");
        Assert.AreEqual(9F, escenario.RotuloLista.Font.Size,
            $"{contexto}: el rótulo de la lista conserva 9pt.");
        Assert.IsTrue(escenario.RotuloLista.Font.Bold,
            $"{contexto}: el rótulo de la lista sigue en negritas.");
        Assert.AreEqual(9F, escenario.RotuloBase.Font.Size,
            $"{contexto}: el rótulo del elemento base conserva 9pt.");
        Assert.IsTrue(escenario.RotuloBase.Font.Bold,
            $"{contexto}: el rótulo del elemento base sigue en negritas.");
        Assert.AreEqual(11F, escenario.Titulo.Font.Size,
            $"{contexto}: el título conserva 11pt.");
        Assert.IsTrue(escenario.Titulo.Font.Bold,
            $"{contexto}: el título sigue en negritas.");

        Assert.AreEqual($"Consolidar {TipoNombre}", escenario.Titulo.Text,
            $"{contexto}: el título visible no cambia.");
        Assert.AreEqual(ResumenEsperado, escenario.Resumen.Text,
            $"{contexto}: el resumen de selección no cambia.");
        Assert.AreEqual("Elementos seleccionados", escenario.RotuloLista.Text,
            $"{contexto}: el rótulo de la lista no cambia.");
        Assert.AreEqual("Elemento que gobernará la consolidación", escenario.RotuloBase.Text,
            $"{contexto}: el rótulo del elemento base no cambia.");

        Assert.AreEqual(new Point(18, 16), escenario.Titulo.Location,
            $"{contexto}: el tema no mueve el título.");
        Assert.AreEqual(new Point(19, 48), escenario.Resumen.Location,
            $"{contexto}: el tema no mueve el resumen.");
        Assert.AreEqual(new Point(18, 83), escenario.RotuloLista.Location,
            $"{contexto}: el tema no mueve el rótulo de la lista.");
        Assert.AreEqual(new Point(22, 108), escenario.Lista.Location,
            $"{contexto}: el tema no mueve la lista.");
        Assert.AreEqual(new Size(712, 190), escenario.Lista.Size,
            $"{contexto}: el tema no redimensiona la lista.");
        Assert.AreEqual(new Point(18, 317), escenario.RotuloBase.Location,
            $"{contexto}: el tema no mueve el rótulo del elemento base.");
        Assert.AreEqual(new Point(22, 342), escenario.Combo.Location,
            $"{contexto}: el tema no mueve el combo.");
        Assert.AreEqual(712, escenario.Combo.Width,
            $"{contexto}: el tema no cambia el ancho del combo.");
        Assert.AreEqual(escenario.Combo.PreferredHeight, escenario.Combo.Height,
            $"{contexto}: el combo conserva su alto nativo DropDownList.");
        Assert.AreEqual(new Point(22, 384), escenario.Impacto.Location,
            $"{contexto}: el tema no mueve el resumen de impacto.");
        Assert.AreEqual(new Size(712, 46), escenario.Impacto.Size,
            $"{contexto}: el tema no redimensiona el resumen de impacto.");
        Assert.AreEqual(new Padding(8, 8, 8, 8), escenario.Impacto.Padding,
            $"{contexto}: el resumen de impacto conserva su padding.");
        Assert.AreEqual(5, form.Controls.OfType<Label>().Count(),
            $"{contexto}: el tema no agrega ni quita rótulos.");
        Assert.AreEqual(2, form.Controls.OfType<Button>().Count(),
            $"{contexto}: el tema no agrega ni quita botones.");
    }

    private static void AssertarBotones(
        FormConsolidarInsumosTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Button aceptar = escenario.BtnAceptar;
        Assert.AreEqual(FlatStyle.Flat, aceptar.FlatStyle,
            $"{contexto}: Consolidar conserva el estilo plano del tema.");
        Assert.IsFalse(aceptar.UseVisualStyleBackColor,
            $"{contexto}: Consolidar releva su BackColor al tema.");
        Assert.AreEqual(0, aceptar.FlatAppearance.BorderSize,
            $"{contexto}: Consolidar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), aceptar.ForeColor.ToArgb(),
            $"{contexto}: Consolidar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), aceptar.BackColor.ToArgb(),
            $"{contexto}: Consolidar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            aceptar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Consolidar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            aceptar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Consolidar.");

        Button cancelar = escenario.BtnCancelar;
        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{contexto}: Cancelar conserva el estilo plano del tema.");
        Assert.IsFalse(cancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar releva su BackColor al tema.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.Muted.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{contexto}: Cancelar es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            cancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            cancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Cancelar.");

        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            aceptar.ForeColor, aceptar.BackColor, 4.5, $"{contexto}: texto de Consolidar");
        FormConsolidarInsumosTemaEscenario.AssertarContraste(
            cancelar.ForeColor, cancelar.BackColor, 4.5, $"{contexto}: texto de Cancelar");
    }

    private static void AssertarListaYComboNativos(
        FormConsolidarInsumosTemaEscenario escenario,
        string contexto)
    {
        ListBox lista = escenario.Lista;
        Assert.AreEqual(DrawMode.Normal, lista.DrawMode,
            $"{contexto}: la lista sigue siendo nativa (sin owner-draw).");
        Assert.AreEqual(SelectionMode.One, lista.SelectionMode,
            $"{contexto}: la lista conserva selección simple.");
        Assert.IsTrue(lista.HorizontalScrollbar,
            $"{contexto}: la lista conserva su scroll horizontal.");
        Assert.IsFalse(lista.ScrollAlwaysVisible,
            $"{contexto}: la lista conserva el scroll automático.");
        Assert.IsFalse(lista.Sorted,
            $"{contexto}: la lista no se ordena.");

        ComboBox combo = escenario.Combo;
        Assert.AreEqual(ComboBoxStyle.DropDownList, combo.DropDownStyle,
            $"{contexto}: el combo sigue siendo DropDownList.");
        Assert.IsTrue(combo.FormattingEnabled,
            $"{contexto}: el combo conserva el formateo habilitado.");
    }

    private static bool EsTokenDeTexto(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink.ToArgb()
           || color.ToArgb() == paleta.Ink2.ToArgb();

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }
}
