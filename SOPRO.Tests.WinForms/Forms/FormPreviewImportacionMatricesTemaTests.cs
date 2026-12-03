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
/// Issue #261 — tema de <see cref="SOPRO.WinForms.Forms.FormPreviewImportacionMatrices"/>
/// en los tres presets y con preview limpio (/sin conflictos/) y con conflictos.
/// El formulario se construye con su constructor real y se ejecuta su <c>Load</c>
/// por reflexión para que <c>Populate</c> llene el árbol y las listas; nunca se
/// muestra, no se pulsa un botón y no se importa nada.
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente y
/// no altera contenido/orden del árbol, selección, visibilidad, textos, bounds,
/// habilitación, listas, <c>SelectedPolicy</c>, <c>AcceptButton</c>/
/// <c>CancelButton</c> ni <c>DialogResult</c>. El árbol y las listas conservan
/// su selección NATIVA (sin owner-draw).
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormPreviewImportacionMatricesTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FormPreviewImportacionMatrices construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Constructor_AplicaTemaYCargaArbolYListas(string presetId, bool conConflictos)
    {
        FormPreviewImportacionMatricesTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionMatricesTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: constructor";

        Assert.IsTrue(escenario.ContenidoCargado,
            $"{contexto}: el árbol y las listas deben llenarse con Populate, sin mostrar el diálogo.");
        AssertarSuperficiesArbolYListas(escenario, paleta, contexto);
        AssertarContenido(escenario, contexto);
        PreviewImportacionTemaSoporte.AssertarContratoBotones(
            escenario.BtnPrincipal, escenario.BtnCancelar, escenario.BtnReemplazar, paleta, contexto);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el formulario no se muestra.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el formulario no se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el formulario queda vivo.");
        Assert.IsFalse(
            FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas()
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
    public void ArbolYListas_ConservanContenidoSeleccionYVisibilidadTrasTematizar(string presetId, bool conConflictos)
    {
        FormPreviewImportacionMatricesTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionMatricesTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: árbol y listas";

        TreeNode herramienta = BuscarNodo(escenario.Arbol.Nodes, "HERRAMIENTA B")
            ?? throw new AssertFailedException("No se encontró el nodo 'HERRAMIENTA B'.");
        escenario.Arbol.SelectedNode = herramienta;
        escenario.ListaConflictos.SelectedIndex = conConflictos ? 1 : 0;
        escenario.ListaAcciones.SelectedIndex = 2;
        escenario.ListaImpacto.SelectedIndex = 1;

        string arbolAntes = PreviewImportacionTemaSoporte.SerializarArbol(escenario.Arbol.Nodes);
        string rutaAntes = PreviewImportacionTemaSoporte.RutaNodo(escenario.Arbol.SelectedNode);
        bool visibleArbolAntes = PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.Arbol);
        string listasAntes = SerializarListas(escenario);

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(arbolAntes, PreviewImportacionTemaSoporte.SerializarArbol(escenario.Arbol.Nodes),
            $"{contexto}: reaplicar el tema conserva nodos, textos, jerarquía y orden.");
        Assert.AreSame(herramienta, escenario.Arbol.SelectedNode,
            $"{contexto}: la misma instancia de nodo sigue seleccionada.");
        Assert.AreEqual(rutaAntes, PreviewImportacionTemaSoporte.RutaNodo(escenario.Arbol.SelectedNode),
            $"{contexto}: la ruta del nodo seleccionado no cambia.");
        Assert.AreEqual(visibleArbolAntes,
            PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.Arbol),
            $"{contexto}: la visibilidad declarada del árbol no cambia.");
        Assert.AreEqual(listasAntes, SerializarListas(escenario),
            $"{contexto}: las listas conservan items, orden y selección.");

        Assert.AreEqual(TreeViewDrawMode.Normal, escenario.Arbol.DrawMode,
            $"{contexto}: el árbol conserva el dibujado nativo (sin owner-draw).");
        Assert.IsFalse(escenario.Arbol.HideSelection,
            $"{contexto}: el árbol mantiene visible la selección sin foco.");
        Assert.IsTrue(escenario.Arbol.FullRowSelect,
            $"{contexto}: el árbol conserva la selección de fila completa.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Arbol.BackColor.ToArgb(),
            $"{contexto}: el árbol usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Arbol.ForeColor.ToArgb(),
            $"{contexto}: el texto del árbol usa Ink.");
        PreviewImportacionTemaSoporte.AssertarContraste(
            escenario.Arbol.ForeColor, escenario.Arbol.BackColor, 4.5,
            $"{contexto}: texto del árbol");

        foreach (ListBox lista in new[]
                 {
                     escenario.ListaConflictos, escenario.ListaAcciones, escenario.ListaImpacto,
                 })
        {
            Assert.AreEqual(DrawMode.Normal, lista.DrawMode,
                $"{contexto}: '{lista.Parent?.Text}' conserva el dibujado nativo.");
            Assert.AreEqual(SelectionMode.One, lista.SelectionMode,
                $"{contexto}: '{lista.Parent?.Text}' conserva selección simple.");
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
        FormPreviewImportacionMatricesTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionMatricesTemaEscenario(preset, conConflictos);
        string contexto = $"{presetId}/conflictos={conConflictos}: reaplicar";

        string visualAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        List<string> ventanasAntes = FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas();

        int clics = 0;
        foreach (Button boton in escenario.Botones)
            boton.Click += (_, __) => clics++;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(visualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes, textos y presentación de botones quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: contenido, orden, bounds, visibilidad, habilitación, valores y selección quedan idénticos.");
        CollectionAssert.AreEqual(ventanasAntes,
            FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");
        Assert.AreEqual(0, clics,
            $"{contexto}: el tema no dispara clics ni importaciones.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el formulario.");
        Assert.IsNull(escenario.Form.SelectedPolicy,
            $"{contexto}: reaplicar el tema no elige una política.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: reaplicar el tema no cierra el formulario con un resultado.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Botones_ConservanAcceptCancelYResultadosConRecursosTematicos(string presetId, bool conConflictos)
    {
        FormPreviewImportacionMatricesTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormPreviewImportacionMatricesTemaEscenario(preset, conConflictos);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/conflictos={conConflictos}: botones";

        PreviewImportacionTemaSoporte.AssertarContratoBotones(
            escenario.BtnPrincipal, escenario.BtnCancelar, escenario.BtnReemplazar, paleta, contexto);

        Assert.AreSame(escenario.BtnPrincipal, escenario.Form.AcceptButton,
            $"{contexto}: la acción principal sigue siendo AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar sigue siendo CancelButton.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el formulario conserva DialogResult.None.");
        Assert.IsNull(escenario.Form.SelectedPolicy,
            $"{contexto}: el tema no elige una política de importación.");
        Assert.AreEqual(conConflictos,
            PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.BtnReemplazar),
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
        FormPreviewImportacionMatricesTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        List<string> ventanasAntes = FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas();
        string contexto = $"{presetId}: aislamiento";

        var escenario = new FormPreviewImportacionMatricesTemaEscenario(preset, conConflictos: true);
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.IsFalse(escenario.Form.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas.");

            escenario.AplicarTemaDosVeces();

            CollectionAssert.AreEquivalent(ventanasAntes,
                FormPreviewImportacionMatricesTemaEscenario.CapturarVentanas(),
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

    private static void AssertarSuperficiesArbolYListas(
        FormPreviewImportacionMatricesTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del formulario es CenterBg.");

        foreach (GroupBox grupo in new[] { escenario.GrupoArbol, escenario.GrupoImpacto })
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

        TreeView arbol = escenario.Arbol;
        Assert.AreEqual(paleta.Surface.ToArgb(), arbol.BackColor.ToArgb(),
            $"{contexto}: el árbol usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), arbol.ForeColor.ToArgb(),
            $"{contexto}: el texto del árbol usa Ink.");
        Assert.AreEqual(TreeViewDrawMode.Normal, arbol.DrawMode,
            $"{contexto}: el árbol conserva el dibujado nativo (sin owner-draw).");
        Assert.IsFalse(arbol.HideSelection,
            $"{contexto}: el árbol mantiene visible la selección sin foco.");
        Assert.IsTrue(arbol.FullRowSelect,
            $"{contexto}: el árbol conserva la selección de fila completa.");
        PreviewImportacionTemaSoporte.AssertarContraste(
            arbol.ForeColor, arbol.BackColor, 4.5,
            $"{contexto}: texto del árbol");

        Assert.AreEqual(TabDrawMode.Normal, escenario.Tabs.DrawMode,
            $"{contexto}: las fichas conservan el dibujado nativo.");

        foreach (ListBox lista in new[]
                 {
                     escenario.ListaConflictos, escenario.ListaAcciones, escenario.ListaImpacto,
                 })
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
        FormPreviewImportacionMatricesTemaEscenario escenario,
        string contexto)
    {
        ExternalMatrixImportPreview preview = escenario.Preview;

        Assert.AreEqual("Preview de importación", escenario.Form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(FormStartPosition.CenterParent, escenario.Form.StartPosition,
            $"{contexto}: conserva su posición relativa al padre.");

        string resumenEsperado =
            $"Matriz: {preview.MatrixKey} - {preview.MatrixDescription}\n" +
            $"Proyecto origen: {preview.SourceProjectName}\n\n" +
            $"Matrices: {preview.TotalMatrices}  (Básicos: {preview.TotalBasicos}, " +
            $"Cuadrillas: {preview.TotalCuadrillas})\n" +
            $"Materiales: {preview.TotalMateriales}   Mano de obra: {preview.TotalManoDeObra}\n" +
            $"Maquinaria: {preview.TotalMaquinaria}   Herramientas: {preview.TotalHerramientas}\n" +
            $"Profundidad máxima del árbol: {preview.MaxDepth}\n" +
            $"Conflictos totales: {preview.TotalConflicts}";
        Assert.AreEqual(resumenEsperado, escenario.Resumen.Text,
            $"{contexto}: el resumen refleja el preview y no cambia con el tema.");

        Assert.AreEqual(FormPreviewImportacionMatricesTemaEscenario.ArbolEsperado,
            PreviewImportacionTemaSoporte.SerializarArbol(escenario.Arbol.Nodes),
            $"{contexto}: el árbol reproduce el contenido y la jerarquía del preview.");
        Assert.AreEqual(1, escenario.Arbol.Nodes.Count,
            $"{contexto}: hay un único nodo raíz.");
        Assert.IsNull(escenario.Arbol.SelectedNode,
            $"{contexto}: el constructor no selecciona un nodo.");

        if (preview.ConflictKeyLines.Count == 0)
        {
            CollectionAssert.AreEqual(
                new[] { "Sin conflictos de clave." },
                escenario.ListaConflictos.Items.Cast<object>().ToList(),
                $"{contexto}: sin conflictos se muestra el texto neutro.");
        }
        else
        {
            CollectionAssert.AreEqual(preview.ConflictKeyLines,
                escenario.ListaConflictos.Items.Cast<object>().ToList(),
                $"{contexto}: las claves en conflicto están completas y en orden.");
        }

        CollectionAssert.AreEqual(preview.ActionSummaryLines,
            escenario.ListaAcciones.Items.Cast<object>().ToList(),
            $"{contexto}: el plan de importación está completo y en orden.");
        CollectionAssert.AreEqual(preview.ImpactSummaryLines,
            escenario.ListaImpacto.Items.Cast<object>().ToList(),
            $"{contexto}: el impacto de reemplazo está completo y en orden.");

        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(
            preview.TotalConflicts == 0 ? "Importar" : "Mantener ambas (TEMP)",
            escenario.BtnPrincipal.Text,
            $"{contexto}: la acción principal refleja si hay conflictos.");
        Assert.AreEqual("Reemplazar existentes", escenario.BtnReemplazar.Text,
            $"{contexto}: Reemplazar conserva su texto.");
        Assert.AreEqual(preview.TotalConflicts == 0,
            !PreviewImportacionTemaSoporte.VisibleDeclarado(escenario.BtnReemplazar),
            $"{contexto}: Reemplazar sólo se declara visible cuando hay conflictos.");
    }

    private static string SerializarListas(FormPreviewImportacionMatricesTemaEscenario escenario)
        => string.Join(
            "\n",
            new[] { escenario.ListaConflictos, escenario.ListaAcciones, escenario.ListaImpacto }
                .Select(lista =>
                    $"{lista.Parent?.Text}|items={string.Join(",", lista.Items.Cast<object>())}" +
                    $"|index={lista.SelectedIndex}|selected={lista.SelectedItem}"));

    private static TreeNode? BuscarNodo(TreeNodeCollection nodos, string texto)
    {
        foreach (TreeNode nodo in nodos)
        {
            if (string.Equals(nodo.Text, texto, StringComparison.Ordinal))
                return nodo;

            TreeNode? encontrado = BuscarNodo(nodo.Nodes, texto);
            if (encontrado is not null)
                return encontrado;
        }

        return null;
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }
}
