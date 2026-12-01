using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.SelectorInsumos;

/// <summary>
/// Issue #241 — tema del selector de insumos sobre el FORMULARIO REAL en los
/// tres presets. Cubre chrome (header, búsqueda, origen, filtros, pie y
/// status), contraste, botones, idempotencia, geometría y la configuración
/// propia de los modos matriz/catálogo.
///
/// El tema es sólo pintura: no debe tocar visibilidad, textos, ítems del combo,
/// valores de los editores ni el estado de búsqueda. Los estilos por fila
/// (acumulada vs no acumulada) tienen su propia prueba de selección.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class SelectorInsumoTemaChromeTests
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
    public void Chrome_TematizaHeaderBusquedaOrigenPieStatusYGrid(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        escenario.AplicarTema();

        AssertColor(paleta.CenterBg, escenario.Form.BackColor, $"{preset}: fondo del formulario.");

        var panelTop = escenario.Campo<Panel>("panelTop");
        AssertColor(paleta.HeaderDark, panelTop.BackColor, $"{preset}: banda de encabezado.");

        var lblTitulo = escenario.Campo<Label>("lblTitulo");
        AssertColor(paleta.OnHeader, lblTitulo.ForeColor, $"{preset}: título del encabezado.");
        SelectorInsumosTemaEscenario.AssertContraste(
            lblTitulo.ForeColor, panelTop.BackColor, 4.5,
            $"{preset}: título sobre el encabezado");

        var lblBuscar = escenario.Campo<Label>("lblBuscar");
        AssertColor(paleta.Ink2, lblBuscar.ForeColor, $"{preset}: rótulo Buscar.");
        var lblProyecto = escenario.Campo<Label>("lblProyecto");
        AssertColor(paleta.Ink2, lblProyecto.ForeColor, $"{preset}: rótulo Origen.");

        var txtBuscar = escenario.Campo<TextBox>("txtBuscar");
        AssertColor(paleta.Surface, txtBuscar.BackColor, $"{preset}: fondo de búsqueda.");
        AssertColor(paleta.Ink, txtBuscar.ForeColor, $"{preset}: texto de búsqueda.");

        var combo = escenario.Campo<ComboBox>("cboProyecto");
        Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle, $"{preset}: el combo Origen debe ser plano.");
        AssertColor(paleta.Surface, combo.BackColor, $"{preset}: fondo del combo Origen.");
        AssertColor(paleta.Ink, combo.ForeColor, $"{preset}: texto del combo Origen.");

        foreach (string nombre in new[] { "rbMOTodos", "rbMOIndividual", "rbMOCuadrillas" })
        {
            var radio = escenario.Campo<RadioButton>(nombre);
            Assert.IsFalse(
                radio.UseVisualStyleBackColor,
                $"{preset}: '{nombre}' debe usar los colores del tema, no el gris nativo.");
            AssertColor(paleta.Surface, radio.BackColor, $"{preset}: fondo de '{nombre}'.");
            AssertColor(paleta.Ink2, radio.ForeColor, $"{preset}: texto de '{nombre}'.");
        }

        var panelBottom = escenario.Campo<Panel>("panelBottom");
        AssertColor(paleta.Surface, panelBottom.BackColor, $"{preset}: tarjeta inferior del selector.");
        Assert.AreEqual(BorderStyle.FixedSingle, panelBottom.BorderStyle,
            $"{preset}: el tema no debe cambiar el borde del pie.");

        var status = escenario.Campo<StatusStrip>("statusStrip");
        AssertColor(paleta.HeaderBg, status.BackColor, $"{preset}: fondo del status.");
        var lblStatus = escenario.Campo<ToolStripStatusLabel>("lblStatus");
        AssertColor(paleta.Muted, lblStatus.ForeColor, $"{preset}: texto del status.");

        var grid = escenario.Campo<DataGridView>("dgvInsumos");
        AssertColor(paleta.Surface, grid.BackgroundColor, $"{preset}: fondo de la rejilla.");
        AssertColor(paleta.GridLine, grid.GridColor, $"{preset}: líneas de la rejilla.");
        Assert.IsFalse(
            grid.EnableHeadersVisualStyles,
            $"{preset}: los encabezados deben usar los colores del tema.");

        DataGridViewCellStyle encabezado = grid.ColumnHeadersDefaultCellStyle;
        AssertColor(paleta.HeaderBg, encabezado.BackColor, $"{preset}: fondo del encabezado de columnas.");
        AssertColor(paleta.Ink, encabezado.ForeColor, $"{preset}: texto del encabezado de columnas.");
        AssertColor(paleta.HeaderBg, encabezado.SelectionBackColor, $"{preset}: selección del encabezado.");
        AssertColor(paleta.Ink, encabezado.SelectionForeColor, $"{preset}: texto seleccionado del encabezado.");
        SelectorInsumosTemaEscenario.AssertContraste(
            encabezado.ForeColor, encabezado.BackColor, 4.5,
            $"{preset}: texto del encabezado de columnas");

        // La selección base NO es un rol del tema en este selector: las filas
        // (acumuladas o no) fijan SystemColors.Highlight + blanco en
        // ApplyAccumulatedState. El tema debe dejar intacto el DefaultCellStyle
        // del grid para no romper esa semántica de contraste.
        DataGridViewCellStyle baseStyle = grid.DefaultCellStyle;
        AssertColor(SystemColors.Highlight, baseStyle.SelectionBackColor,
            $"{preset}: la selección base de la rejilla debe conservar SystemColors.Highlight.");
        AssertColor(SystemColors.HighlightText, baseStyle.SelectionForeColor,
            $"{preset}: el texto de la selección base debe conservar el color de sistema.");
        Assert.AreNotEqual(paleta.SelBg.ToArgb(), baseStyle.SelectionBackColor.ToArgb(),
            $"{preset}: el tema no debe reemplazar la selección semántica por un token de rejilla.");

        Assert.IsTrue(grid.Rows.Count > 0, $"{preset}: el modo matriz debe listar insumos locales.");
        SelectorInsumosTemaEscenario.AssertContraste(
            grid.Rows[0].InheritedStyle.ForeColor, Color.White, 4.5,
            $"{preset}: texto de fila sobre la hoja blanca");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Botones_ConservanAccionesYContrasteTematizado(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        escenario.AplicarTema();

        var btnAceptar = escenario.Campo<Button>("btnAceptar");
        Assert.AreEqual("✓ Agregar", btnAceptar.Text, $"{preset}: el tema no debe cambiar el texto de aceptar.");
        Assert.IsTrue(btnAceptar.Visible, $"{preset}: aceptar debe seguir visible en modo matriz.");
        Assert.AreEqual(0, btnAceptar.FlatAppearance.BorderSize,
            $"{preset}: aceptar es la acción primaria sin borde.");
        AssertColor(paleta.RibbonActive, btnAceptar.BackColor, $"{preset}: fondo de aceptar.");
        AssertColor(paleta.OnBrand, btnAceptar.ForeColor, $"{preset}: texto de aceptar.");
        SelectorInsumosTemaEscenario.AssertContraste(
            btnAceptar.ForeColor, btnAceptar.BackColor, 4.5, $"{preset}: aceptar");

        var btnCancelar = escenario.Campo<Button>("btnCancelar");
        Assert.AreEqual("Cancelar", btnCancelar.Text, $"{preset}: el tema no debe cambiar el texto de cancelar.");
        Assert.AreEqual(1, btnCancelar.FlatAppearance.BorderSize,
            $"{preset}: cancelar es la salida neutral con hairline.");
        AssertColor(paleta.SurfaceBorder, btnCancelar.FlatAppearance.BorderColor,
            $"{preset}: borde de cancelar.");
        AssertColor(paleta.Surface, btnCancelar.BackColor, $"{preset}: fondo de cancelar.");
        SelectorInsumosTemaEscenario.AssertContraste(
            btnCancelar.ForeColor, btnCancelar.BackColor, 4.5, $"{preset}: cancelar");

        var btnNuevo = escenario.Campo<Button>("btnNuevoInsumo");
        Assert.AreEqual("➕ Nuevo", btnNuevo.Text, $"{preset}: el tema no debe cambiar el texto de Nuevo.");
        Assert.IsTrue(btnNuevo.Visible, $"{preset}: Nuevo debe seguir visible en modo matriz.");
        Assert.AreEqual(FlatStyle.Flat, btnNuevo.FlatStyle, $"{preset}: Nuevo debe seguir plano.");
        SelectorInsumosTemaEscenario.AssertContraste(
            btnNuevo.ForeColor, btnNuevo.BackColor, 4.5, $"{preset}: Nuevo");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_EsIdempotenteYNoAcumulaPintados(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);

        escenario.AplicarTema();
        string contratoInicial = escenario.CapturarContratoVisual();
        int pintadosIniciales = escenario.ContarHandlersPaint("panelTop");

        escenario.AplicarTema();
        Assert.AreEqual(
            contratoInicial,
            escenario.CapturarContratoVisual(),
            $"{preset}: reaplicar el tema no debe cambiar el contrato visual.");
        Assert.AreEqual(
            pintadosIniciales,
            escenario.ContarHandlersPaint("panelTop"),
            $"{preset}: reaplicar el tema no debe acumular manejadores Paint.");

        escenario.AplicarTema();
        Assert.AreEqual(
            contratoInicial,
            escenario.CapturarContratoVisual(),
            $"{preset}: una tercera aplicación debe seguir siendo idempotente.");
        Assert.AreEqual(
            pintadosIniciales,
            escenario.ContarHandlersPaint("panelTop"),
            $"{preset}: una tercera aplicación no debe acumular manejadores Paint.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoAlteraLaGeometria(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);

        string geometriaAntes = escenario.CapturarGeometria();
        int filasAntes = escenario.Grid.Rows.Count;

        escenario.AplicarTema();
        escenario.AplicarTema();

        Assert.AreEqual(
            geometriaAntes,
            escenario.CapturarGeometria(),
            $"{preset}: el tema sólo cambia colores; no debe mover ni redimensionar controles.");
        Assert.AreEqual(
            filasAntes,
            escenario.Grid.Rows.Count,
            $"{preset}: el tema no debe alterar el número de filas.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoMatriz_ConservaVisibilidadTituloOrigenYFiltrosTrasTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var material = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);
        AssertarModoMatriz(material, esManoDeObra: false, preset.ToString());
        material.AplicarTema();
        AssertarModoMatriz(material, esManoDeObra: false, $"{preset} tras tema");

        using var manoObra = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.ManoDeObra, modoCatalogo: false);
        AssertarModoMatriz(manoObra, esManoDeObra: true, preset.ToString());
        manoObra.AplicarTema();
        AssertarModoMatriz(manoObra, esManoDeObra: true, $"{preset} tras tema");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoCatalogo_ConservaVisibilidadTituloOrigenYFiltrosTrasTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: true);
        AssertarModoCatalogo(escenario, preset.ToString());
        escenario.AplicarTema();
        AssertarModoCatalogo(escenario, $"{preset} tras tema");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoInterfiereConElEstadoDeBusqueda(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SelectorInsumosTemaEscenario.RequerirTemaDisponible();

        using var escenario = new SelectorInsumosTemaEscenario(
            preset, TipoComponenteMatriz.Material, modoCatalogo: false);

        string textoAntes = escenario.Buscar.Text;
        string? scopeAntes = escenario.LeerScope();
        bool mostrandoAntes = escenario.LeerMostrandoResultados();
        string? statusAntes = escenario.Estado.Text;
        int itemsAntes = escenario.Combo.Items.Count;
        int seleccionadoAntes = escenario.Combo.SelectedIndex;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(textoAntes, escenario.Buscar.Text,
            $"{preset}: el tema no debe escribir en el campo de búsqueda.");
        Assert.AreEqual(scopeAntes, escenario.LeerScope(),
            $"{preset}: el tema no debe cambiar el ámbito de búsqueda.");
        Assert.AreEqual(mostrandoAntes, escenario.LeerMostrandoResultados(),
            $"{preset}: el tema no debe alternar el estado de resultados de búsqueda.");
        Assert.IsNull(escenario.LeerTimerBusqueda(),
            $"{preset}: el tema no debe arrancar el temporizador de búsqueda.");
        Assert.AreEqual(statusAntes, escenario.Estado.Text,
            $"{preset}: el tema no debe reescribir el status.");
        Assert.AreEqual(itemsAntes, escenario.Combo.Items.Count,
            $"{preset}: el tema no debe alterar los ítems del combo Origen.");
        Assert.AreEqual(seleccionadoAntes, escenario.Combo.SelectedIndex,
            $"{preset}: el tema no debe cambiar el origen seleccionado.");
    }

    // ═════════════════════════ Aserciones de modo ═════════════════════════

    private static void AssertarModoMatriz(
        SelectorInsumosTemaEscenario escenario, bool esManoDeObra, string contexto)
    {
        string tipo = esManoDeObra ? "Mano de Obra" : "Material";
        Assert.AreEqual($"Seleccionar {tipo}", escenario.Form.Text,
            $"{contexto}: título de ventana del modo matriz.");
        Assert.AreEqual($"SELECCIONAR {tipo.ToUpperInvariant()}", escenario.Campo<Label>("lblTitulo").Text,
            $"{contexto}: título del encabezado del modo matriz.");
        Assert.AreEqual("✓ Agregar", escenario.Campo<Button>("btnAceptar").Text,
            $"{contexto}: acción del modo matriz.");
        Assert.IsFalse(escenario.Form.ModoCatalogo, $"{contexto}: modo matriz.");

        var cantidad = escenario.Campo<NumericUpDown>("nudCantidad");
        Assert.IsTrue(cantidad.Visible, $"{contexto}: la cantidad debe seguir visible.");
        Assert.AreEqual(2, cantidad.DecimalPlaces, $"{contexto}: precisión de cantidad.");
        Assert.AreEqual(0.01m, cantidad.Minimum, $"{contexto}: mínimo de cantidad.");
        Assert.AreEqual(999999m, cantidad.Maximum, $"{contexto}: máximo de cantidad.");
        Assert.AreEqual(HorizontalAlignment.Right, cantidad.TextAlign,
            $"{contexto}: alineación del editor de cantidad.");
        Assert.IsTrue(escenario.Campo<Label>("lblCantidadLabel").Visible,
            $"{contexto}: rótulo de cantidad visible.");
        Assert.IsTrue(escenario.Campo<Label>("lblUnidad").Visible,
            $"{contexto}: unidad visible.");
        Assert.IsTrue(escenario.Campo<Button>("btnNuevoInsumo").Visible,
            $"{contexto}: Nuevo visible en modo matriz.");

        var panelFiltro = escenario.Campo<Panel>("panelFiltroMO");
        Assert.AreEqual(esManoDeObra, panelFiltro.Visible,
            $"{contexto}: el filtro de mano de obra sólo aplica a ese tipo.");
        Assert.IsTrue(escenario.Campo<RadioButton>("rbMOTodos").Checked,
            $"{contexto}: el filtro debe arrancar en Todos.");

        IReadOnlyList<string> textos = escenario.TextosCombo();
        Assert.IsTrue(textos.Any(t => t.Contains("Todos")),
            $"{contexto}: el modo matriz ofrece el ámbito Todos.");
        Assert.IsTrue(textos.Any(t => t.Contains("Proyecto actual")),
            $"{contexto}: el modo matriz ofrece el proyecto actual.");

        Assert.IsTrue(escenario.Grid.Rows.Count > 0,
            $"{contexto}: el modo matriz debe listar insumos locales.");
        foreach (DataGridViewRow fila in escenario.Grid.Rows)
        {
            Assert.IsInstanceOfType(
                fila.Tag,
                typeof(SOPRO.Application.DTOs.Insumos.SelectableInsumoDto),
                $"{contexto}: las filas locales llevan DTO del selector.");
        }
    }

    private static void AssertarModoCatalogo(
        SelectorInsumosTemaEscenario escenario, string contexto)
    {
        Assert.AreEqual("Importar Material", escenario.Form.Text,
            $"{contexto}: título de ventana del modo catálogo.");
        Assert.AreEqual("IMPORTAR MATERIAL", escenario.Campo<Label>("lblTitulo").Text,
            $"{contexto}: título del encabezado del modo catálogo.");
        Assert.AreEqual("✓ Importar", escenario.Campo<Button>("btnAceptar").Text,
            $"{contexto}: acción del modo catálogo.");
        Assert.IsTrue(escenario.Form.ModoCatalogo, $"{contexto}: modo catálogo.");

        Assert.IsFalse(escenario.Campo<NumericUpDown>("nudCantidad").Visible,
            $"{contexto}: la cantidad no aplica en catálogo.");
        Assert.IsFalse(escenario.Campo<Label>("lblCantidadLabel").Visible,
            $"{contexto}: el rótulo de cantidad no aplica en catálogo.");
        Assert.IsFalse(escenario.Campo<Label>("lblUnidad").Visible,
            $"{contexto}: la unidad no aplica en catálogo.");
        Assert.IsFalse(escenario.Campo<Button>("btnNuevoInsumo").Visible,
            $"{contexto}: no se crean insumos nuevos en catálogo.");
        Assert.IsFalse(escenario.Campo<Panel>("panelFiltroMO").Visible,
            $"{contexto}: el filtro de mano de obra no aplica en catálogo.");

        IReadOnlyList<string> textos = escenario.TextosCombo();
        Assert.IsFalse(textos.Any(t => t.Contains("Proyecto actual")),
            $"{contexto}: el catálogo no ofrece el proyecto actual como origen.");
        Assert.IsFalse(textos.Any(t => t.Contains("Todos")),
            $"{contexto}: el catálogo no ofrece el ámbito que incluye el proyecto actual.");
        Assert.IsTrue(textos.Any(t => t.Contains("Recientes")),
            $"{contexto}: el catálogo ofrece recientes.");
        Assert.IsTrue(textos.Any(t => t.Contains("Favoritos")),
            $"{contexto}: el catálogo ofrece favoritos.");
        Assert.IsTrue(textos.Any(t => t.Contains("Examinar archivo")),
            $"{contexto}: el catálogo conserva el examinar archivo.");

        Assert.AreEqual(0, escenario.Grid.Rows.Count,
            $"{contexto}: sin fuente externa el catálogo inicia vacío.");
        Assert.AreEqual(0, escenario.Form.CantidadImportada,
            $"{contexto}: no hay importación previa.");
    }

    private static void AssertColor(Color esperado, Color actual, string mensaje)
        => Assert.AreEqual(esperado.ToArgb(), actual.ToArgb(), mensaje);
}
