using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.ExternalProjects;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.SelectorInsumos;

/// <summary>
/// Issue #241 — modo catálogo y garantías de aislamiento del tema:
/// la fuente externa se carga sin diálogos, la selección efectiva produce
/// opciones importables y la importación real al catálogo destino funciona sin
/// abrir el preview modal. El tema, además, no debe guardar en la base, no debe
/// alterar una entidad pendiente no relacionada y no debe escribir el workspace.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class SelectorInsumoTemaCatalogoYPersistenciaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del selector construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoCatalogo_CargaFuenteExterna_MuestraOrigenSinProyectoActual(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset,
            TipoComponenteMatriz.Material,
            modoCatalogo: true,
            registrarProyectoExterno: true);

        escenario.CargarExternos();

        DataGridView grid = escenario.Grid;
        Assert.AreEqual(3, grid.Rows.Count, $"{preset}: filas de la fuente externa.");
        Assert.AreEqual(
            System.IO.Path.GetFullPath(escenario.ExternalDbPath),
            escenario.LeerExternalProjectPath(),
            $"{preset}: el selector recuerda la fuente externa cargada.");

        foreach (DataGridViewRow fila in grid.Rows)
        {
            var externo = fila.Tag as ExternalProjectInsumoOption;
            Assert.IsNotNull(externo, $"{preset}: las filas externas llevan la opción de importación.");
            Assert.AreEqual(SelectorInsumosTemaEscenario.ExternalProjectName, externo!.ProjectName,
                $"{preset}: nombre del proyecto de origen.");
            Assert.AreEqual(
                System.IO.Path.GetFullPath(escenario.ExternalDbPath),
                externo.ProjectPath,
                $"{preset}: ruta del proyecto de origen.");
            Assert.AreEqual("Externo", fila.Cells["colOrigen"].Value?.ToString(),
                $"{preset}: la columna Origen marca la fila externa.");
            Assert.AreEqual(SelectorInsumosTemaEscenario.ExternalProjectName,
                fila.Cells["colProyecto"].Value?.ToString(),
                $"{preset}: la columna Proyecto muestra el origen externo.");
        }

        Assert.IsFalse(
            grid.Rows.Cast<DataGridViewRow>().Any(r => r.Tag is SOPRO.Application.DTOs.Insumos.SelectableInsumoDto),
            $"{preset}: el catálogo no debe mezclar insumos del proyecto actual.");

        IReadOnlyList<string> textos = escenario.TextosCombo();
        Assert.IsFalse(textos.Any(t => t.Contains("Proyecto actual")),
            $"{preset}: el origen actual sigue excluido tras cargar externos.");
        Assert.IsFalse(textos.Any(t => t.Contains("Todos")),
            $"{preset}: el ámbito Todos sigue excluido tras cargar externos.");
        Assert.IsTrue(textos.Any(t => t.Contains(SelectorInsumosTemaEscenario.ExternalProjectName)),
            $"{preset}: el combo ofrece el proyecto externo cargado.");

        string? statusAntes = escenario.Estado.Text;
        int seleccionAntes = escenario.Combo.SelectedIndex;
        escenario.AplicarTema();

        Assert.AreEqual("Importar Material", escenario.Form.Text,
            $"{preset}: el tema no cambia el título de ventana.");
        Assert.AreEqual("✓ Importar", escenario.Campo<Button>("btnAceptar").Text,
            $"{preset}: el tema no cambia la acción del catálogo.");
        Assert.AreEqual(statusAntes, escenario.Estado.Text,
            $"{preset}: el tema no reescribe el status de la carga externa.");
        Assert.AreEqual(seleccionAntes, escenario.Combo.SelectedIndex,
            $"{preset}: el tema no cambia el origen seleccionado.");
        Assert.AreEqual(3, grid.Rows.Count,
            $"{preset}: el tema no altera las filas externas.");
        AssertServicioTema(preset, escenario);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoCatalogo_SeleccionExterna_ProduceOpcionesImportables(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset,
            TipoComponenteMatriz.Material,
            modoCatalogo: true,
            registrarProyectoExterno: true);

        escenario.CargarExternos();
        escenario.SeleccionarFilas(0, 1);

        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: la selección múltiple externa se acumula.");

        var seleccion = escenario.Invocar<Dictionary<string, object>>("ObtenerSeleccionEfectiva");
        Assert.AreEqual(2, seleccion.Count,
            $"{preset}: la selección efectiva contiene las dos filas externas.");
        Assert.IsTrue(
            seleccion.Values.All(v => v is ExternalProjectInsumoOption),
            $"{preset}: la selección efectiva del catálogo debe ser externa.");
        Assert.IsTrue(
            seleccion.Keys.All(k => k.StartsWith("EXT|", StringComparison.Ordinal)),
            $"{preset}: las claves de selección externas llevan el prefijo EXT.");

        List<ExternalProjectInsumoOption> externos =
            escenario.Invocar<List<ExternalProjectInsumoOption>>("ObtenerExternosSeleccionados");
        Assert.AreEqual(2, externos.Count, $"{preset}: externos seleccionados.");

        escenario.AplicarTema();
        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: el tema no toca la selección efectiva externa.");
        Assert.AreEqual(2, escenario.Grid.SelectedRows.Count,
            $"{preset}: el tema no cambia la selección visual.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoCatalogo_ImportacionReal_InsertaEnCatalogoDestino_SinTocarLaFuente(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset,
            TipoComponenteMatriz.Material,
            modoCatalogo: true,
            registrarProyectoExterno: true);

        escenario.CargarExternos();
        escenario.SeleccionarFilas(0, 1);
        escenario.AplicarTema();

        List<ExternalProjectInsumoOption> externos =
            escenario.Invocar<List<ExternalProjectInsumoOption>>("ObtenerExternosSeleccionados");
        Assert.AreEqual(2, externos.Count, $"{preset}: externos a importar.");

        string hashFuenteAntes = SelectorInsumosTemaEscenario.HashArchivo(escenario.ExternalDbPath);
        int materialesLocalesAntes = escenario.Contexto.Materiales
            .AsNoTracking().Count(m => m.ProyectoId == escenario.Proyecto.Id);

        var servicio = escenario.Campo<ExternalInsumoImportService>("_externalInsumoImportService");
        int importados = servicio.ImportIntoCatalog(
            escenario.Contexto,
            escenario.Proyecto.Id,
            escenario.ExternalDbPath,
            externos,
            ExternalMatrixImportConflictPolicy.KeepBothWithTempKey);

        Assert.AreEqual(2, importados, $"{preset}: importación directa al catálogo.");
        List<string> claves = escenario.Contexto.Materiales.AsNoTracking()
            .Where(m => m.ProyectoId == escenario.Proyecto.Id)
            .Select(m => m.Clave)
            .ToList();
        Assert.AreEqual(materialesLocalesAntes + 2, claves.Count,
            $"{preset}: el catálogo destino recibe exactamente los dos insumos externos.");
        CollectionAssert.IsSubsetOf(
            new[]
            {
                SelectorInsumosTemaEscenario.ExternalClave1,
                SelectorInsumosTemaEscenario.ExternalClave2,
            },
            claves,
            $"{preset}: claves externas importadas al catálogo destino.");

        Assert.AreEqual(
            hashFuenteAntes,
            SelectorInsumosTemaEscenario.HashArchivo(escenario.ExternalDbPath),
            $"{preset}: la importación desde el selector no debe modificar la fuente externa.");

        Assert.IsFalse(
            System.Windows.Forms.Application.OpenForms.Cast<Form>().Any(f => f is FormPreviewImportacionInsumos && f.Visible),
            $"{preset}: la prueba no debe abrir el diálogo modal de preview.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoGuardaEnBaseNiAlteraEntidadPendienteNoRelacionada(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);

        escenario.PrepararPendienteAislado();
        Assert.AreEqual(EntityState.Modified, escenario.EstadoPendiente,
            $"{preset}: la entidad pendiente debe quedar Modified antes del tema.");
        Assert.IsTrue(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: debe haber cambios pendientes antes del tema.");

        string descripcionDbAntes = escenario.LeerDescripcionDb();
        Assert.AreEqual(string.Empty, descripcionDbAntes,
            $"{preset}: la base aún no contiene la descripción pendiente.");

        escenario.ResetSaves();
        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(0, escenario.Saves,
            $"{preset}: el tema no debe provocar SavedChanges.");
        Assert.AreEqual(EntityState.Modified, escenario.EstadoPendiente,
            $"{preset}: el tema no debe guardar ni desacoplar la entidad pendiente.");
        Assert.IsTrue(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el cambio pendiente debe seguir en el change tracker.");
        Proyecto pendiente = escenario.Contexto.Proyectos.Single(p => p.Id == escenario.Proyecto.Id);
        Assert.AreEqual(SelectorInsumosTemaEscenario.PendienteDescripcion, pendiente.Descripcion,
            $"{preset}: la descripción pendiente sigue en memoria.");
        Assert.AreEqual(descripcionDbAntes, escenario.LeerDescripcionDb(),
            $"{preset}: el tema no debe escribir la entidad pendiente en la base.");
    }

    [TestMethod]
    [DataRow("claro-azul", "matriz")]
    [DataRow("claro-azul", "catalogo")]
    [DataRow("grafito", "matriz")]
    [DataRow("grafito", "catalogo")]
    [DataRow("claro-verde", "matriz")]
    [DataRow("claro-verde", "catalogo")]
    public void Tema_NoEscribeElWorkspace(string presetId, string modo)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        bool catalogo = string.Equals(modo, "catalogo", StringComparison.Ordinal);
        using var escenario = new SelectorInsumosTemaEscenario(
            preset,
            TipoComponenteMatriz.Material,
            modoCatalogo: catalogo,
            registrarProyectoExterno: catalogo);

        if (catalogo)
        {
            escenario.CargarExternos();
        }

        // La baseline se toma DESPUÉS del constructor (que registra el proyecto)
        // y de la carga externa (que indexa): el tema no debe escribir nada más.
        string workspaceAntes = escenario.HashWorkspace();
        Assert.IsFalse(string.IsNullOrWhiteSpace(workspaceAntes),
            $"{preset}/{modo}: el workspace debe contener el índice escrito por la carga.");

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(
            workspaceAntes,
            escenario.HashWorkspace(),
            $"{preset}/{modo}: el tema no debe escribir en el workspace (índices JSON).");
    }

    private static void AssertServicioTema(SoproTemaPreset preset, SelectorInsumosTemaEscenario escenario)
    {
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        DataGridView grid = escenario.Grid;
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{preset}: fondo tematizado de la rejilla externa.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{preset}: líneas tematizadas de la rejilla externa.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{preset}: encabezados de la rejilla externa con colores del tema.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: encabezado tematizado con filas externas.");
        Assert.AreEqual(SystemColors.Highlight.ToArgb(),
            grid.DefaultCellStyle.SelectionBackColor.ToArgb(),
            $"{preset}: la selección base debe conservar SystemColors.Highlight con filas externas.");
        Assert.AreEqual(SystemColors.HighlightText.ToArgb(),
            grid.DefaultCellStyle.SelectionForeColor.ToArgb(),
            $"{preset}: el texto de la selección base debe conservar el color de sistema.");

        foreach (DataGridViewRow fila in grid.Rows)
            SelectorInsumosTemaEscenario.AssertEstiloFila(
                fila, acumulada: false, $"{preset}: fila externa sin acumular");
    }
}
