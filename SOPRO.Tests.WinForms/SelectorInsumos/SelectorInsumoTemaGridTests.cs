using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Insumos;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.SelectorInsumos;

/// <summary>
/// Issue #241 — el tema del selector no puede romper la semántica de la rejilla:
/// selección acumulada vs simple, estilos de fila explícitos
/// (<see cref="SystemColors.Highlight"/> + blanco), fila/celda actual, pesos de
/// relleno, alineaciones y la selección real de componentes con la precisión de
/// cantidad.
///
/// La selección persistente se acumula con gesto múltiple (varias filas
/// seleccionadas); un clic simple sólo mueve la fila actual y no debe sumar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class SelectorInsumoTemaGridTests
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
    public void Grid_ConservaEstructuraPesosAlineacionesYFilasTrasTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        escenario.AplicarTema();

        DataGridView grid = escenario.Grid;
        Assert.AreEqual(3, grid.Rows.Count, $"{preset}: filas locales sembradas.");
        Assert.AreEqual(8, grid.Columns.Count, $"{preset}: columnas del diseñador.");
        Assert.AreEqual(DataGridViewAutoSizeColumnsMode.Fill, grid.AutoSizeColumnsMode,
            $"{preset}: modo de autoajuste.");
        Assert.AreEqual(DataGridViewSelectionMode.FullRowSelect, grid.SelectionMode,
            $"{preset}: selección por fila completa.");
        Assert.IsTrue(grid.MultiSelect, $"{preset}: multiselección habilitada.");
        Assert.IsFalse(grid.RowHeadersVisible, $"{preset}: sin encabezados de fila.");
        Assert.IsFalse(grid.AllowUserToAddRows, $"{preset}: no se agregan filas.");
        Assert.IsFalse(grid.AllowUserToDeleteRows, $"{preset}: no se borran filas.");
        Assert.AreEqual(35, grid.ColumnHeadersHeight, $"{preset}: alto del encabezado.");
        Assert.AreEqual(30, grid.RowTemplate.Height, $"{preset}: alto de fila.");

        AssertColumna(grid, "colId", visible: false, fill: null, alignment: DataGridViewContentAlignment.NotSet);
        AssertColumna(grid, "colClave", visible: true, fill: 48F, alignment: DataGridViewContentAlignment.NotSet);
        AssertColumna(grid, "colDescripcion", visible: true, fill: 165F, alignment: DataGridViewContentAlignment.NotSet);
        AssertColumna(grid, "colUnidad", visible: true, fill: 40F, alignment: DataGridViewContentAlignment.MiddleCenter);
        AssertColumna(grid, "colPrecio", visible: true, fill: 55F, alignment: DataGridViewContentAlignment.MiddleRight);
        AssertColumna(grid, "colOrigen", visible: true, fill: 42F, alignment: DataGridViewContentAlignment.NotSet);
        AssertColumna(grid, "colProyecto", visible: true, fill: 95F, alignment: DataGridViewContentAlignment.NotSet);
        AssertColumna(grid, "colFecha", visible: true, fill: 45F, alignment: DataGridViewContentAlignment.MiddleCenter);

        foreach (DataGridViewColumn columna in grid.Columns)
            Assert.IsTrue(columna.ReadOnly, $"{preset}: la columna '{columna.Name}' debe ser de sólo lectura.");

        var claves = grid.Rows.Cast<DataGridViewRow>()
            .Select(r => SelectorInsumosTemaEscenario.ClaveDeTag(r.Tag))
            .ToList();
        CollectionAssert.AreEquivalent(
            new[]
            {
                SelectorInsumosTemaEscenario.MaterialClave1,
                SelectorInsumosTemaEscenario.MaterialClave2,
                SelectorInsumosTemaEscenario.MaterialClave3,
            },
            claves,
            $"{preset}: etiquetas de fila (Tag) del proyecto actual.");

        foreach (DataGridViewRow fila in grid.Rows)
        {
            var dto = fila.Tag as SelectableInsumoDto;
            Assert.IsNotNull(dto, $"{preset}: la fila debe llevar el DTO del selector.");
            Assert.AreEqual("Actual", fila.Cells["colOrigen"].Value?.ToString(),
                $"{preset}: origen local de la fila.");
            Assert.AreEqual(dto!.Clave, fila.Cells["colClave"].Value?.ToString(),
                $"{preset}: clave de la fila.");
        }

        DataGridViewRow filaActual = escenario.FilaPorClave(SelectorInsumosTemaEscenario.MaterialClave2);
        DataGridViewCell celdaActual = filaActual.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
        grid.CurrentCell = celdaActual;

        string geometriaAntes = escenario.CapturarGeometria();
        escenario.AplicarTema();

        Assert.AreEqual(geometriaAntes, escenario.CapturarGeometria(),
            $"{preset}: el tema no debe cambiar la geometría de columnas/filas.");
        Assert.AreEqual(3, grid.Rows.Count, $"{preset}: el tema no altera filas.");
        Assert.AreSame(filaActual, grid.CurrentRow, $"{preset}: la fila actual debe conservarse.");
        Assert.AreSame(celdaActual, grid.CurrentCell, $"{preset}: la celda actual debe conservarse.");

        // Repetir la estructura de columnas después de reaplicar el tema.
        AssertColumna(grid, "colUnidad", visible: true, fill: 40F, alignment: DataGridViewContentAlignment.MiddleCenter);
        AssertColumna(grid, "colPrecio", visible: true, fill: 55F, alignment: DataGridViewContentAlignment.MiddleRight);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SeleccionSimpleYAcumulada_ConservanEstilosExactosDeFila(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        escenario.AplicarTema();

        DataGridView grid = escenario.Grid;
        DataGridViewRow fila0 = grid.Rows[0];
        DataGridViewRow fila1 = grid.Rows[1];
        DataGridViewRow fila2 = grid.Rows[2];

        // Línea base: ninguna acumulada.
        foreach (DataGridViewRow fila in new[] { fila0, fila1, fila2 })
            SelectorInsumosTemaEscenario.AssertEstiloFila(fila, acumulada: false, $"{preset}: base");

        // Un clic simple no acumula: sólo mueve la fila actual.
        escenario.LimpiarSeleccion();
        fila0.Selected = true;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual(0, escenario.CantidadAcumulada,
            $"{preset}: un clic simple no debe acumular la selección.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila0, acumulada: false, $"{preset}: clic simple");

        // Gesto múltiple: la segunda fila hace que ambas se acumulen.
        fila1.Selected = true;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: la selección múltiple acumula las filas seleccionadas.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila0, acumulada: true, $"{preset}: acumulada 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila1, acumulada: true, $"{preset}: acumulada 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila2, acumulada: false, $"{preset}: no acumulada 2");

        DataGridViewCell celdaActual = fila1.Cells.Cast<DataGridViewCell>().First(c => c.Visible);
        grid.CurrentCell = celdaActual;
        int seleccionadasAntes = grid.SelectedRows.Count;

        escenario.AplicarTema();

        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: el tema no debe tocar la selección persistente.");
        Assert.AreEqual(seleccionadasAntes, grid.SelectedRows.Count,
            $"{preset}: el tema no debe cambiar las filas seleccionadas.");
        Assert.AreSame(celdaActual, grid.CurrentCell,
            $"{preset}: el tema no debe cambiar la celda actual.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila0, acumulada: true, $"{preset}: tras tema 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila1, acumulada: true, $"{preset}: tras tema 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila2, acumulada: false, $"{preset}: tras tema 2");

        // Al limpiar la selección las acumuladas siguen resaltadas (persistencia).
        escenario.LimpiarSeleccion();
        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: limpiar la selección visual no debe vaciar la acumulada.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila0, acumulada: true, $"{preset}: limpia 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila1, acumulada: true, $"{preset}: limpia 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila2, acumulada: false, $"{preset}: limpia 2");

        // Un clic simple posterior sobre otra fila no se cuela como acumulada.
        fila2.Selected = true;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: el clic simple posterior no debe agregar a la acumulada.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila2, acumulada: false, $"{preset}: clic posterior");

        escenario.AplicarTema();
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila0, acumulada: true, $"{preset}: idempotente 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila1, acumulada: true, $"{preset}: idempotente 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(fila2, acumulada: false, $"{preset}: idempotente 2");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TemaRepetido_TrasRecargaRealYReseleccion_ConservaSemantica(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        escenario.AplicarTema();

        DataGridView grid = escenario.Grid;
        string clave0 = SelectorInsumosTemaEscenario.ClaveDeTag(grid.Rows[0].Tag);
        string clave1 = SelectorInsumosTemaEscenario.ClaveDeTag(grid.Rows[1].Tag);
        string clave2 = SelectorInsumosTemaEscenario.ClaveDeTag(grid.Rows[2].Tag);

        escenario.SeleccionarFilas(0, 1);
        Assert.AreEqual(2, escenario.CantidadAcumulada, $"{preset}: acumuladas antes de recargar.");
        escenario.AplicarTema();

        // Recarga real: el grid se vacía y se recrean las filas; RestoreSelections
        // reaplica la acumulada sobre las nuevas instancias.
        escenario.RecargarInsumosActuales();

        Assert.AreEqual(3, grid.Rows.Count, $"{preset}: la recarga conserva las filas locales.");
        DataGridViewRow recargada0 = escenario.FilaPorClave(clave0);
        DataGridViewRow recargada1 = escenario.FilaPorClave(clave1);
        DataGridViewRow recargada2 = escenario.FilaPorClave(clave2);

        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: la acumulada sobrevive a la recarga real.");
        Assert.IsFalse(recargada0.Selected,
            $"{preset}: la recarga no debe dejar filas seleccionadas visualmente.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada0, acumulada: true, $"{preset}: recarga 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada1, acumulada: true, $"{preset}: recarga 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada2, acumulada: false, $"{preset}: recarga 2");

        escenario.AplicarTema();
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada0, acumulada: true, $"{preset}: recarga+tema 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada1, acumulada: true, $"{preset}: recarga+tema 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada2, acumulada: false, $"{preset}: recarga+tema 2");

        // Reselección simple después de la recarga: no se acumula ni pisa el tema.
        escenario.LimpiarSeleccion();
        recargada2.Selected = true;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual(2, escenario.CantidadAcumulada,
            $"{preset}: la reselección simple no debe alterar la acumulada.");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada2, acumulada: false, $"{preset}: reselección");

        escenario.AplicarTema();
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada0, acumulada: true, $"{preset}: final 0");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada1, acumulada: true, $"{preset}: final 1");
        SelectorInsumosTemaEscenario.AssertEstiloFila(recargada2, acumulada: false, $"{preset}: final 2");

        Assert.AreEqual(string.Empty, escenario.Buscar.Text,
            $"{preset}: la recarga/tema no deben escribir en la búsqueda.");
        Assert.IsNull(escenario.LeerTimerBusqueda(),
            $"{preset}: la recarga/tema no deben arrancar el temporizador de búsqueda.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SeleccionDeComponenteMatriz_RespetaPrecisionDeCantidadYSeleccionados(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        escenario.AplicarTema();

        var cantidad = escenario.Campo<NumericUpDown>("nudCantidad");
        Assert.AreEqual(2, cantidad.DecimalPlaces, $"{preset}: el tema no debe tocar la precisión.");
        Assert.AreEqual(0.01m, cantidad.Minimum, $"{preset}: mínimo de cantidad intacto.");
        Assert.AreEqual(999999m, cantidad.Maximum, $"{preset}: máximo de cantidad intacto.");
        Assert.AreEqual(1m, cantidad.Value, $"{preset}: valor inicial de cantidad intacto.");

        DataGridViewRow fila = escenario.FilaPorClave(SelectorInsumosTemaEscenario.MaterialClave2);
        escenario.LimpiarSeleccion();
        fila.Selected = true;
        System.Windows.Forms.Application.DoEvents();
        Assert.AreEqual(0, escenario.CantidadAcumulada,
            $"{preset}: la selección simple deja que Aceptar use la fila actual.");

        cantidad.Value = 2.75m;
        Assert.AreEqual(2.75m, cantidad.Value,
            $"{preset}: el editor admite dos decimales de cantidad.");

        escenario.Invocar("btnAceptar_Click", escenario.Form, EventArgs.Empty);

        Assert.IsFalse(escenario.Form.ModoCatalogo, $"{preset}: selección en modo matriz.");
        Assert.AreEqual(2.75m, escenario.Form.Cantidad, $"{preset}: cantidad aceptada con precisión.");
        Assert.AreEqual(1, escenario.Form.ComponentesSeleccionados.Count,
            $"{preset}: un componente seleccionado.");
        Assert.AreEqual(TipoComponenteMatriz.Material,
            escenario.Form.ComponentesSeleccionados[0].TipoComponente,
            $"{preset}: el componente es material.");
        Assert.AreEqual(2.75m, escenario.Form.ComponentesSeleccionados[0].Cantidad,
            $"{preset}: cantidad del componente.");
        Assert.AreEqual(
            SelectorInsumosTemaEscenario.MaterialPrecio2 * 2.75m,
            escenario.Form.ComponentesSeleccionados[0].Importe,
            $"{preset}: importe del componente.");
        Assert.AreEqual(1, escenario.Form.InsumosSeleccionados.Count,
            $"{preset}: lista de insumos seleccionados.");
        var material = escenario.Form.InsumosSeleccionados[0] as Material;
        Assert.IsNotNull(material, $"{preset}: el insumo seleccionado es un material real.");
        Assert.AreEqual(SelectorInsumosTemaEscenario.MaterialClave2, material!.Clave,
            $"{preset}: se seleccionó la fila marcada.");
        Assert.AreEqual(0, escenario.Form.CantidadImportada,
            $"{preset}: la selección matriz no importa.");
    }

    private static void AssertColumna(
        DataGridView grid,
        string nombre,
        bool visible,
        float? fill,
        DataGridViewContentAlignment alignment)
    {
        Assert.IsTrue(grid.Columns.Contains(nombre), $"Debe existir la columna '{nombre}'.");
        DataGridViewColumn columna = grid.Columns[nombre]!;
        Assert.AreEqual(visible, columna.Visible, $"Visibilidad de '{nombre}'.");
        if (fill.HasValue)
            Assert.AreEqual(fill.Value, columna.FillWeight, $"Peso de relleno de '{nombre}'.");
        Assert.AreEqual(alignment, columna.DefaultCellStyle.Alignment,
            $"Alineación de '{nombre}'.");
        Assert.IsTrue(columna.ReadOnly, $"'{nombre}' debe ser de sólo lectura.");
    }
}
