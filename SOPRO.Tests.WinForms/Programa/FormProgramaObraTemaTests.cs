using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Reporting.ReportColumns;
using SOPRO.Application.Services.Reporting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Issue #227 — tema de <see cref="FormProgramaObra"/> sobre el formulario vivo
/// en los tres presets. El Load NO se ejecuta (no hay Show): el chrome lo aplica
/// el constructor y la rejilla se ejercita con las costuras reales del módulo.
///
/// El tema es SOLO pintura: no toca la configuración persistida de columnas
/// (Visible, ancho, orden, HeaderText, Tag, fuente, alineación, wrap), ni el
/// cuerpo (<c>DefaultCellStyle</c>), ni los overlays/roles, ni el Gantt
/// (<c>VisualSettings</c>, ancho de celda, pie, etiqueta, selección), ni los
/// splitters/pestañas, ni el layout JSON, ni la base. La paleta es GLOBAL al
/// proceso: la clase está marcada [DoNotParallelize] y cada escenario restaura
/// el preset y el proyecto global de <see cref="FormatoHelper"/>.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormProgramaObraTemaTests
{
    private static readonly string[] BotonesTintaPlena =
    {
        "btnRecalcular",
        "btnRecargar",
        "btnCalendario",
        "btnSincronizar",
        "btnReconstruir",
        "btnBorrarPrograma",
        "btnToggleDetalle",
        "btnConfigColumnas",
    };

    private static readonly string[] RotulosToolbar =
    {
        "lblTipoPeriodo",
        "lblVistaCurva",
        "lblPieGantt",
        "lblEtiquetaSegmentoGantt",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Programa de Obra construyen controles WinForms y deben correr en STA.");
    }

    // ═════════════════════════ Chrome, hosts y toolbars ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYHosts_ConCadaPreset_UsanLaPaletaYConservanLosControles(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        string combosAntes = escenario.CapturarCombosEstructurales();
        string tituloAntes = escenario.CapturarTitulo();
        string ganttAntes = escenario.CapturarGantt();
        string baseAntes = escenario.CapturarBase();
        string solicitudesAntes = escenario.CapturarSolicitudesDiferidas();
        string estadoAntes = escenario.CapturarEstado();

        int eventosCombo = 0;
        foreach (ToolStripComboBox combo in escenario.Combos)
            combo.ComboBox.SelectedIndexChanged += (_, __) => eventosCombo++;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{presetId}: el fondo central del formulario es CenterBg.");

        // El constructor DEBE fijar el fondo ANTES de hospedar: exactamente dos
        // hosts capturan CenterBg y alojan panelTop/toolPrograma.
        var hosts = escenario.Hosts;
        Assert.AreEqual(2, hosts.Count, $"{presetId}: el tema conserva exactamente dos hosts.");
        var headerHost = hosts.Single(h => h.Name == "panelTopHost");
        var toolbarHost = hosts.Single(h => h.Name == "toolProgramaHost");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), headerHost.BackColor.ToArgb(),
            $"{presetId}: el host del header captura CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), toolbarHost.BackColor.ToArgb(),
            $"{presetId}: el host de la toolbar captura CenterBg.");
        Assert.AreSame(escenario.PanelTop, headerHost.Superficie,
            $"{presetId}: el host del header aloja panelTop.");
        Assert.AreSame(escenario.Toolbar, toolbarHost.Superficie,
            $"{presetId}: el host de la toolbar aloja toolPrograma.");
        Assert.AreSame(escenario.Form, headerHost.Parent,
            $"{presetId}: el host del header vive en el formulario.");
        Assert.AreSame(escenario.Form, toolbarHost.Parent,
            $"{presetId}: el host de la toolbar vive en el formulario.");

        // Header: banda oscura, subtítulo transparente sobre ella.
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.PanelTop.BackColor.ToArgb(),
            $"{presetId}: la banda del título usa HeaderDark.");
        Assert.AreEqual(Color.Transparent.ToArgb(), escenario.LblSubtitulo.BackColor.ToArgb(),
            $"{presetId}: el subtítulo es transparente sobre el header.");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), escenario.LblSubtitulo.ForeColor.ToArgb(),
            $"{presetId}: el subtítulo usa SubtitleText.");

        // lblEstado: banda de encabezado + tinta secundaria, sin tocar semántica.
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), escenario.LblEstado.BackColor.ToArgb(),
            $"{presetId}: lblEstado usa HeaderBg.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.LblEstado.ForeColor.ToArgb(),
            $"{presetId}: lblEstado usa Ink2.");
        Assert.AreEqual(estadoAntes, escenario.CapturarEstado(),
            $"{presetId}: texto, borde, dock y geometría de lblEstado quedan intactos.");

        // Toolbar: banda secundaria, renderer propio, roles de comandos/rótulos.
        Assert.AreEqual(paleta.SecondaryBg.ToArgb(), escenario.Toolbar.BackColor.ToArgb(),
            $"{presetId}: la toolbar usa SecondaryBg.");
        Assert.IsNotNull(escenario.Toolbar.Renderer, $"{presetId}: la toolbar tiene renderer propio.");
        StringAssert.Contains(escenario.Toolbar.Renderer!.GetType().Name, "Programa",
            $"{presetId}: la toolbar usa el renderer del módulo.");

        foreach (string nombre in BotonesTintaPlena)
        {
            ToolStripItem item = escenario.Toolbar.Items[nombre]
                ?? throw new AssertFailedException($"No se encontró {nombre}.");
            Assert.AreEqual(paleta.Ink.ToArgb(), item.ForeColor.ToArgb(),
                $"{presetId}: '{nombre}' usa tinta plena.");
        }

        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Toolbar.Items["btnCerrar"]!.ForeColor.ToArgb(),
            $"{presetId}: 'Cerrar' no compite con los comandos.");

        foreach (string nombre in RotulosToolbar)
        {
            ToolStripItem item = escenario.Toolbar.Items[nombre]
                ?? throw new AssertFailedException($"No se encontró {nombre}.");
            Assert.AreEqual(paleta.Muted.ToArgb(), item.ForeColor.ToArgb(),
                $"{presetId}: el rótulo '{nombre}' usa Muted.");
        }

        foreach (ToolStripComboBox combo in escenario.Combos)
        {
            Assert.AreEqual(FlatStyle.Flat, combo.ComboBox.FlatStyle,
                $"{presetId}: el selector '{combo.Name}' pierde el estilo nativo.");
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.ComboBox.BackColor.ToArgb(),
                $"{presetId}: el selector '{combo.Name}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), combo.ComboBox.ForeColor.ToArgb(),
                $"{presetId}: el selector '{combo.Name}' usa Ink.");
        }

        // El tema repinta, pero NUNCA toca items, selección, visibilidad ni enabled.
        Assert.AreEqual(combosAntes, escenario.CapturarCombosEstructurales(),
            $"{presetId}: los cuatro combos conservan items, selección, visibilidad y enabled.");
        Assert.AreEqual(0, eventosCombo, $"{presetId}: el tema no dispara SelectedIndexChanged.");

        // El título editable y su botón los posee el helper: intactos.
        Assert.AreEqual(tituloAntes, escenario.CapturarTitulo(),
            $"{presetId}: lblTitulo y su botón de edición quedan intactos.");
        Assert.IsNotNull(escenario.BotonEditarTitulo(),
            $"{presetId}: el botón del título editable sigue presente.");
        Assert.AreSame(escenario.PanelTop, escenario.BotonEditarTitulo()!.Parent,
            $"{presetId}: el botón del título sigue en el header.");

        // Sin escrituras ni alteraciones del Gantt/layout/estado diferido.
        Assert.AreEqual(ganttAntes, escenario.CapturarGantt(),
            $"{presetId}: el tema no toca Gantt, VisualSettings, splitters, pestañas ni layout.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no escribe en la base.");
        Assert.AreEqual(solicitudesAntes, escenario.CapturarSolicitudesDiferidas(),
            $"{presetId}: el tema no altera el estado de carga/layout del formulario.");
        Assert.AreEqual(escenario.LayoutAntes, ProgramaObraTemaEscenario.CapturarLayout(),
            $"{presetId}: el archivo de layout del usuario no se crea ni se modifica.");
    }

    // ═════════════════════════ Chrome de las cinco rejillas ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Grids_ConCadaPreset_UsanTokensDeRejillaYNoTocanElCuerpo(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone el tema de rejilla de FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        IReadOnlyList<DataGridView> grids = escenario.Grids;
        var cuerposAntes = grids.Select(ProgramaObraTemaEscenario.CapturarCuerpoGrid).ToList();

        escenario.AplicarTemaGrids();
        escenario.AplicarTemaGrids();

        for (int i = 0; i < grids.Count; i++)
        {
            DataGridView grid = grids[i];
            string nombre = string.IsNullOrEmpty(grid.Name) ? $"grid#{i}" : grid.Name;

            Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
                $"{presetId}/{nombre}: el fondo del cuerpo es Surface.");
            Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
                $"{presetId}/{nombre}: las líneas de rejilla usan GridLine.");
            Assert.IsFalse(grid.EnableHeadersVisualStyles,
                $"{presetId}/{nombre}: los encabezados se pintan con el estilo del tema.");

            DataGridViewCellStyle encabezados = grid.ColumnHeadersDefaultCellStyle;
            Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.BackColor.ToArgb(),
                $"{presetId}/{nombre}: el encabezado de columna usa HeaderBg.");
            Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.ForeColor.ToArgb(),
                $"{presetId}/{nombre}: el encabezado de columna usa Ink.");
            Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.SelectionBackColor.ToArgb(),
                $"{presetId}/{nombre}: el encabezado seleccionado conserva HeaderBg.");
            Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.SelectionForeColor.ToArgb(),
                $"{presetId}/{nombre}: el encabezado seleccionado conserva Ink.");
            Assert.AreEqual(ProgramaObraTemaEscenario.FirmaFuente(SoproTheme.Fonts.GridHeader),
                ProgramaObraTemaEscenario.FirmaFuente(encabezados.Font),
                $"{presetId}/{nombre}: el encabezado usa la tipografía del tema.");

            DataGridViewCellStyle encabezadosFila = grid.RowHeadersDefaultCellStyle;
            Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezadosFila.BackColor.ToArgb(),
                $"{presetId}/{nombre}: la banda de encabezados de fila usa HeaderBg.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), encabezadosFila.ForeColor.ToArgb(),
                $"{presetId}/{nombre}: la banda de encabezados de fila usa Ink2.");
            Assert.AreEqual(paleta.SelBg.ToArgb(), encabezadosFila.SelectionBackColor.ToArgb(),
                $"{presetId}/{nombre}: la selección de fila usa SelBg.");
            Assert.AreEqual(paleta.OnSelection.ToArgb(), encabezadosFila.SelectionForeColor.ToArgb(),
                $"{presetId}/{nombre}: la selección de fila usa OnSelection.");

            Assert.AreEqual(cuerposAntes[i], ProgramaObraTemaEscenario.CapturarCuerpoGrid(grid),
                $"{presetId}/{nombre}: reaplicar el tema no altera el cuerpo ni el estado de la rejilla.");
        }

        // Selección/edición/encabezados de fila se conservan tal cual.
        Assert.AreEqual(DataGridViewSelectionMode.CellSelect, escenario.GridActividades.SelectionMode);
        Assert.IsTrue(escenario.GridActividades.MultiSelect);
        Assert.IsTrue(escenario.GridActividades.RowHeadersVisible);
        Assert.AreEqual(DataGridViewSelectionMode.FullRowSelect, escenario.GridCurvaS.SelectionMode);
        Assert.IsTrue(escenario.GridCurvaS.RowHeadersVisible);
    }

    // ═════════════════ Reconstrucción real de la Curva S ═════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void CurvaS_ReconfigurarGridConservaChromeVistaYResumen(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone el tema de rejilla de FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.PrepararCurvaS(soloFinanciera: true);
        escenario.AplicarTemaDosVeces();

        string curvaAntes = escenario.CapturarCurvaS();
        AssertCurvaSTematizada(escenario, paleta, presetId);

        // Reinvoca la MISMA costura que corre la carga real: la rejilla se
        // recrea, la vista financiera se reaplica y el chrome debe persistir.
        escenario.ReconfigurarCurvaS();

        Assert.AreEqual(curvaAntes, escenario.CapturarCurvaS(),
            $"{presetId}: la reconstrucción no altera filas, resumen, visibilidad ni columnas de Curva S.");
        AssertCurvaSTematizada(escenario, paleta, presetId);
        Assert.AreEqual(escenario.LayoutAntes, ProgramaObraTemaEscenario.CapturarLayout(),
            $"{presetId}: reconstruir Curva S no escribe el layout del usuario.");
    }

    private static void AssertCurvaSTematizada(
        ProgramaObraTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string presetId)
    {
        DataGridView grid = escenario.GridCurvaS;
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{presetId}: Curva S conserva el fondo Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{presetId}: Curva S conserva las líneas GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{presetId}: Curva S conserva los encabezados tematizados.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: Curva S conserva HeaderBg en encabezados.");
        Assert.AreEqual(paleta.Ink.ToArgb(), grid.ColumnHeadersDefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: Curva S conserva Ink en encabezados.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), grid.RowHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: Curva S conserva HeaderBg en encabezados de fila.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), grid.RowHeadersDefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: Curva S conserva Ink2 en encabezados de fila.");
    }

    // ═════════════════ Configuración real de columnas de actividades ═════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ColumnasActividades_ConfigMixtaYCentinelas_SeConservanYSeTematizan(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset, ProgramaObraTemaEscenario.SembrarColumnasMixtas);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        IReadOnlyDictionary<string, EstadoColumnaPrograma> columnasAntes = escenario.CapturarColumnas();

        // ── Centinela: el encabezado se resuelve con el tema; el cuerpo no. ──
        VerificarEncabezado(columnasAntes["colOrden"], paleta.HeaderBg, paleta.Ink,
            "colOrden (centinela #FFFFFF/#000000)");
        Assert.AreEqual(Color.White.ToArgb(), columnasAntes["colOrden"].BodyBackColor,
            $"{presetId}: el cuerpo de colOrden conserva el blanco persistido.");
        Assert.AreEqual(Color.Black.ToArgb(), columnasAntes["colOrden"].BodyForeColor,
            $"{presetId}: el cuerpo de colOrden conserva el negro persistido.");

        // ── Explícito: gana sobre el tema, también en el cuerpo. ──
        VerificarEncabezado(columnasAntes["colClave"], Color.FromArgb(0x33, 0x66, 0x99),
            Color.FromArgb(0xFF, 0xEE, 0xDD), "colClave (explícito)");
        Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
            columnasAntes["colClave"].BodyBackColor,
            $"{presetId}: el cuerpo de colClave conserva el fondo explícito.");
        Assert.AreEqual(Color.FromArgb(0xFF, 0xEE, 0xDD).ToArgb(),
            columnasAntes["colClave"].BodyForeColor,
            $"{presetId}: el cuerpo de colClave conserva la tinta explícita.");

        // ── Casi-blanco/casi-negro: NO son centinela; prevalecen. ──
        VerificarEncabezado(columnasAntes["colDescripcion"], Color.FromArgb(0xFF, 0xFE, 0xFE),
            Color.FromArgb(0x01, 0x01, 0x01), "colDescripcion (casi-blanco/casi-negro)");
        Assert.AreEqual(Color.FromArgb(0xFF, 0xFE, 0xFE).ToArgb(),
            columnasAntes["colDescripcion"].BodyBackColor,
            $"{presetId}: el cuerpo casi-blanco se conserva.");
        Assert.AreEqual(Color.FromArgb(0x01, 0x01, 0x01).ToArgb(),
            columnasAntes["colDescripcion"].BodyForeColor,
            $"{presetId}: el cuerpo casi-negro se conserva.");

        // Visibilidad/orden/ancho/texto/tag/fuente/alineación/wrap persistidos.
        Assert.AreEqual("Orden tema", columnasAntes["colOrden"].HeaderText);
        Assert.AreEqual(61, columnasAntes["colOrden"].Ancho);
        Assert.AreEqual(1, columnasAntes["colOrden"].DisplayIndex);
        Assert.AreEqual("Consolas|11|Bold, Italic|1", columnasAntes["colOrden"].HeaderFont,
            $"{presetId}: la fuente persistida del encabezado de colOrden se conserva.");
        Assert.AreEqual(DataGridViewContentAlignment.MiddleCenter, columnasAntes["colOrden"].BodyAlignment);
        Assert.AreEqual(DataGridViewTriState.True, columnasAntes["colOrden"].BodyWrap);
        Assert.AreEqual("colOrden", columnasAntes["colOrden"].Configuracion);

        Assert.AreEqual("Clave tema", columnasAntes["colClave"].HeaderText);
        Assert.AreEqual(111, columnasAntes["colClave"].Ancho);
        Assert.AreEqual(0, columnasAntes["colClave"].DisplayIndex);
        Assert.AreEqual(DataGridViewContentAlignment.MiddleRight, columnasAntes["colClave"].BodyAlignment);
        Assert.AreEqual(DataGridViewTriState.False, columnasAntes["colClave"].BodyWrap);

        Assert.AreEqual("Descripción tema", columnasAntes["colDescripcion"].HeaderText);
        Assert.AreEqual(241, columnasAntes["colDescripcion"].Ancho);
        Assert.AreEqual("Arial|10|Regular|1", columnasAntes["colDescripcion"].HeaderFont,
            $"{presetId}: la fuente persistida del encabezado de colDescripcion se conserva.");
        Assert.AreEqual(DataGridViewTriState.True, columnasAntes["colDescripcion"].BodyWrap);

        Assert.IsFalse(columnasAntes["colUnidad"].Visible,
            $"{presetId}: la columna oculta conserva Visible=false.");
        Assert.IsFalse(columnasAntes["colPredecesora"].Visible,
            $"{presetId}: otra columna oculta conserva Visible=false.");
        Assert.IsFalse(columnasAntes["colRendimientoDiario"].Visible,
            $"{presetId}: la tercera columna oculta conserva Visible=false.");

        // El tema es idempotente y no toca ninguna configuración de columna.
        escenario.AplicarTemaDosVeces();
        AssertColumnasIguales(columnasAntes, escenario.CapturarColumnas(),
            $"{presetId}: reaplicar el tema no altera columnas manuales/persistidas.");

        // Reaplicar la configuración real (como tras el diálogo de columnas)
        // conserva todo y vuelve a resolver los centinelas con el tema.
        escenario.AplicarConfiguracionColumnas();
        IReadOnlyDictionary<string, EstadoColumnaPrograma> columnasDespues = escenario.CapturarColumnas();
        AssertColumnasIguales(columnasAntes, columnasDespues,
            $"{presetId}: reaplicar la configuración no altera el estado capturado.");
        VerificarEncabezado(columnasDespues["colOrden"], paleta.HeaderBg, paleta.Ink,
            "colOrden tras reaplicar configuración");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ColumnasActividades_TodasOcultas_NoRompeNiFuerzaVisibilidad(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(
            preset,
            ProgramaObraTemaEscenario.SembrarColumnasTodasOcultas);

        Assert.AreEqual(14, escenario.GridActividades.Columns.Count,
            $"{presetId}: se conservan las 14 columnas configuradas.");
        Assert.IsTrue(escenario.GridActividades.Columns.Cast<DataGridViewColumn>().All(c => !c.Visible),
            $"{presetId}: todas las columnas configuradas arrancan ocultas.");

        escenario.AplicarTemaDosVeces();
        Assert.IsTrue(escenario.GridActividades.Columns.Cast<DataGridViewColumn>().All(c => !c.Visible),
            $"{presetId}: el tema no fuerza la visibilidad de ninguna columna.");

        escenario.AplicarConfiguracionColumnas();
        Assert.IsTrue(escenario.GridActividades.Columns.Cast<DataGridViewColumn>().All(c => !c.Visible),
            $"{presetId}: reaplicar la configuración tampoco fuerza la visibilidad.");
    }

    // ═══════════════════ Overlays, título y roles persistidos ═══════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FormatosTituloYRoles_NoCambianConElTema(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset);

        var direccion = new ReportCellAddress(string.Empty, "ACT:7", "colImporte");
        ReportStyleOverlay? overlayAntes = escenario.Form.ObtenerOverlayActual(direccion);
        IReadOnlyDictionary<string, ReportStyleOverlay> rolesAntes =
            escenario.Form.ObtenerEstilosFilaUsuario();
        string tituloAntes = escenario.CapturarTitulo();
        string baseAntes = escenario.CapturarBase();

        Assert.IsNotNull(overlayAntes, $"{presetId}: el overlay sembrado se carga.");
        Assert.AreEqual("#112233", overlayAntes!.ColorFondo);
        Assert.AreEqual("#EEDDCC", rolesAntes[RolFilaReporte.Resumen].ColorFondo,
            $"{presetId}: el rol Resumen persistido se carga.");

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no escribe columnas, formatos, roles ni título en la base.");
        Assert.AreEqual("#112233",
            escenario.Form.ObtenerOverlayActual(direccion)!.ColorFondo,
            $"{presetId}: el overlay de celda en memoria no cambia.");
        Assert.AreEqual(rolesAntes.Count, escenario.Form.ObtenerEstilosFilaUsuario().Count,
            $"{presetId}: el mapa de roles en memoria no cambia.");
        Assert.AreEqual("#EEDDCC",
            escenario.Form.ObtenerEstilosFilaUsuario()[RolFilaReporte.Resumen].ColorFondo,
            $"{presetId}: el rol Resumen en memoria no cambia.");
        Assert.AreEqual(tituloAntes, escenario.CapturarTitulo(),
            $"{presetId}: el título editable persiste intacto.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FilasResumenYActividad_ConservanSuEstiloSemantico(string presetId)
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new ProgramaObraTemaEscenario(preset);

        escenario.PrepararFilasActividades();
        Assert.AreEqual(2, escenario.GridActividades.Rows.Count);

        string filasAntes = CapturarFilasActividades(escenario);
        var fuente = new Font("Segoe UI", 9f);
        string rolAntes = FirmaRolResumenYActividad(fuente);

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(filasAntes, CapturarFilasActividades(escenario),
            $"{presetId}: el tema no altera el fondo de las filas Resumen/Actividad.");
        Assert.AreEqual(ColorTranslator.FromHtml("#F0F0F0").ToArgb(),
            escenario.GridActividades.Rows[0].DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el Resumen conserva su gris semántico.");
        Assert.AreEqual(Color.White.ToArgb(),
            escenario.GridActividades.Rows[1].DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: la actividad normal conserva su blanco.");

        Assert.AreEqual(rolAntes, FirmaRolResumenYActividad(fuente),
            $"{presetId}: el estilo por rol (Resumen gris/negrita vs. actividad) no cambia con el tema.");

        var resumenRol = new DataGridViewCellStyle { BackColor = Color.White, ForeColor = Color.Black };
        var actividadRol = new DataGridViewCellStyle { BackColor = Color.White, ForeColor = Color.Black };
        FormProgramaObra.AplicarEstiloRolProgramaObra(resumenRol, fuente, esResumen: true, null);
        FormProgramaObra.AplicarEstiloRolProgramaObra(actividadRol, fuente, esResumen: false, null);
        Assert.AreEqual(ColorTranslator.FromHtml("#F0F0F0").ToArgb(), resumenRol.BackColor.ToArgb(),
            $"{presetId}: el rol Resumen conserva el gris semántico.");
        Assert.IsTrue(resumenRol.Font!.Bold,
            $"{presetId}: el rol Resumen conserva la negrita.");
        Assert.AreEqual(Color.White.ToArgb(), actividadRol.BackColor.ToArgb(),
            $"{presetId}: la actividad normal no recibe color de rol.");
        Assert.IsFalse(actividadRol.Font!.Bold,
            $"{presetId}: la actividad normal no recibe negrita de rol.");
    }

    private static string CapturarFilasActividades(ProgramaObraTemaEscenario escenario)
        => JsonSerializer.Serialize(escenario.GridActividades.Rows.Cast<DataGridViewRow>()
            .Select(r => new
            {
                r.Index,
                BackColor = ProgramaObraTemaEscenario.Argb(r.DefaultCellStyle.BackColor),
                ForeColor = ProgramaObraTemaEscenario.Argb(r.DefaultCellStyle.ForeColor),
                Padding = r.Cells["colDescripcion"].Style.Padding.ToString(),
            })
            .ToList());

    private static string FirmaRolResumenYActividad(Font fuente)
    {
        var resumen = new DataGridViewCellStyle { BackColor = Color.White, ForeColor = Color.Black };
        var actividad = new DataGridViewCellStyle { BackColor = Color.White, ForeColor = Color.Black };

        FormProgramaObra.AplicarEstiloRolProgramaObra(resumen, fuente, esResumen: true, null);
        FormProgramaObra.AplicarEstiloRolProgramaObra(actividad, fuente, esResumen: false, null);

        return JsonSerializer.Serialize(new
        {
            Resumen = new
            {
                BackColor = ProgramaObraTemaEscenario.Argb(resumen.BackColor),
                Font = ProgramaObraTemaEscenario.FirmaFuente(resumen.Font),
            },
            Actividad = new
            {
                BackColor = ProgramaObraTemaEscenario.Argb(actividad.BackColor),
                Font = ProgramaObraTemaEscenario.FirmaFuente(actividad.Font),
            },
        });
    }

    // ═════════════════════ Snapshot neutral de reporte ═════════════════════

    [TestMethod]
    public void SnapshotDeReporte_NoCambiaConElTema()
    {
        if (!ProgramaObraTemaEscenario.TemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone AplicarTema() en FormProgramaObra.");

        using var escenario = new ProgramaObraTemaEscenario(SoproTemaPreset.ClaroAzul);
        object? snapshotAntes = escenario.CapturarSnapshotReporte();
        Assert.IsNotNull(snapshotAntes, "El snapshot neutral del reporte debe construirse.");
        string jsonAntes = JsonSerializer.Serialize(snapshotAntes, snapshotAntes.GetType());

        escenario.AplicarTemaDosVeces();

        object? snapshotDespues = escenario.CapturarSnapshotReporte();
        Assert.IsNotNull(snapshotDespues);
        Assert.AreEqual(jsonAntes, JsonSerializer.Serialize(snapshotDespues, snapshotDespues.GetType()),
            "El tema no altera el snapshot neutral de columnas/estilos del reporte.");
    }

    // ═════════════════════════════ Helpers ═════════════════════════════

    private static void VerificarEncabezado(
        EstadoColumnaPrograma columna,
        Color fondo,
        Color fuente,
        string caso)
    {
        Assert.AreEqual(fondo.ToArgb(), columna.HeaderBackColor,
            $"Encabezado de {caso}: fondo esperado {fondo}.");
        Assert.AreEqual(fuente.ToArgb(), columna.HeaderForeColor,
            $"Encabezado de {caso}: tinta esperada {fuente}.");
    }

    private static void AssertColumnasIguales(
        IReadOnlyDictionary<string, EstadoColumnaPrograma> esperadas,
        IReadOnlyDictionary<string, EstadoColumnaPrograma> actuales,
        string mensaje)
    {
        CollectionAssert.AreEquivalent(esperadas.Keys.ToList(), actuales.Keys.ToList(), mensaje);

        foreach (var par in esperadas)
            Assert.AreEqual(par.Value, actuales[par.Key], $"{mensaje} Columna: {par.Key}.");
    }
}
