using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Programacion.Insumos;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services.Reporting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Models;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Issue #225 — tema de <see cref="FormProgramaInsumos"/> sobre el formulario
/// vivo en los tres presets. El Load NO se ejecuta (no hay Show): el chrome lo
/// aplica el constructor y el grid se reconstruye con las costuras privadas
/// reales (<c>ConstruirGrid</c> + <c>AplicarConfiguracionColumnas</c>) sobre un
/// DTO sintético.
///
/// El tema es SOLO pintura: no toca la configuración de columnas (Visible,
/// ancho, orden, HeaderText, Tag, fuente, alineación, wrap), ni el cuerpo
/// (<c>DefaultCellStyle</c>), ni los overlays/roles persistidos, ni el Gantt
/// (<c>VisualSettings</c>, layout JSON, splitter), ni la base. La paleta es
/// GLOBAL al proceso: la clase está marcada [DoNotParallelize] y cada
/// escenario restaura el preset y el proyecto global de <see cref="FormatoHelper"/>.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormProgramaInsumosTemaTests
{
    private static readonly string[] ColumnasFijas =
    {
        "colClave",
        "colDescripcion",
        "colUnidad",
        "colInicio",
        "colTermino",
        "colDondeSeUsa",
        "colPU",
        "colTotal",
        "colImporteTotal",
    };

    private static readonly string[] ColumnasPeriodo =
    {
        "per_501",
        "acu_501",
        "imp_501",
        "iacu_501",
        "per_502",
        "acu_502",
        "imp_502",
        "iacu_502",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Programa de Insumos construyen controles WinForms y deben correr en STA.");
    }

    // ═════════════════════════ Chrome, hosts y toolbars ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYHosts_ConCadaPreset_UsanLaPaletaYConservanLosFiltros(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaInsumosTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.PrepararFiltrosSeleccion();
        string tipoSeleccionado = escenario.ComboTipo.ComboBox.SelectedItem!.ToString()!;
        string vistaSeleccionada = escenario.ComboVista.ComboBox.SelectedItem!.ToString()!;
        int tipoItems = escenario.ComboTipo.ComboBox.Items.Count;
        int vistaItems = escenario.ComboVista.ComboBox.Items.Count;

        int cambiosTipo = 0;
        int cambiosVista = 0;
        escenario.ComboTipo.ComboBox.SelectedIndexChanged += (_, __) => cambiosTipo++;
        escenario.ComboVista.ComboBox.SelectedIndexChanged += (_, __) => cambiosVista++;

        string tituloAntes = escenario.CapturarTitulo();
        string ganttAntes = escenario.CapturarGantt();
        string baseAntes = escenario.CapturarBase();
        string solicitudesAntes = escenario.CapturarSolicitudesDiferidas();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{presetId}: el fondo central del formulario es CenterBg.");

        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.PanelTop.BackColor.ToArgb(),
            $"{presetId}: la banda del título usa HeaderDark.");
        Assert.AreEqual(Color.Transparent.ToArgb(), escenario.LblSubtitulo.BackColor.ToArgb(),
            $"{presetId}: el subtítulo es transparente sobre el header.");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), escenario.LblSubtitulo.ForeColor.ToArgb(),
            $"{presetId}: el subtítulo usa SubtitleText.");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), escenario.LblResumen.ForeColor.ToArgb(),
            $"{presetId}: el resumen usa SubtitleText.");

        Assert.AreEqual(paleta.HeaderBg.ToArgb(), escenario.Status.BackColor.ToArgb(),
            $"{presetId}: la barra de estado usa la banda de encabezado de rejilla.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Status.ForeColor.ToArgb(),
            $"{presetId}: la barra de estado usa texto apagado.");
        Assert.AreEqual("RendererStatusInsumos", escenario.Status.Renderer?.GetType().Name,
            $"{presetId}: la barra de estado usa el renderer plano del módulo.");
        var estado = (ToolStripStatusLabel)escenario.Status.Items["lblEstado"]!;
        Assert.AreEqual(paleta.Muted.ToArgb(), estado.ForeColor.ToArgb(),
            $"{presetId}: el estado usa Muted.");

        // Dos hosts: header y toolbar; ambos capturaron el aire tematizado.
        var hosts = escenario.Form.Controls.OfType<ChromeFlotanteHost>().ToList();
        Assert.AreEqual(2, hosts.Count, $"{presetId}: el tema conserva exactamente dos hosts.");
        var headerHost = hosts.Single(h => h.Name == "panelTopHost");
        var toolbarHost = hosts.Single(h => h.Name == "toolStripTopHost");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), headerHost.BackColor.ToArgb(),
            $"{presetId}: el host del header captura CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), toolbarHost.BackColor.ToArgb(),
            $"{presetId}: el host de la toolbar captura CenterBg.");
        Assert.AreSame(escenario.PanelTop, headerHost.Superficie,
            $"{presetId}: el host del header aloja panelTop.");
        Assert.AreSame(escenario.Toolbar, toolbarHost.Superficie,
            $"{presetId}: el host de la toolbar aloja toolStripTop.");
        Assert.AreSame(escenario.Form, headerHost.Parent,
            $"{presetId}: el host del header vive en el formulario.");
        Assert.AreSame(escenario.Form, toolbarHost.Parent,
            $"{presetId}: el host de la toolbar vive en el formulario.");

        // Toolbar: banda secundaria, renderer propio, rótulos y comandos.
        Assert.AreEqual(paleta.SecondaryBg.ToArgb(), escenario.Toolbar.BackColor.ToArgb(),
            $"{presetId}: la toolbar usa SecondaryBg.");
        Assert.AreEqual("RendererToolbarInsumos", escenario.Toolbar.Renderer?.GetType().Name,
            $"{presetId}: la toolbar usa el renderer del módulo.");

        var etiquetas = escenario.Toolbar.Items.OfType<ToolStripLabel>().ToList();
        Assert.AreEqual(2, etiquetas.Count, $"{presetId}: se conservan los dos rótulos de filtro.");
        Assert.IsTrue(etiquetas.All(e => e.ForeColor.ToArgb() == paleta.Muted.ToArgb()),
            $"{presetId}: los rótulos de filtro usan Muted.");

        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Toolbar.Items["btnRecargar"]!.ForeColor.ToArgb(),
            $"{presetId}: 'Recargar' usa tinta plena.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Toolbar.Items["btnConfigColumnas"]!.ForeColor.ToArgb(),
            $"{presetId}: 'Columnas' usa tinta plena.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Toolbar.Items["btnCerrar"]!.ForeColor.ToArgb(),
            $"{presetId}: 'Cerrar' no compite con los comandos.");

        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.ComboTipo.ComboBox.BackColor.ToArgb(),
            $"{presetId}: el selector de tipo usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.ComboTipo.ComboBox.ForeColor.ToArgb(),
            $"{presetId}: el selector de tipo usa Ink.");
        Assert.AreEqual(FlatStyle.Flat, escenario.ComboTipo.ComboBox.FlatStyle,
            $"{presetId}: el selector de tipo pierde el estilo nativo.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.ComboVista.ComboBox.BackColor.ToArgb(),
            $"{presetId}: el selector de vista usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.ComboVista.ComboBox.ForeColor.ToArgb(),
            $"{presetId}: el selector de vista usa Ink.");
        Assert.AreEqual(FlatStyle.Flat, escenario.ComboVista.ComboBox.FlatStyle,
            $"{presetId}: el selector de vista pierde el estilo nativo.");

        // El tema repinta los controles, pero NUNCA toca Items ni selección.
        Assert.AreEqual(tipoItems, escenario.ComboTipo.ComboBox.Items.Count,
            $"{presetId}: el tema no altera los items del tipo.");
        Assert.AreEqual(vistaItems, escenario.ComboVista.ComboBox.Items.Count,
            $"{presetId}: el tema no altera los items de la vista.");
        Assert.AreEqual(tipoSeleccionado, escenario.ComboTipo.ComboBox.SelectedItem!.ToString(),
            $"{presetId}: el tema conserva la selección del tipo.");
        Assert.AreEqual(vistaSeleccionada, escenario.ComboVista.ComboBox.SelectedItem!.ToString(),
            $"{presetId}: el tema conserva la selección de la vista.");
        Assert.AreEqual(0, cambiosTipo, $"{presetId}: el tema no dispara SelectedIndexChanged del tipo.");
        Assert.AreEqual(0, cambiosVista, $"{presetId}: el tema no dispara SelectedIndexChanged de la vista.");

        // El título editable lo posee su helper: el tema no lo repinta.
        Assert.AreEqual(tituloAntes, escenario.CapturarTitulo(),
            $"{presetId}: lblTitulo y su botón de edición quedan intactos.");
        Assert.IsNotNull(escenario.BotonEditarTitulo(),
            $"{presetId}: el botón del título editable sigue presente.");
        Assert.AreSame(escenario.PanelTop, escenario.BotonEditarTitulo()!.Parent,
            $"{presetId}: el botón del título sigue en el header.");

        // Sin escrituras ni alteraciones del Gantt/layout.
        Assert.AreEqual(ganttAntes, escenario.CapturarGantt(),
            $"{presetId}: el tema no toca el Gantt, el splitter ni el layout persistido.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no escribe en la base.");
        Assert.AreEqual(solicitudesAntes, escenario.CapturarSolicitudesDiferidas(),
            $"{presetId}: el tema no altera el estado de carga/layout del formulario.");
        Assert.AreEqual(escenario.LayoutAntes, ProgramaInsumosTemaEscenario.CapturarLayout(),
            $"{presetId}: el archivo de layout del usuario no se crea ni se modifica.");
    }

    // ═════════════════════════ Chrome de rejilla ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Grid_ConCadaPreset_UsaTokensDeRejillaYNoTocaElCuerpo(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaInsumosTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        string cuerpoAntes = escenario.CapturarCuerpoGrid();
        bool rowHeadersAntes = escenario.Grid.RowHeadersVisible;
        escenario.AplicarTemaGrid();
        escenario.AplicarTemaGrid();

        DataGridView grid = escenario.Grid;
        Assert.IsTrue(rowHeadersAntes,
            $"{presetId}: la banda de encabezado de fila llega visible desde DgvCeldaHelper.");
        Assert.AreEqual(rowHeadersAntes, grid.RowHeadersVisible,
            $"{presetId}: AplicarTemaGrid conserva RowHeadersVisible (no lo revierte a false).");
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{presetId}: el fondo del cuerpo es Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{presetId}: las líneas de rejilla usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{presetId}: los encabezados se pintan con el estilo del tema.");

        DataGridViewCellStyle encabezados = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.BackColor.ToArgb(),
            $"{presetId}: el encabezado de columna usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.ForeColor.ToArgb(),
            $"{presetId}: el encabezado de columna usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.SelectionBackColor.ToArgb(),
            $"{presetId}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.SelectionForeColor.ToArgb(),
            $"{presetId}: el encabezado seleccionado conserva Ink.");
        Assert.AreEqual(ProgramaInsumosTemaEscenario.FirmaFuente(SoproTheme.Fonts.GridHeader),
            ProgramaInsumosTemaEscenario.FirmaFuente(encabezados.Font),
            $"{presetId}: el encabezado usa la tipografía del tema.");

        DataGridViewCellStyle encabezadosFila = grid.RowHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezadosFila.BackColor.ToArgb(),
            $"{presetId}: la banda de encabezados de fila usa HeaderBg.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), encabezadosFila.ForeColor.ToArgb(),
            $"{presetId}: la banda de encabezados de fila usa Ink2.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), encabezadosFila.SelectionBackColor.ToArgb(),
            $"{presetId}: la selección de fila usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), encabezadosFila.SelectionForeColor.ToArgb(),
            $"{presetId}: la selección de fila usa OnSelection.");

        // El cuerpo NO se pinta desde el tema: conserva los defaults del
        // DataGridView (blanco/negro) y la selección el token de DgvCeldaHelper.
        Assert.AreEqual(Color.White.ToArgb(), grid.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el tema no fija el fondo del cuerpo.");
        Assert.AreEqual(Color.Black.ToArgb(), grid.DefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: el tema no fija la tinta del cuerpo.");
        Assert.AreNotEqual(ProgramaInsumosTemaEscenario.FirmaFuente(SoproTheme.Fonts.GridHeader),
            ProgramaInsumosTemaEscenario.FirmaFuente(grid.DefaultCellStyle.Font),
            $"{presetId}: el tema no aplica la tipografía del encabezado al cuerpo.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), grid.DefaultCellStyle.SelectionBackColor.ToArgb(),
            $"{presetId}: la selección del cuerpo conserva el token compartido.");

        Assert.AreEqual(cuerpoAntes, escenario.CapturarCuerpoGrid(),
            $"{presetId}: reaplicar el tema no altera el cuerpo ni el estado de la rejilla.");
    }

    // ═══════════════════════ Encabezado persistido: centinela vs explícito ═══════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Encabezado_CentinelaUsaTemaYColorExplicitoGana_SinTocarElCuerpo(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaInsumosTemaEscenario(preset, SembrarEncabezados);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502));

        DataGridViewColumn clave = escenario.Columna("colClave");
        Assert.IsFalse(clave.HeaderCell.Style.BackColor.IsEmpty,
            $"{presetId}: el encabezado persistido se fija DIRECTAMENTE en HeaderCell.Style (sombra del estilo compartido).");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), clave.HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: el centinela #FFFFFF del encabezado se mapea a HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), clave.HeaderCell.Style.ForeColor.ToArgb(),
            $"{presetId}: el centinela #000000 del encabezado se mapea a Ink.");
        Assert.AreEqual(Color.White.ToArgb(), clave.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el cuerpo conserva el blanco persistido (no es centinela).");
        Assert.AreEqual(Color.Black.ToArgb(), clave.DefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: el cuerpo conserva el negro persistido (no es centinela).");
        Assert.AreEqual("Segoe UI|9|Regular|1",
            ProgramaInsumosTemaEscenario.FirmaFuente(clave.HeaderCell.Style.Font),
            $"{presetId}: la fuente persistida del encabezado gana sobre la tipografía del grid.");

        DataGridViewColumn descripcion = escenario.Columna("colDescripcion");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            descripcion.HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: un color de encabezado explícito prevalece sobre la paleta.");
        Assert.AreEqual(Color.FromArgb(0xFF, 0xEE, 0xDD).ToArgb(),
            descripcion.HeaderCell.Style.ForeColor.ToArgb(),
            $"{presetId}: la tinta explícita del encabezado prevalece.");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            descripcion.HeaderCell.InheritedStyle.BackColor.ToArgb(),
            $"{presetId}: el encabezado explícito sombrea el estilo compartido del grid.");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            descripcion.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el cuerpo conserva su color explícito.");
        Assert.AreEqual(Color.FromArgb(0xFF, 0xEE, 0xDD).ToArgb(),
            descripcion.DefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: el cuerpo conserva su tinta explícita.");
        Assert.AreEqual("Consolas|11|Bold, Italic|1",
            ProgramaInsumosTemaEscenario.FirmaFuente(descripcion.HeaderCell.Style.Font),
            $"{presetId}: la fuente persistida del encabezado se conserva.");
        Assert.AreEqual(DataGridViewContentAlignment.MiddleRight,
            descripcion.DefaultCellStyle.Alignment,
            $"{presetId}: la alineación persistida del cuerpo se conserva.");
        Assert.AreEqual(DataGridViewTriState.True, descripcion.DefaultCellStyle.WrapMode,
            $"{presetId}: el wrap persistido del cuerpo se conserva.");

        // Columna SIN configuración: hereda el encabezado del grid (tema) y no
        // recibe estilos propios, ni en el cuerpo.
        DataGridViewColumn unidad = escenario.Columna("colUnidad");
        Assert.IsTrue(unidad.HeaderCell.Style.BackColor.IsEmpty,
            $"{presetId}: una columna sin configuración no recibe un estilo de encabezado explícito.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), unidad.HeaderCell.InheritedStyle.BackColor.ToArgb(),
            $"{presetId}: su encabezado en pantalla hereda HeaderBg del grid.");
        Assert.AreEqual(paleta.Ink.ToArgb(), unidad.HeaderCell.InheritedStyle.ForeColor.ToArgb(),
            $"{presetId}: su encabezado en pantalla hereda Ink del grid.");
        Assert.IsTrue(unidad.DefaultCellStyle.BackColor.IsEmpty,
            $"{presetId}: su cuerpo no recibe fondo del tema.");
        Assert.IsTrue(unidad.DefaultCellStyle.ForeColor.IsEmpty,
            $"{presetId}: su cuerpo no recibe tinta del tema.");

        // El relleno colDummy nace copiando los estilos de rejilla ya tematizados.
        DataGridViewColumn dummy = escenario.Columna("colDummy");
        Assert.IsTrue(dummy.Visible, $"{presetId}: colDummy sigue visible.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), dummy.HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: colDummy hereda HeaderBg como encabezado.");
        Assert.AreEqual(paleta.Ink.ToArgb(), dummy.HeaderCell.InheritedStyle.ForeColor.ToArgb(),
            $"{presetId}: colDummy hereda Ink como tinta de encabezado.");
        Assert.AreEqual(paleta.Surface.ToArgb(), dummy.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el cuerpo de colDummy usa Surface (blanco).");

        // Una columna oculta también recibe el estilo de encabezado persistido.
        DataGridViewColumn oculta = escenario.Columna("colDondeSeUsa");
        Assert.IsFalse(oculta.Visible, $"{presetId}: la columna oculta conserva Visible=false.");
        Assert.AreEqual(Color.FromArgb(0x55, 0x11, 0x22).ToArgb(),
            oculta.HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: el encabezado de una columna oculta también se tematiza/explícito.");
        Assert.AreEqual(Color.FromArgb(0x55, 0x11, 0x22).ToArgb(),
            oculta.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el cuerpo de una columna oculta no se altera.");
        Assert.AreEqual(Color.FromArgb(0xAA, 0xBB, 0xCC).ToArgb(),
            oculta.DefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: la tinta del cuerpo de una columna oculta no se altera.");
    }

    // ═════════════════ Reconstrucción por tipo/vista y persistencia ═════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReconstruccionPorTipoYVista_ConservaConfiguracionYReaplicaElTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaInsumosTemaEscenario(preset, SembrarConfiguracionCompleta);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502),
            ProgramaInsumoTipo.Materiales, "Cantidades");

        string baseAntes = escenario.CapturarBase();
        string layoutAntes = ProgramaInsumosTemaEscenario.CapturarLayout();
        string ganttAntes = escenario.CapturarGantt();

        Assert.IsTrue(escenario.Grid.Columns.Contains("per_501"));
        Assert.IsFalse(escenario.Grid.Columns.Contains("imp_501"));
        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Columna("per_501").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: la columna de período recibe el fallback del tema.");
        Assert.AreEqual(240, escenario.Columna("colDescripcion").Width,
            $"{presetId}: el ancho persistido se aplica.");
        Assert.AreEqual(1, escenario.Columna("colDescripcion").DisplayIndex,
            $"{presetId}: el orden persistido se aplica.");
        Assert.IsFalse(escenario.Columna("colUnidad").Visible,
            $"{presetId}: la visibilidad persistida se aplica.");
        Assert.AreEqual(70, escenario.Columna("colUnidad").Width,
            $"{presetId}: el ancho persistido de una columna oculta se aplica.");

        IReadOnlyDictionary<string, EstadoColumna> columnasAntes = escenario.CapturarColumnas();
        escenario.AplicarTemaDosVeces();
        AssertColumnasIguales(columnasAntes, escenario.CapturarColumnas(),
            $"{presetId}: reaplicar el tema no altera columnas manuales/persistidas.");

        // Vista Importes + Maquinaria: aparecen colRendimiento/PU, desaparecen
        // per_/acu_ y las columnas nuevas deben recibir el tema y su configuración.
        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502),
            ProgramaInsumoTipo.Maquinaria, "Importes");

        Assert.IsTrue(escenario.Grid.Columns.Contains("colRendimiento"));
        Assert.IsTrue(escenario.Grid.Columns.Contains("colPU"));
        Assert.IsTrue(escenario.Grid.Columns.Contains("colImporteTotal"));
        Assert.IsTrue(escenario.Grid.Columns.Contains("imp_501"));
        Assert.IsTrue(escenario.Grid.Columns.Contains("iacu_501"));
        Assert.IsFalse(escenario.Grid.Columns.Contains("per_501"));
        Assert.IsFalse(escenario.Grid.Columns.Contains("acu_501"));

        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Columna("colRendimiento").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: la columna nueva de maquinaria hereda el fallback del tema.");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            escenario.Columna("imp_501").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: un color explícito de período sobrevive a la reconstrucción.");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            escenario.Columna("colPU").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: un color explícito de la vista sigue ganando tras reconstruir.");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            escenario.Columna("colImporteTotal").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: el color explícito de importe total sobrevive a la reconstrucción.");
        Assert.IsFalse(escenario.Columna("colUnidad").Visible,
            $"{presetId}: la visibilidad persistida sobrevive a la reconstrucción.");
        Assert.AreEqual(70, escenario.Columna("colUnidad").Width,
            $"{presetId}: el ancho persistido sobrevive a la reconstrucción.");

        // Volver a la vista/ tipo inicial recrea las columnas de período y les
        // reaplica el fallback del tema.
        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502),
            ProgramaInsumoTipo.Materiales, "Cantidades");
        Assert.IsTrue(escenario.Grid.Columns.Contains("per_501"));
        Assert.IsFalse(escenario.Grid.Columns.Contains("imp_501"));
        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Columna("per_501").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: el período reconstruido vuelve a recibir el fallback.");
        Assert.IsFalse(escenario.Columna("colUnidad").Visible,
            $"{presetId}: la visibilidad persistida sigue intacta al volver.");

        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: ni el tema ni la reconstrucción escriben en la base.");
        Assert.AreEqual(layoutAntes, ProgramaInsumosTemaEscenario.CapturarLayout(),
            $"{presetId}: la reconstrucción no escribe el layout del usuario.");
        Assert.AreEqual(ganttAntes, escenario.CapturarGantt(),
            $"{presetId}: la reconstrucción no altera el Gantt ni el splitter.");
    }

    // ═══════════════════ Sin configuración / todo oculto / colDummy ═══════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SinConfiguracionNiFilas_ElTemaNoRompeYColDummyHeredaLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaInsumosTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        var dtoVacio = ProgramaInsumosTemaEscenario.CrearDto();
        dtoVacio.Rows.Clear();
        escenario.Construir(dtoVacio, ProgramaInsumoTipo.Materiales, "Cantidades");

        Assert.AreEqual(0, escenario.Grid.Rows.Count, $"{presetId}: sin filas el grid queda vacío.");
        Assert.IsTrue(escenario.Grid.Columns.Contains("colDummy"));
        Assert.IsNull(escenario.Columna("colUnidad").Tag,
            $"{presetId}: sin configuración persistida no hay Tag de columna.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Columna("colDummy").HeaderCell.Style.BackColor.ToArgb(),
            $"{presetId}: colDummy hereda HeaderBg.");
        Assert.AreEqual(paleta.Surface.ToArgb(),
            escenario.Columna("colDummy").DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el cuerpo de colDummy usa Surface.");

        string baseAntes = escenario.CapturarBase();
        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: sin configuración el tema tampoco escribe en la base.");
        Assert.AreEqual(0, escenario.Grid.Rows.Count,
            $"{presetId}: el tema no crea filas.");
    }

    [TestMethod]
    public void TodoOcultoExceptoDummy_NoRompeYConservaLaVisibilidad()
    {
        using var escenario = new ProgramaInsumosTemaEscenario(
            SoproTemaPreset.ClaroAzul,
            (ctx, proyectoId) =>
            {
                ProgramaInsumosTemaEscenario.AgregarColumnas(
                    ctx,
                    proyectoId,
                    ColumnasFijas.Concat(ColumnasPeriodo)
                        .Select(nombre => ProgramaInsumosTemaEscenario.Columna(nombre, visible: false))
                        .ToArray());
            });

        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502),
            ProgramaInsumoTipo.Materiales, "Cantidades");

        DataGridView grid = escenario.Grid;
        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Name != "colDummy"))
            Assert.IsFalse(columna.Visible, $"Todo columna configurada queda oculta: {columna.Name}.");

        Assert.IsTrue(escenario.Columna("colDummy").Visible,
            "colDummy es la única columna visible y conserva el relleno.");
        Assert.AreEqual(SoproTheme.Colors.HeaderBg.ToArgb(),
            escenario.Columna("colDummy").HeaderCell.Style.BackColor.ToArgb(),
            "colDummy sigue tematizado en el caso todo-oculto.");

        escenario.AplicarTemaDosVeces();
        Assert.IsTrue(escenario.Columna("colDummy").Visible, "El tema no vuelve visible ninguna columna.");
        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Name != "colDummy"))
            Assert.IsFalse(columna.Visible, $"El tema no toca la visibilidad: {columna.Name}.");
    }

    // ═══════════════════ Estado manual de columnas y cuerpo ═══════════════════

    [TestMethod]
    public void TemaNoTocaElEstadoManualDeColumnasNiElCuerpo()
    {
        using var escenario = new ProgramaInsumosTemaEscenario(SoproTemaPreset.ClaroAzul, SembrarEncabezados);
        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501, 502));

        DataGridViewColumn clave = escenario.Columna("colClave");
        escenario.SinPersistirColumnas(() =>
        {
            clave.Width = 177;
            clave.DisplayIndex = 3;
            clave.Visible = false;
            clave.HeaderCell.Style.BackColor = Color.FromArgb(0x44, 0x55, 0x66);
            clave.HeaderCell.Style.ForeColor = Color.FromArgb(0xEE, 0xDD, 0xCC);
            clave.HeaderCell.Style.Font = new Font("Courier New", 10f, FontStyle.Bold);
            clave.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            clave.HeaderCell.Style.WrapMode = DataGridViewTriState.True;
        });

        IReadOnlyDictionary<string, EstadoColumna> columnasAntes = escenario.CapturarColumnas();
        string cuerpoAntes = escenario.CapturarCuerpoGrid();
        string baseAntes = escenario.CapturarBase();

        // Estado NO temático del Gantt y del splitter: el tema no lo toca.
        escenario.Gantt.VisualSettings = new GanttVisualSettings
        {
            FontFamilyName = "Consolas",
            FontStyle = FontStyle.Italic,
            TextColor = Color.FromArgb(0x11, 0x22, 0x33),
            OutlineColor = Color.FromArgb(0x44, 0x55, 0x66),
            NormalBarColor = Color.FromArgb(0x77, 0x88, 0x99),
            CriticalBarColor = Color.FromArgb(0xAA, 0xBB, 0xCC),
            SummaryBarColor = Color.FromArgb(0xDD, 0xEE, 0xFF),
        };
        escenario.Gantt.TimelineCellWidth = 123;
        escenario.SinPersistirColumnas(() => escenario.Split.SplitterDistance = 640);
        string ganttAntes = escenario.CapturarGantt();

        escenario.AplicarTemaDosVeces();

        AssertColumnasIguales(columnasAntes, escenario.CapturarColumnas(),
            "El tema no altera ancho, orden, visibilidad ni estilos de columna.");
        Assert.AreEqual(ganttAntes, escenario.CapturarGantt(),
            "El tema no altera VisualSettings, ancho de celda, splitter ni layout del Gantt.");
        Assert.AreEqual(0x44_55_66, clave.HeaderCell.Style.BackColor.ToArgb() & 0x00FF_FFFF,
            "El color explícito de encabezado del usuario sigue ganando.");
        Assert.AreEqual(new Font("Courier New", 10f, FontStyle.Bold).Name,
            clave.HeaderCell.Style.Font!.Name,
            "La fuente manual del encabezado se conserva.");
        Assert.AreEqual(DataGridViewContentAlignment.MiddleRight,
            clave.HeaderCell.Style.Alignment,
            "La alineación manual del encabezado se conserva.");
        Assert.AreEqual(DataGridViewTriState.True, clave.HeaderCell.Style.WrapMode,
            "El wrap manual del encabezado se conserva.");
        Assert.AreEqual(cuerpoAntes, escenario.CapturarCuerpoGrid(),
            "El tema no toca el cuerpo base ni el estado de la rejilla.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            "Los cambios manuales de ancho no se persistieron y el tema tampoco escribe.");
    }

    // ═══════════════════ Overlays de celda y roles persistidos ═══════════════════

    [TestMethod]
    public void OverlaysDeCeldaYRolesPersistidos_NoCambianConElTema()
    {
        const string tipo = "ProgramaInsumos";
        using var escenario = new ProgramaInsumosTemaEscenario(
            SoproTemaPreset.Grafito,
            (ctx, proyectoId) =>
            {
                var formatos = new FormatoReporteService(ctx);
                formatos.UpsertCelda(
                    proyectoId,
                    tipo,
                    string.Empty,
                    "INS:7",
                    "per_501",
                    new ReportStyleOverlay(
                        Negrita: true,
                        ColorFondo: "#112233",
                        ColorFuente: "#DDEEFF",
                        Wrap: true));
                formatos.UpsertEstiloFila(
                    proyectoId,
                    tipo,
                    RolFilaReporte.Resumen,
                    new ReportStyleOverlay(ColorFondo: "#EEDDCC", Negrita: true, Cursiva: true));
            });

        escenario.Construir(ProgramaInsumosTemaEscenario.CrearDto(501));

        var direccion = new ReportCellAddress(string.Empty, "INS:7", "per_501");
        var servicio = new FormatoReporteService(escenario.Contexto);
        var celdasAntes = servicio.CargarCeldas(escenario.Proyecto.Id, tipo);
        var rolesAntes = servicio.CargarEstilosFila(escenario.Proyecto.Id, tipo);
        var overlayFormAntes = escenario.Form.ObtenerOverlayActual(direccion);
        var rolesFormAntes = escenario.Form.ObtenerEstilosFilaUsuario();
        string baseAntes = escenario.CapturarBase();

        Assert.IsTrue(celdasAntes.ContainsKey(direccion), "El overlay sembrado se carga.");
        Assert.AreEqual("#112233", celdasAntes[direccion].ColorFondo);
        Assert.AreEqual("#EEDDCC", rolesAntes[RolFilaReporte.Resumen].ColorFondo);
        Assert.IsNotNull(overlayFormAntes, "El formulario ve el overlay de la celda.");

        escenario.AplicarTemaDosVeces();

        var celdasDespues = new FormatoReporteService(escenario.Contexto)
            .CargarCeldas(escenario.Proyecto.Id, tipo);
        var rolesDespues = new FormatoReporteService(escenario.Contexto)
            .CargarEstilosFila(escenario.Proyecto.Id, tipo);

        Assert.AreEqual(celdasAntes.Count, celdasDespues.Count, "El tema no agrega/quita overlays.");
        Assert.AreEqual("#112233", celdasDespues[direccion].ColorFondo,
            "El overlay de celda persiste intacto.");
        Assert.IsTrue(celdasDespues[direccion].Negrita!.Value);
        Assert.AreEqual("#EEDDCC", rolesDespues[RolFilaReporte.Resumen].ColorFondo,
            "El estilo de rol persiste intacto.");
        Assert.AreEqual(overlayFormAntes!.ColorFondo,
            escenario.Form.ObtenerOverlayActual(direccion)!.ColorFondo,
            "El overlay en memoria del formulario no cambia.");
        Assert.AreEqual(rolesFormAntes.Count, escenario.Form.ObtenerEstilosFilaUsuario().Count,
            "El mapa de roles en memoria no cambia.");
        Assert.AreEqual("#EEDDCC",
            escenario.Form.ObtenerEstilosFilaUsuario()[RolFilaReporte.Resumen].ColorFondo,
            "El rol persistido cargado por el formulario no cambia.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            "El tema no escribe overlays ni roles en la base.");
    }

    // ═════════════════════════════ Helpers ═════════════════════════════

    private static void SembrarEncabezados(SOPROContext ctx, int proyectoId)
    {
        ProgramaInsumosTemaEscenario.AgregarColumnas(
            ctx,
            proyectoId,
            ProgramaInsumosTemaEscenario.Columna("colClave", "Clave tema"),
            ProgramaInsumosTemaEscenario.Columna(
                "colDescripcion",
                "Descripción tema",
                orden: 1,
                colorFondo: "#336699",
                colorFuente: "#FFEEDD",
                alineacion: AlineacionColumna.Derecha,
                nombreFuente: "Consolas",
                tamanoFuente: 11,
                negrita: true,
                cursiva: true,
                wrap: true),
            ProgramaInsumosTemaEscenario.Columna(
                "colDondeSeUsa",
                "Dónde tema",
                visible: false,
                orden: 2,
                colorFondo: "#551122",
                colorFuente: "#AABBCC"));
    }

    private static void SembrarConfiguracionCompleta(SOPROContext ctx, int proyectoId)
    {
        ProgramaInsumosTemaEscenario.AgregarColumnas(
            ctx,
            proyectoId,
            ProgramaInsumosTemaEscenario.Columna("colClave", "Clave tema", orden: 0, ancho: 110),
            ProgramaInsumosTemaEscenario.Columna(
                "colDescripcion", "Descripción tema", orden: 1, ancho: 240,
                colorFondo: "#336699", colorFuente: "#FFEEDD",
                nombreFuente: "Consolas", tamanoFuente: 11, negrita: true, cursiva: true),
            ProgramaInsumosTemaEscenario.Columna("colUnidad", "Unidad tema", visible: false, orden: 2, ancho: 70),
            ProgramaInsumosTemaEscenario.Columna(
                "colDondeSeUsa", "Dónde tema", orden: 3, ancho: 180,
                colorFondo: "#551122", colorFuente: "#AABBCC"),
            ProgramaInsumosTemaEscenario.Columna(
                "colPU", "P.U. tema", orden: 4, ancho: 95,
                colorFondo: "#336699", colorFuente: "#FFEEDD"),
            ProgramaInsumosTemaEscenario.Columna(
                "colImporteTotal", "Importe tema", orden: 5, ancho: 125,
                colorFondo: "#336699", colorFuente: "#FFEEDD"),
            ProgramaInsumosTemaEscenario.Columna("colRendimiento", "Rendimiento tema", orden: 6, ancho: 100),
            ProgramaInsumosTemaEscenario.Columna("per_501", "Per 501 tema", orden: 7, ancho: 105),
            ProgramaInsumosTemaEscenario.Columna("acu_501", "Acu 501 tema", orden: 8, ancho: 115),
            ProgramaInsumosTemaEscenario.Columna(
                "imp_501", "Imp 501 tema", orden: 9, ancho: 105,
                colorFondo: "#336699", colorFuente: "#FFEEDD"),
            ProgramaInsumosTemaEscenario.Columna("iacu_501", "Iacu 501 tema", orden: 10, ancho: 115),
            ProgramaInsumosTemaEscenario.Columna("per_502", "Per 502 tema", orden: 11, ancho: 105),
            ProgramaInsumosTemaEscenario.Columna("acu_502", "Acu 502 tema", orden: 12, ancho: 115),
            ProgramaInsumosTemaEscenario.Columna("imp_502", "Imp 502 tema", orden: 13, ancho: 105),
            ProgramaInsumosTemaEscenario.Columna("iacu_502", "Iacu 502 tema", orden: 14, ancho: 115));
    }

    private static void AssertColumnasIguales(
        IReadOnlyDictionary<string, EstadoColumna> esperadas,
        IReadOnlyDictionary<string, EstadoColumna> actuales,
        string mensaje)
    {
        CollectionAssert.AreEquivalent(esperadas.Keys.ToList(), actuales.Keys.ToList(), mensaje);

        foreach (var par in esperadas)
            Assert.AreEqual(par.Value, actuales[par.Key], $"{mensaje} Columna: {par.Key}.");
    }
}
