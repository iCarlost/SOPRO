using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Presupuesto;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #251 — tema del diálogo <see cref="SOPRO.WinForms.Forms.FormImportarPresupuestoExcel"/>
/// en los tres presets (Azul claro, Grafito claro y Verde claro).
///
/// El diálogo se construye directamente con su constructor real, sin
/// <c>Show</c>/<c>ShowDialog</c>, sin archivos Excel, sin servicio de
/// importación y sin persistencia. La vista previa se alimenta con un
/// <see cref="DataTable"/> en memoria y el grid de agrupadores con DTOs
/// enlazados a su <see cref="BindingSource"/>; nunca se pulsa un botón ni se
/// abre un <c>OpenFileDialog</c>.
///
/// El tema es SOLO pintura: debe aplicarse al final del constructor, ser
/// idempotente y no alterar geometría, fuentes, textos, visibilidad, estado
/// funcional (<c>FilasImportadas</c>, casilla de encabezado, mapeos, grids,
/// panel de agrupadores oculto, <c>DialogResult</c> y botones) ni datos.
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso durante la construcción.
public class FormImportarPresupuestoExcelTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de importación de presupuesto construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaElContenidoInicial(string presetId)
    {
        FormImportarPresupuestoExcelTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormImportarPresupuestoExcelTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = presetId;

        AssertarTema(escenario, paleta, contexto);
        AssertarContenidoInicial(escenario, contexto);

        Assert.IsFalse(escenario.Formulario.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Formulario.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
        Assert.IsFalse(
            System.Windows.Forms.Application.OpenForms.Cast<Form>().Contains(escenario.Formulario),
            $"{contexto}: el formulario no entra en OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotenteYNoAlteraEstructuraNiEstadoFuncional(string presetId)
    {
        FormImportarPresupuestoExcelTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormImportarPresupuestoExcelTemaEscenario(preset);
        string contexto = presetId;

        DataTable tabla = escenario.SembrarVistaPrevia();
        IReadOnlyList<BudgetExcelImportRowDto> agrupadores = escenario.SembrarAgrupadores();
        escenario.SembrarEstadoFuncional();

        DataGridView preview = escenario.DgvPreview;
        DataGridView gridAgrupadores = escenario.DgvAgrupadores;
        Button importar = escenario.BtnImportar;
        Button cancelar = escenario.BtnCancelar;
        List<string> ventanasAntes = FormImportarPresupuestoExcelTemaEscenario.CapturarVentanas();

        string visualAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        string funcionalAntes = escenario.CapturarEstadoFuncional();

        int clics = 0;
        int cambiosCasilla = 0;
        int cambiosIndice = 0;
        int cambiosTexto = 0;
        int cambiosEnlace = 0;

        foreach (Button boton in escenario.Botones)
            boton.Click += (_, __) => clics++;

        escenario.ChkPrimeraFila.CheckedChanged += (_, __) => cambiosCasilla++;
        escenario.CmbHojas.SelectedIndexChanged += (_, __) => cambiosIndice++;

        foreach (ComboBox combo in escenario.CombosMapeo)
            combo.SelectedIndexChanged += (_, __) => cambiosIndice++;

        escenario.TxtRutaArchivo.TextChanged += (_, __) => cambiosTexto++;
        preview.DataSourceChanged += (_, __) => cambiosEnlace++;
        gridAgrupadores.DataSourceChanged += (_, __) => cambiosEnlace++;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(visualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes, textos y estados nativos quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: no se mueven controles ni cambian textos, fuentes, tamaños, tabulación, columnas ni filas.");
        Assert.AreEqual(funcionalAntes, escenario.CapturarEstadoFuncional(),
            $"{contexto}: filas importadas, casilla, mapeos, hoja/ruta, panel oculto, botones y datos quedan idénticos.");
        CollectionAssert.AreEquivalent(ventanasAntes, FormImportarPresupuestoExcelTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");

        Assert.AreEqual(0, clics,
            $"{contexto}: el tema no dispara clics (ni manejadores con MessageBox).");
        Assert.AreEqual(0, cambiosCasilla,
            $"{contexto}: el tema no dispara CheckedChanged.");
        Assert.AreEqual(0, cambiosIndice,
            $"{contexto}: el tema no dispara SelectedIndexChanged.");
        Assert.AreEqual(0, cambiosTexto,
            $"{contexto}: el tema no dispara TextChanged.");
        Assert.AreEqual(0, cambiosEnlace,
            $"{contexto}: el tema no cambia el DataSource de los grids.");

        Assert.AreSame(tabla, preview.DataSource,
            $"{contexto}: la vista previa conserva el DataTable enlazado.");
        Assert.AreEqual(3, preview.Rows.Count,
            $"{contexto}: el tema no descarta las filas de la vista previa.");
        Assert.AreEqual(2, gridAgrupadores.Rows.Count,
            $"{contexto}: el tema no descarta los agrupadores enlazados.");
        Assert.AreEqual(2, escenario.Formulario.FilasImportadas.Count,
            $"{contexto}: el tema no vacía FilasImportadas ({agrupadores.Count} agrupadores sembrados).");
        Assert.IsFalse(escenario.PanelAgrupadores.Visible,
            $"{contexto}: el panel de agrupadores sigue oculto en la reaplicación.");
        Assert.AreEqual(DialogResult.None, escenario.Formulario.DialogResult,
            $"{contexto}: reaplicar el tema no cierra el diálogo con un resultado.");
        Assert.AreEqual(DialogResult.None, importar.DialogResult,
            $"{contexto}: Importar conserva DialogResult.None.");
        Assert.AreEqual(DialogResult.None, cancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.None (su Click decide el resultado).");
        Assert.IsFalse(escenario.Formulario.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void VistaPreviaDinamica_ColumnasYValoresDelDataTablePersistenConElTema(string presetId)
    {
        FormImportarPresupuestoExcelTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormImportarPresupuestoExcelTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = presetId;

        DataTable tabla = escenario.SembrarVistaPrevia();
        DataGridView grid = escenario.DgvPreview;

        Assert.IsTrue(grid.AutoGenerateColumns,
            $"{contexto}: la vista previa mantiene la generación automática de columnas.");
        Assert.AreEqual(5, grid.Columns.Count,
            $"{contexto}: el DataTable en memoria genera una columna por campo.");
        CollectionAssert.AreEqual(
            new[] { "Clave", "Descripción", "Unidad", "Cantidad", "Tipo" },
            grid.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToArray(),
            $"{contexto}: los encabezados provienen del DataTable, no de un archivo.");
        Assert.AreEqual(3, grid.Rows.Count,
            $"{contexto}: las tres filas del DataTable están en el grid.");

        string datosAntes = SerializarFilasGrid(grid);
        string columnasAntes = SerializarColumnas(grid);

        escenario.AplicarTemaDosVeces();

        Assert.AreSame(tabla, grid.DataSource,
            $"{contexto}: el tema no reemplaza el DataSource de la vista previa.");
        Assert.AreEqual(5, grid.Columns.Count,
            $"{contexto}: reaplicar el tema no agrega ni quita columnas generadas.");
        Assert.AreEqual(datosAntes, SerializarFilasGrid(grid),
            $"{contexto}: reaplicar el tema no altera los valores de vista previa.");
        Assert.AreEqual(columnasAntes, SerializarColumnas(grid),
            $"{contexto}: reaplicar el tema no altera nombres, encabezados ni tipos de columna.");
        Assert.IsTrue(grid.ReadOnly,
            $"{contexto}: la vista previa sigue siendo de sólo lectura.");
        Assert.IsFalse(grid.AllowUserToAddRows,
            $"{contexto}: la vista previa no habilita alta de filas.");
        Assert.IsFalse(grid.AllowUserToDeleteRows,
            $"{contexto}: la vista previa no habilita borrado de filas.");

        AssertarTemaGrid(grid, paleta, $"{contexto}/vista-previa");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GridAgrupadores_ColumnasEstaticasYComboConservanEstiloYValores(string presetId)
    {
        FormImportarPresupuestoExcelTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormImportarPresupuestoExcelTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = presetId;

        IReadOnlyList<BudgetExcelImportRowDto> filas = escenario.SembrarAgrupadores();
        DataGridView grid = escenario.DgvAgrupadores;
        DataGridViewColumn[] columnasAntes = grid.Columns.Cast<DataGridViewColumn>().ToArray();

        Assert.AreEqual(4, grid.Columns.Count,
            $"{contexto}: el grid de agrupadores conserva sus cuatro columnas.");
        CollectionAssert.AreEqual(
            new[] { "colFila", "colClaveAgr", "colDescAgr", "colTipoFinal" },
            columnasAntes.Select(c => c.Name).ToArray(),
            $"{contexto}: las columnas estáticas no cambian de nombre.");

        var combo = columnasAntes[3] as DataGridViewComboBoxColumn;
        Assert.IsNotNull(combo,
            $"{contexto}: la columna Tipo es un combo.");
        Assert.AreEqual(FlatStyle.Flat, combo!.FlatStyle,
            $"{contexto}: la columna combo conserva su estilo plano.");
        Assert.AreEqual(6, combo.Items.Count,
            $"{contexto}: el combo conserva sus seis opciones de tipo.");
        CollectionAssert.AreEqual(
            new[] { "No importar", "Capitulo", "Subcapitulo", "Nivel 1", "Nivel 2", "Nivel 3" },
            combo.Items.Cast<object>().Select(i => i.ToString()).ToArray(),
            $"{contexto}: las opciones del combo de tipo no cambian.");

        string datosAntes = SerializarFilasGrid(grid);
        string columnasAntesFirma = SerializarColumnas(grid);

        Assert.AreEqual(2, grid.Rows.Count,
            $"{contexto}: los agrupadores sembrados se muestran en el grid.");
        Assert.AreEqual(2, filas.Count,
            $"{contexto}: el escenario sembró dos agrupadores.");

        escenario.AplicarTemaDosVeces();

        CollectionAssert.AreEqual(columnasAntes, grid.Columns.Cast<DataGridViewColumn>().ToArray(),
            $"{contexto}: reaplicar el tema no recrea las columnas.");
        Assert.AreEqual(columnasAntesFirma, SerializarColumnas(grid),
            $"{contexto}: reaplicar el tema conserva encabezados, anchos, sólo-lectura y tipos.");
        Assert.AreEqual(datosAntes, SerializarFilasGrid(grid),
            $"{contexto}: reaplicar el tema no altera los valores de los agrupadores.");
        Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle,
            $"{contexto}: reaplicar el tema conserva el combo plano.");
        Assert.AreEqual(6, combo.Items.Count,
            $"{contexto}: reaplicar el tema no altera las opciones del combo.");
        Assert.IsFalse(escenario.PanelAgrupadores.Visible,
            $"{contexto}: el panel de agrupadores sigue oculto.");

        AssertarTemaGrid(grid, paleta, $"{contexto}/agrupadores");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoAbreVentanasYRestauraLaPaletaGlobal(string presetId)
    {
        FormImportarPresupuestoExcelTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        List<string> ventanasAntes = FormImportarPresupuestoExcelTemaEscenario.CapturarVentanas();
        string contexto = presetId;

        var escenario = new FormImportarPresupuestoExcelTemaEscenario(preset);
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.IsFalse(escenario.Formulario.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormImportarPresupuestoExcelTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas ni diálogos de archivo.");

            int clics = 0;
            foreach (Button boton in escenario.Botones)
                boton.Click += (_, __) => clics++;

            escenario.AplicarTemaDosVeces();

            CollectionAssert.AreEquivalent(ventanasAntes,
                FormImportarPresupuestoExcelTemaEscenario.CapturarVentanas(),
                $"{contexto}: tematizar no abre ventanas ni diálogos de archivo.");
            Assert.AreEqual(0, clics,
                $"{contexto}: tematizar no dispara los manejadores de clic (MessageBox).");
            Assert.IsFalse(escenario.Formulario.IsDisposed,
                $"{contexto}: tematizar no cierra el diálogo.");
            Assert.AreEqual(DialogResult.None, escenario.Formulario.DialogResult,
                $"{contexto}: tematizar no cierra el diálogo con un resultado.");
        }
        finally
        {
            escenario.Dispose();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            $"{contexto}: el escenario restaura la paleta global previa.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarTema(
        FormImportarPresupuestoExcelTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Formulario.BackColor.ToArgb(),
            $"{contexto}: el fondo del diálogo es CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Split.Panel1.BackColor.ToArgb(),
            $"{contexto}: la mitad de la vista previa usa CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Split.Panel2.BackColor.ToArgb(),
            $"{contexto}: la mitad del mapeo usa CenterBg.");

        // Encabezado y título.
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.PanelTop.BackColor.ToArgb(),
            $"{contexto}: la banda de encabezado usa HeaderDark.");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), escenario.LblTitulo.ForeColor.ToArgb(),
            $"{contexto}: el título usa OnHeader.");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            escenario.LblTitulo.ForeColor, escenario.PanelTop.BackColor, 4.5,
            $"{contexto}: título sobre la banda de encabezado");

        // Superficies de las bandas y de los rótulos.
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.PanelArchivo.BackColor.ToArgb(),
            $"{contexto}: la banda de archivo usa Surface.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.PanelMapeo.BackColor.ToArgb(),
            $"{contexto}: el panel de mapeo usa CenterBg.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.PanelAgrupadores.BackColor.ToArgb(),
            $"{contexto}: la tarjeta de agrupadores usa Surface.");

        foreach (Label rotulo in new[]
                 {
                     escenario.LblArchivo, escenario.LblHoja, escenario.LblClave,
                     escenario.LblDescripcion, escenario.LblUnidad, escenario.LblCantidad,
                     escenario.LblTipo,
                 })
        {
            Assert.AreEqual(paleta.Ink2.ToArgb(), rotulo.ForeColor.ToArgb(),
                $"{contexto}: el rótulo '{rotulo.Text}' usa Ink2.");
            FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
                rotulo.ForeColor,
                FormImportarPresupuestoExcelTemaEscenario.FondoEfectivo(rotulo),
                4.5,
                $"{contexto}: rótulo '{rotulo.Text}'");
        }

        foreach (Label ayuda in new[] { escenario.LblAyuda, escenario.LblAgrupadores })
        {
            Assert.AreEqual(paleta.Muted.ToArgb(), ayuda.ForeColor.ToArgb(),
                $"{contexto}: el texto de ayuda '{ayuda.Name}' usa Muted.");
            FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
                ayuda.ForeColor,
                FormImportarPresupuestoExcelTemaEscenario.FondoEfectivo(ayuda),
                4.5,
                $"{contexto}: ayuda '{ayuda.Name}'");
        }

        // Campos de captura: superficie del tema con tinta de dato.
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.TxtRutaArchivo.BackColor.ToArgb(),
            $"{contexto}: la ruta usa Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.TxtRutaArchivo.ForeColor.ToArgb(),
            $"{contexto}: la ruta usa Ink2.");

        foreach (ComboBox combo in new[] { escenario.CmbHojas }.Concat(escenario.CombosMapeo))
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
                $"{contexto}: el selector '{combo.Name}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), combo.ForeColor.ToArgb(),
                $"{contexto}: el selector '{combo.Name}' usa Ink.");
        }

        // Casilla de encabezado: releva su fondo a la banda y usa tinta secundaria.
        Assert.IsFalse(escenario.ChkPrimeraFila.UseVisualStyleBackColor,
            $"{contexto}: la casilla de encabezado releva su BackColor al tema.");
        Assert.AreEqual(paleta.Surface.ToArgb(),
            FormImportarPresupuestoExcelTemaEscenario.FondoEfectivo(escenario.ChkPrimeraFila).ToArgb(),
            $"{contexto}: la casilla de encabezado se apoya en la superficie.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.ChkPrimeraFila.ForeColor.ToArgb(),
            $"{contexto}: la casilla de encabezado usa Ink2.");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            escenario.ChkPrimeraFila.ForeColor,
            FormImportarPresupuestoExcelTemaEscenario.FondoEfectivo(escenario.ChkPrimeraFila),
            4.5,
            $"{contexto}: casilla de encabezado");

        // Barra de estado.
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), escenario.StatusStrip.BackColor.ToArgb(),
            $"{contexto}: la barra de estado usa HeaderBg.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.LblStatus.ForeColor.ToArgb(),
            $"{contexto}: el texto de estado usa Muted.");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            escenario.LblStatus.ForeColor, escenario.StatusStrip.BackColor, 4.5,
            $"{contexto}: texto de estado sobre la barra");

        AssertarBotones(escenario, paleta, contexto);
        AssertarTemaGrid(escenario.DgvPreview, paleta, $"{contexto}/vista-previa");
        AssertarTemaGrid(escenario.DgvAgrupadores, paleta, $"{contexto}/agrupadores");
    }

    private static void AssertarBotones(
        FormImportarPresupuestoExcelTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Button importar = escenario.BtnImportar;
        Assert.AreEqual(FlatStyle.Flat, importar.FlatStyle,
            $"{contexto}: Importar es plano.");
        Assert.IsFalse(importar.UseVisualStyleBackColor,
            $"{contexto}: Importar releva su BackColor al tema.");
        Assert.AreEqual(0, importar.FlatAppearance.BorderSize,
            $"{contexto}: Importar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), importar.ForeColor.ToArgb(),
            $"{contexto}: Importar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), importar.BackColor.ToArgb(),
            $"{contexto}: Importar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            importar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Importar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            importar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Importar.");

        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            importar.ForeColor, importar.BackColor, 4.5,
            $"{contexto}: texto de Importar");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5,
            $"{contexto}: primario en hover");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5,
            $"{contexto}: primario presionado");

        foreach (Button secundario in new[]
                 {
                     escenario.BtnExaminar, escenario.BtnRecargar, escenario.BtnCancelar,
                 })
        {
            Assert.AreEqual(FlatStyle.Flat, secundario.FlatStyle,
                $"{contexto}: '{secundario.Text}' es secundario plano.");
            Assert.IsFalse(secundario.UseVisualStyleBackColor,
                $"{contexto}: '{secundario.Text}' releva su BackColor al tema.");
            Assert.AreEqual(1, secundario.FlatAppearance.BorderSize,
                $"{contexto}: '{secundario.Text}' lleva hairline neutral.");
            Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
                secundario.FlatAppearance.BorderColor.ToArgb(),
                $"{contexto}: borde neutral de '{secundario.Text}'.");
            Assert.AreEqual(paleta.Surface.ToArgb(), secundario.BackColor.ToArgb(),
                $"{contexto}: '{secundario.Text}' usa Surface.");
            CollectionAssert.Contains(
                new[] { paleta.Ink2.ToArgb(), paleta.Muted.ToArgb() },
                secundario.ForeColor.ToArgb(),
                $"{contexto}: '{secundario.Text}' usa una tinta secundaria del tema.");
            Assert.AreEqual(paleta.HoverBg.ToArgb(),
                secundario.FlatAppearance.MouseOverBackColor.ToArgb(),
                $"{contexto}: hover de '{secundario.Text}'.");
            Assert.AreEqual(paleta.SelBg.ToArgb(),
                secundario.FlatAppearance.MouseDownBackColor.ToArgb(),
                $"{contexto}: presionado de '{secundario.Text}'.");

            FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
                secundario.ForeColor, secundario.BackColor, 4.5,
                $"{contexto}: texto de '{secundario.Text}'");
            FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
                secundario.ForeColor, paleta.HoverBg, 4.5,
                $"{contexto}: '{secundario.Text}' en hover");
            FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
                secundario.ForeColor, paleta.SelBg, 4.5,
                $"{contexto}: '{secundario.Text}' presionado");
        }

        Assert.AreNotEqual(importar.BackColor.ToArgb(), escenario.BtnCancelar.BackColor.ToArgb(),
            $"{contexto}: primario y neutral no comparten relleno.");
    }

    private static void AssertarTemaGrid(DataGridView grid, SoproTemaPaleta paleta, string contexto)
    {
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{contexto}: el fondo del grid es Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{contexto}: las líneas del grid usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{contexto}: el grid desactiva los estilos visuales nativos del encabezado.");

        DataGridViewCellStyle encabezado = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.BackColor.ToArgb(),
            $"{contexto}: el encabezado usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.ForeColor.ToArgb(),
            $"{contexto}: el encabezado usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.SelectionBackColor.ToArgb(),
            $"{contexto}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.SelectionForeColor.ToArgb(),
            $"{contexto}: el encabezado seleccionado conserva Ink.");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            encabezado.ForeColor, encabezado.BackColor, 4.5,
            $"{contexto}: encabezado de columna");

        DataGridViewCellStyle cuerpo = grid.DefaultCellStyle;
        Assert.AreEqual(paleta.Surface.ToArgb(), cuerpo.BackColor.ToArgb(),
            $"{contexto}: las celdas usan Surface.");
        CollectionAssert.Contains(
            new[] { paleta.Ink.ToArgb(), paleta.Ink2.ToArgb() },
            cuerpo.ForeColor.ToArgb(),
            $"{contexto}: las celdas usan tinta del tema.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), cuerpo.SelectionBackColor.ToArgb(),
            $"{contexto}: la selección usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), cuerpo.SelectionForeColor.ToArgb(),
            $"{contexto}: la selección usa OnSelection.");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            cuerpo.ForeColor, cuerpo.BackColor, 4.5,
            $"{contexto}: texto de celda");
        FormImportarPresupuestoExcelTemaEscenario.AssertarContraste(
            cuerpo.SelectionForeColor, cuerpo.SelectionBackColor, 4.5,
            $"{contexto}: texto seleccionado");

        DataGridViewCellStyle alternas = grid.AlternatingRowsDefaultCellStyle;
        if (!alternas.BackColor.IsEmpty)
        {
            Assert.AreEqual(paleta.RowAlt.ToArgb(), alternas.BackColor.ToArgb(),
                $"{contexto}: las filas alternas usan RowAlt.");
        }

        Assert.AreEqual(paleta.SelBg.ToArgb(), alternas.SelectionBackColor.ToArgb(),
            $"{contexto}: la selección de filas alternas usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), alternas.SelectionForeColor.ToArgb(),
            $"{contexto}: la selección de filas alternas usa OnSelection.");
    }

    private static void AssertarContenidoInicial(
        FormImportarPresupuestoExcelTemaEscenario escenario,
        string contexto)
    {
        Form formulario = escenario.Formulario;

        Assert.AreEqual("Importar presupuesto desde Excel", formulario.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(9F, formulario.Font.Size,
            $"{contexto}: la fuente base del diálogo conserva 9pt.");
        Assert.AreEqual(FormStartPosition.CenterParent, formulario.StartPosition,
            $"{contexto}: el diálogo conserva su posición relativa al padre.");
        Assert.IsFalse(formulario.MinimizeBox,
            $"{contexto}: el diálogo no se minimiza.");
        Assert.AreEqual(DialogResult.None, formulario.DialogResult,
            $"{contexto}: el diálogo conserva DialogResult.None.");
        Assert.IsNull(formulario.AcceptButton,
            $"{contexto}: el diálogo no fija AcceptButton.");
        Assert.IsNull(formulario.CancelButton,
            $"{contexto}: el diálogo no fija CancelButton.");

        Assert.AreEqual("Importar presupuesto desde Excel", escenario.LblTitulo.Text,
            $"{contexto}: el rótulo del encabezado no cambia.");
        Assert.AreEqual(16F, escenario.LblTitulo.Font.Size,
            $"{contexto}: el título conserva 16pt.");
        Assert.IsTrue(escenario.LblTitulo.Font.Bold,
            $"{contexto}: el título conserva su negrita.");

        Assert.AreEqual(0, escenario.Formulario.FilasImportadas.Count,
            $"{contexto}: no hay filas importadas antes de elegir un archivo.");
        Assert.IsTrue(escenario.ChkPrimeraFila.Checked,
            $"{contexto}: la casilla de encabezado viene marcada.");
        Assert.IsFalse(escenario.PanelAgrupadores.Visible,
            $"{contexto}: el panel de agrupadores viene oculto.");
        Assert.AreEqual(string.Empty, escenario.TxtRutaArchivo.Text,
            $"{contexto}: la ruta de archivo viene vacía.");
        Assert.AreEqual(0, escenario.CmbHojas.Items.Count,
            $"{contexto}: no hay hojas cargadas.");
        Assert.IsTrue(escenario.CombosMapeo.All(combo => combo.Items.Count == 0),
            $"{contexto}: los mapeos vienen vacíos.");

        Assert.IsTrue(escenario.DgvPreview.AutoGenerateColumns,
            $"{contexto}: la vista previa genera columnas desde el origen de datos.");
        Assert.IsTrue(escenario.DgvPreview.ReadOnly,
            $"{contexto}: la vista previa es de sólo lectura.");
        Assert.IsFalse(escenario.DgvPreview.AllowUserToAddRows,
            $"{contexto}: la vista previa no permite agregar filas.");
        Assert.IsFalse(escenario.DgvPreview.AllowUserToDeleteRows,
            $"{contexto}: la vista previa no permite borrar filas.");
        Assert.AreEqual(DataGridViewSelectionMode.FullRowSelect, escenario.DgvPreview.SelectionMode,
            $"{contexto}: la vista previa selecciona fila completa.");
        Assert.IsFalse(escenario.DgvPreview.MultiSelect,
            $"{contexto}: la vista previa no permite multiselección.");

        Assert.IsFalse(escenario.DgvAgrupadores.AutoGenerateColumns,
            $"{contexto}: el grid de agrupadores usa columnas estáticas.");
        Assert.IsFalse(escenario.DgvAgrupadores.RowHeadersVisible,
            $"{contexto}: el grid de agrupadores no muestra encabezados de fila.");
        Assert.AreEqual(4, escenario.DgvAgrupadores.Columns.Count,
            $"{contexto}: el grid de agrupadores tiene cuatro columnas.");
        Assert.IsNotNull(escenario.DgvAgrupadores.DataSource as BindingSource,
            $"{contexto}: el grid de agrupadores conserva su BindingSource.");

        Assert.AreEqual("Importar", escenario.BtnImportar.Text,
            $"{contexto}: el botón primario se rotula Importar.");
        Assert.AreEqual("Cancelar", escenario.BtnCancelar.Text,
            $"{contexto}: el botón de salida se rotula Cancelar.");
        Assert.AreEqual("Examinar", escenario.BtnExaminar.Text,
            $"{contexto}: el botón de archivo se rotula Examinar.");
        Assert.AreEqual("Recargar", escenario.BtnRecargar.Text,
            $"{contexto}: el botón de recarga se rotula Recargar.");
        Assert.AreEqual("Listo", escenario.LblStatus.Text,
            $"{contexto}: el estado inicial es Listo.");
        Assert.IsTrue(escenario.Botones.All(boton => boton.DialogResult == DialogResult.None),
            $"{contexto}: ningún botón fija DialogResult por sí mismo.");
        Assert.IsTrue(escenario.Botones.All(boton => boton.Enabled),
            $"{contexto}: los botones están habilitados.");
    }

    private static string SerializarFilasGrid(DataGridView grid)
        => string.Join(
            ";",
            grid.Rows.Cast<DataGridViewRow>().Select(fila =>
                $"{fila.Index}:{string.Join(",", fila.Cells.Cast<DataGridViewCell>()
                    .Select(celda => celda.Value?.ToString() ?? string.Empty))}"));

    private static string SerializarColumnas(DataGridView grid)
        => string.Join(
            ";",
            grid.Columns.Cast<DataGridViewColumn>().Select(columna =>
            {
                string combo = columna is DataGridViewComboBoxColumn c
                    ? $"{c.FlatStyle}|{string.Join(",", c.Items.Cast<object>().Select(i => i.ToString()))}"
                    : string.Empty;
                return $"{columna.Name}|{columna.Index}|{columna.DisplayIndex}|{columna.Width}" +
                       $"|{columna.Visible}|{columna.ReadOnly}|{columna.Frozen}" +
                       $"|{columna.HeaderText}|{columna.SortMode}|{columna.AutoSizeMode}" +
                       $"|{columna.GetType().FullName}|{combo}";
            }));

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }
}
