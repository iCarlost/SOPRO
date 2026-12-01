using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #243 — tema del formulario compartido <see cref="FormSeleccionarAPU"/>
/// en su modo DIÁLOGO independiente (el que usa <c>ApuSelectorDialogService</c>),
/// sobre instancias reales mostradas fuera de pantalla, en los tres presets.
///
/// El tema es sólo pintura: se aplica al construir, es idempotente, no escribe
/// base ni workspace, no dispara eventos y no altera el modo diálogo (tamaño
/// mínimo, layout absoluto del Designer, visibilidad del encabezado/pie/estado),
/// ni la selección, preview, contenido del grid, cantidad o precisión.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class SelectorApuTemaFormularioDialogoTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del selector APU construyen formularios WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_ConstructorAplicaTemaYConservaElModoIndependiente(string presetId)
    {
        SelectorApuTemaEscenario.RequerirCosturas();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        using var escenario = new SelectorApuTemaEscenario(preset);
        escenario.ResetSaves();
        FormSeleccionarAPU dialogo = escenario.CrearDialogoIndependiente();

        // Tema aplicado por el constructor, sin invocar la costura.
        SelectorApuTemaEscenario.AssertarTemaFormulario(paleta, dialogo, embebido: false, presetId);

        // Modo diálogo intacto: ventana propia, layout del Designer y chrome visible.
        Assert.IsFalse(dialogo.EmbeddedMode, $"{presetId}: el diálogo no debe entrar en modo embebido.");
        Assert.IsFalse(dialogo.WorkspaceChromeHidden,
            $"{presetId}: el diálogo conserva el chrome de workspace.");
        Assert.IsTrue(dialogo.TopLevel, $"{presetId}: el diálogo es una ventana de nivel superior.");
        Assert.AreEqual(FormBorderStyle.Sizable, dialogo.FormBorderStyle,
            $"{presetId}: el borde del diálogo no cambia.");
        Assert.AreEqual(new Size(800, 598), dialogo.MinimumSize,
            $"{presetId}: el mínimo del diálogo no cambia.");
        Assert.AreEqual(Size.Empty, dialogo.MaximumSize,
            $"{presetId}: el diálogo no gana un máximo.");
        Assert.AreEqual(FormWindowState.Normal, dialogo.WindowState,
            $"{presetId}: el diálogo arranca normal.");
        Assert.AreEqual("Seleccionar Matriz (APU)", dialogo.Text,
            $"{presetId}: el título de ventana no cambia.");
        Assert.IsNull(
            typeof(FormSeleccionarAPU)
                .GetField("_embeddedRoot", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(dialogo),
            $"{presetId}: el diálogo no construye el contenedor embebido.");

        var panelTop = SelectorApuTemaEscenario.CampoFormulario<Panel>(dialogo, "panelTop");
        var status = SelectorApuTemaEscenario.CampoFormulario<StatusStrip>(dialogo, "statusStrip");
        Assert.IsTrue(panelTop.Visible, $"{presetId}: el encabezado del diálogo sigue visible.");
        Assert.IsTrue(status.Visible, $"{presetId}: la barra de estado del diálogo sigue visible.");

        foreach (var (nombre, texto) in new[]
                 {
                     ("btnAceptar", "Asignar APU"),
                     ("btnNuevaMatriz", "Nueva Matriz"),
                     ("btnEditarMatriz", "Editar Matriz"),
                     ("btnCancelar", "Cancelar"),
                 })
        {
            var boton = SelectorApuTemaEscenario.CampoFormulario<Button>(dialogo, nombre);
            Assert.IsTrue(boton.Visible, $"{presetId}: '{nombre}' sigue visible en el diálogo.");
            Assert.AreEqual(texto, boton.Text, $"{presetId}: el texto de '{nombre}' no cambia.");
        }

        // Grid: columnas, orden, sólo lectura y alineaciones intactos.
        DataGridView grid = escenario.Grid;
        Assert.AreEqual(9, grid.Columns.Count, $"{presetId}: el diálogo conserva sus 9 columnas.");
        CollectionAssert.AreEqual(
            new[] { "colId", "colTipo", "colClave", "colDescripcion", "colUnidad", "colCosto", "colOrigen", "colProyecto", "colFecha" },
            grid.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.Index).Select(c => c.Name).ToArray(),
            $"{presetId}: el orden de columnas del diálogo no cambia.");
        Assert.IsFalse(grid.Columns["colId"]!.Visible, $"{presetId}: colId sigue oculta.");
        Assert.IsTrue(grid.ReadOnly, $"{presetId}: la rejilla del diálogo sigue sólo lectura.");
        Assert.AreEqual(DataGridViewSelectionMode.FullRowSelect, grid.SelectionMode,
            $"{presetId}: selección de fila completa en el diálogo.");
        Assert.IsFalse(grid.MultiSelect, $"{presetId}: sin multiselección en el diálogo.");

        // La matriz preseleccionada sigue seleccionada, con su preview vigente.
        Assert.AreEqual(1, grid.SelectedRows.Count,
            $"{presetId}: el diálogo arranca con una fila seleccionada.");
        Assert.AreEqual(escenario.MatrizA.Id, dialogo.WorkspaceSelectedMatrixId,
            $"{presetId}: la matriz preseleccionada sigue siendo la misma.");
        Assert.IsNotNull(grid.CurrentCell,
            $"{presetId}: hay celda activa en la rejilla del diálogo.");

        Assert.AreEqual(0, escenario.Saves,
            $"{presetId}: construir el diálogo y tematizarlo no debe guardar en la base.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_TemaEsIdempotenteYNoEscribeNiDisparaEventos(string presetId)
    {
        SelectorApuTemaEscenario.RequerirCosturas();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));

        using var escenario = new SelectorApuTemaEscenario(preset);
        FormSeleccionarAPU dialogo = escenario.CrearDialogoIndependiente();
        escenario.SeleccionarMatriz(escenario.MatrizC.Id);

        var eventos = new List<string>();
        dialogo.EmbeddedAccepted += (_, __) => eventos.Add("accepted");
        dialogo.EmbeddedCancelled += (_, __) => eventos.Add("cancelled");
        dialogo.EmbeddedRequestNewMatrix += (_, __) => eventos.Add("nueva");
        dialogo.EmbeddedRequestEditMatrix += (_, __) => eventos.Add("editar");
        dialogo.MatrixSelectionChanged += (_, __) => eventos.Add("seleccion");

        string contrato = escenario.CapturarContratoFormulario(dialogo);
        string estructura = escenario.CapturarEstructuraFormulario(dialogo);
        string estado = escenario.CapturarEstadoFuncional(dialogo);
        int pintados = SelectorApuTemaEscenario.ContarHandlersPaint(
            SelectorApuTemaEscenario.CampoFormulario<Panel>(dialogo, "panelTop"));

        string dbAntes = escenario.HashDb();
        string workspaceAntes = escenario.HashWorkspace();
        escenario.ResetSaves();

        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);
        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);
        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);

        Assert.AreEqual(contrato, escenario.CapturarContratoFormulario(dialogo),
            $"{presetId}: reaplicar el tema no cambia el contrato visual del diálogo.");
        Assert.AreEqual(estructura, escenario.CapturarEstructuraFormulario(dialogo),
            $"{presetId}: reaplicar el tema no mueve, redimensiona ni duplica controles.");
        Assert.AreEqual(estado, escenario.CapturarEstadoFuncional(dialogo),
            $"{presetId}: reaplicar el tema no altera selección, contenido, cantidad ni comandos.");
        Assert.AreEqual(pintados,
            SelectorApuTemaEscenario.ContarHandlersPaint(
                SelectorApuTemaEscenario.CampoFormulario<Panel>(dialogo, "panelTop")),
            $"{presetId}: reaplicar el tema no acumula pintados en el encabezado.");

        Assert.AreEqual(0, escenario.Saves, $"{presetId}: el tema no debe guardar.");
        Assert.AreEqual(dbAntes, escenario.HashDb(),
            $"{presetId}: el tema no debe tocar el archivo de la base.");
        Assert.AreEqual(workspaceAntes, escenario.HashWorkspace(),
            $"{presetId}: el tema no debe escribir índices ni archivos del workspace.");
        CollectionAssert.AreEqual(Array.Empty<string>(), eventos,
            $"{presetId}: el tema no debe disparar eventos ({string.Join(", ", eventos)}).");

        // Redimensionar el diálogo: el tema persiste y no duplica nada.
        dialogo.Size = new Size(dialogo.Width + 100, dialogo.Height + 80);
        System.Windows.Forms.Application.DoEvents();
        dialogo.PerformLayout();
        System.Windows.Forms.Application.DoEvents();

        Assert.AreEqual(new Size(800, 598), dialogo.MinimumSize,
            $"{presetId}: redimensionar no cambia el mínimo del diálogo.");
        Assert.IsTrue(dialogo.ClientSize.Width > 0 && dialogo.ClientSize.Height > 0,
            $"{presetId}: el diálogo redimensionado conserva área cliente.");
        Assert.AreEqual(1, System.Windows.Forms.Application.OpenForms.Cast<Form>()
                .Count(f => f is FormSeleccionarAPU && ReferenceEquals(f, dialogo)),
            $"{presetId}: redimensionar no crea copias del diálogo.");
        Assert.AreEqual(1, dialogo.Controls.OfType<DataGridView>().Count(),
            $"{presetId}: el diálogo conserva una única rejilla.");
        SelectorApuTemaEscenario.AssertarTemaFormulario(
            SoproTheme.GetPalette(preset), dialogo, embebido: false, $"{presetId} tras resize");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_SeleccionPreviewYAceptacion_SiguenFuncionandoTrasTema(string presetId)
    {
        SelectorApuTemaEscenario.RequerirCosturas();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));

        using var escenario = new SelectorApuTemaEscenario(preset);
        FormSeleccionarAPU dialogo = escenario.CrearDialogoIndependiente();
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);
        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);

        SelectorApuTemaEscenario.SeleccionarMatriz(dialogo, escenario.MatrizC.Id);
        var lblUnidad = SelectorApuTemaEscenario.CampoFormulario<Label>(dialogo, "lblUnidad");
        var lblCosto = SelectorApuTemaEscenario.CampoFormulario<Label>(dialogo, "lblCostoUnitario");
        var lblImporte = SelectorApuTemaEscenario.CampoFormulario<Label>(dialogo, "lblImporte");
        var nud = SelectorApuTemaEscenario.CampoFormulario<NumericUpDown>(dialogo, "nudCantidad");

        Assert.AreEqual("m2", lblUnidad.Text,
            $"{presetId}: la unidad sigue a la selección.");
        Assert.AreEqual(escenario.MatrizC.CostoDirecto.ToString("C4"), lblCosto.Text,
            $"{presetId}: el costo unitario sigue a la selección.");
        Assert.AreEqual(
            (SelectorApuTemaEscenario.CantidadInicial * escenario.MatrizC.CostoDirecto).ToString("C2"),
            lblImporte.Text,
            $"{presetId}: el importe se previsualiza con la cantidad inicial.");

        nud.Value = 1.25m;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual((1.25m * escenario.MatrizC.CostoDirecto).ToString("C2"), lblImporte.Text,
            $"{presetId}: la previsualización responde a la cantidad editada.");
        Assert.AreEqual(2, nud.DecimalPlaces,
            $"{presetId}: la precisión de cantidad no cambia.");

        Assert.IsTrue(
            SelectorApuTemaEscenario.CampoFormulario<Button>(dialogo, "btnEditarMatriz").Enabled,
            $"{presetId}: Editar Matriz se habilita con la fila local seleccionada.");
        Assert.IsTrue(
            SelectorApuTemaEscenario.CampoFormulario<Button>(dialogo, "btnAceptar").Enabled,
            $"{presetId}: Asignar APU se habilita con la fila seleccionada.");

        // El tema no revierte la interacción del usuario.
        SelectorApuTemaEscenario.AplicarTemaFormulario(dialogo);
        Assert.AreEqual(1.25m, nud.Value,
            $"{presetId}: reaplicar el tema no revierte la cantidad.");
        Assert.AreEqual(escenario.MatrizC.Id, dialogo.WorkspaceSelectedMatrixId,
            $"{presetId}: reaplicar el tema no cambia la selección.");
        SelectorApuTemaEscenario.AssertarTemaFormulario(paleta, dialogo, embebido: false, $"{presetId} tras preview");

        string dbAntes = escenario.HashDb();

        dialogo.TriggerAcceptSelection();
        System.Windows.Forms.Application.DoEvents();

        Assert.AreEqual(escenario.MatrizC.Id, dialogo.MatrizSeleccionada.Id,
            $"{presetId}: aceptar devuelve la matriz seleccionada.");
        Assert.AreEqual(1.25m, dialogo.Cantidad,
            $"{presetId}: aceptar devuelve la cantidad vigente.");
        Assert.AreEqual(System.Windows.Forms.DialogResult.OK, dialogo.DialogResult,
            $"{presetId}: el diálogo se cierra como OK.");
        Assert.IsTrue(dialogo.IsDisposed || !dialogo.Visible,
            $"{presetId}: el diálogo se cierra al aceptar.");
        Assert.AreEqual(dbAntes, escenario.HashDb(),
            $"{presetId}: el diálogo no persiste el presupuesto (sólo el host asigna).");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Dialogo_CierreYReapertura_ConservanTemaYNoDuplicanVentanas(string presetId)
    {
        SelectorApuTemaEscenario.RequerirCosturas();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        using var escenario = new SelectorApuTemaEscenario(preset);
        FormSeleccionarAPU primero = escenario.CrearDialogoIndependiente();
        SelectorApuTemaEscenario.AssertarTemaFormulario(paleta, primero, embebido: false, $"{presetId} apertura");

        string workspaceTrasApertura = escenario.HashWorkspace();
        IReadOnlyList<string> rutasTrasApertura = escenario.RutasDelWorkspace();
        string dbAntes = escenario.HashDb();
        // El workspace depende del constructor (índice + contexto); la línea base
        // se toma DESPUÉS de abrir. Cerrar no debe crear/borrar archivos y el tema
        // no debe escribir contenido (esa invariancia se prueba en el test de tema).
        Assert.IsTrue(workspaceTrasApertura.Length > 0,
            $"{presetId}: la apertura del diálogo deja su línea base en el workspace.");

        escenario.CerrarDialogo(primero);
        Assert.AreEqual(0, System.Windows.Forms.Application.OpenForms.Cast<Form>()
                .Count(f => f is FormSeleccionarAPU && f.TopLevel && f.Visible),
            $"{presetId}: al cerrar no queda ninguna ventana del selector abierta.");
        CollectionAssert.AreEqual(
            rutasTrasApertura.ToArray(),
            escenario.RutasDelWorkspace().ToArray(),
            $"{presetId}: cerrar el diálogo no crea ni borra archivos del workspace.");
        Assert.AreEqual(dbAntes, escenario.HashDb(),
            $"{presetId}: cerrar el diálogo no reescribe la base.");

        FormSeleccionarAPU segundo = escenario.CrearDialogoIndependiente(3m);
        Assert.AreNotSame(primero, segundo,
            $"{presetId}: reabrir crea una instancia nueva del diálogo.");
        Assert.AreEqual(1, System.Windows.Forms.Application.OpenForms.Cast<Form>()
                .Count(f => f is FormSeleccionarAPU && f.TopLevel && f.Visible),
            $"{presetId}: sólo hay una ventana del selector abierta tras reabrir.");
        SelectorApuTemaEscenario.AssertarTemaFormulario(paleta, segundo, embebido: false, $"{presetId} reapertura");
        Assert.AreEqual(3m,
            SelectorApuTemaEscenario.CampoFormulario<NumericUpDown>(segundo, "nudCantidad").Value,
            $"{presetId}: la nueva apertura respeta la cantidad inicial.");

        // Efectos de archivo preexistentes: la reapertura indexa el proyecto (ya
        // existente) pero no crea archivos nuevos ni reescribe la base.
        CollectionAssert.AreEqual(
            rutasTrasApertura.ToArray(),
            escenario.RutasDelWorkspace().ToArray(),
            $"{presetId}: reabrir el diálogo no crea archivos nuevos en el workspace.");
        Assert.AreEqual(dbAntes, escenario.HashDb(),
            $"{presetId}: abrir/cerrar el diálogo no reescribe la base.");
        Assert.IsTrue(System.IO.File.Exists(escenario.DbPath),
            $"{presetId}: el archivo del proyecto sigue existiendo.");
    }
}
