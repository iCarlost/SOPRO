using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Matrices;

/// <summary>
/// Issue #271: las dos tablas de matrices (grid de componentes de
/// <see cref="FormEditarMatriz"/> y del panel embebido
/// <see cref="PanelMatricesEmbebido"/>) resuelven su chrome contra la paleta
/// activa del proceso en los tres presets (Azul claro, Grafito, Verde claro).
///
/// El tema es SOLO pintura: no altera geometría, columnas, edición,
/// selección, copiado ni los formatos de dato del usuario (moneda, N6,
/// alineaciones). La paleta es GLOBAL al proceso: la clase está marcada
/// [DoNotParallelize] y cada escenario restaura el preset y la cultura previos.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye controles WinForms.
public class MatricesTablasTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tablas de matrices construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Editor_LaTablaDeComponentesUsaLosTokensDeLaPaleta(string presetId)
    {
        using var escenario = new EscenarioTablas(Preset(presetId));
        SoproTemaPaleta paleta = escenario.Paleta;
        DataGridView grid = escenario.GridEditor;
        string contexto = $"{presetId}: editor";

        AssertarTokensDeTabla(grid, paleta, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void PanelEmbebido_LaTablaDeComponentesUsaLosTokensDeLaPaleta(string presetId)
    {
        using var escenario = new EscenarioTablas(Preset(presetId));
        SoproTemaPaleta paleta = escenario.Paleta;
        DataGridView grid = escenario.GridPanel;
        string contexto = $"{presetId}: panel";

        AssertarTokensDeTabla(grid, paleta, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tablas_ContrasteAccesibleEnLosTresPresets(string presetId)
    {
        using var escenario = new EscenarioTablas(Preset(presetId));
        SoproTemaPaleta paleta = escenario.Paleta;
        string contexto = $"{presetId}: contraste";

        // Texto de celdas y primer plano de selección: AA de texto (4.5:1)
        // sobre su fondo; borde de celda activa: no textual (3:1).
        AssertarContraste(paleta.Ink2, paleta.Surface, 4.5, $"{contexto}: texto de celda");
        AssertarContraste(paleta.OnSelection, paleta.SelBg, 4.5, $"{contexto}: texto de selección");
        AssertarContraste(paleta.Ink, paleta.HeaderBg, 4.5, $"{contexto}: encabezado");
        AssertarContraste(paleta.BrandMd, paleta.SelBg, 3.0, $"{contexto}: borde de celda activa");
        AssertarContraste(paleta.Error, paleta.Surface, 4.5, $"{contexto}: glifo eliminar");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Editor_ElTemaNoTocaGeometriaColumnasNiFormatosDeDato(string presetId)
    {
        using var escenario = new EscenarioTablas(Preset(presetId));
        DataGridView grid = escenario.GridEditor;
        string contexto = $"{presetId}: editor contratada";

        Assert.AreEqual(new Size(860, 454), grid.Size, $"{contexto}: el viewport del grid no cambia.");
        Assert.AreEqual(new Point(20, 76), grid.Location, $"{contexto}: el grid conserva su posición.");
        Assert.AreEqual(30, grid.RowTemplate.Height, $"{contexto}: el alto de fila se conserva.");
        CollectionAssert.AreEqual(
            new[] { "colTipo", "colClave", "colDescripcion", "colUnidad", "colCantidad", "colPU", "colImporte", "colEliminar" },
            grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Name).ToArray(),
            $"{contexto}: columnas y orden intactos.");

        var cantidad = grid.Columns["colCantidad"]!.DefaultCellStyle;
        Assert.AreEqual("N6", cantidad.Format, $"{contexto}: el formato N6 de Cantidad se conserva.");
        Assert.AreEqual(DataGridViewContentAlignment.MiddleRight, cantidad.Alignment,
            $"{contexto}: la alineación de Cantidad se conserva.");
        Assert.AreEqual(DataGridViewContentAlignment.MiddleRight,
            grid.Columns["colImporte"]!.DefaultCellStyle.Alignment,
            $"{contexto}: la alineación de Importe se conserva.");

        Assert.IsFalse(grid.ReadOnly, $"{contexto}: la tabla sigue editable.");
        Assert.AreEqual(DataGridViewEditMode.EditOnKeystrokeOrF2, grid.EditMode,
            $"{contexto}: el modo de edición se conserva.");
        Assert.AreEqual(DataGridViewSelectionMode.CellSelect, grid.SelectionMode,
            $"{contexto}: la selección por celda se conserva.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void PanelEmbebido_ElTemaNoTocaGeometriaColumnasNiEdicion(string presetId)
    {
        using var escenario = new EscenarioTablas(Preset(presetId));
        DataGridView grid = escenario.GridPanel;
        string contexto = $"{presetId}: panel contratado";

        Assert.IsFalse(grid.RowHeadersVisible, $"{contexto}: la geometría compacta se conserva.");
        Assert.AreEqual(28, grid.RowTemplate.Height, $"{contexto}: el alto de fila compacto se conserva.");
        Assert.AreEqual(SoproUiMetrics.GridHeaderHeight, grid.ColumnHeadersHeight,
            $"{contexto}: el alto de encabezado se conserva.");
        Assert.AreEqual(DataGridViewCellBorderStyle.SingleHorizontal, grid.CellBorderStyle,
            $"{contexto}: la rejilla solo horizontal del panel se conserva.");
        Assert.AreEqual(DataGridViewAutoSizeColumnMode.Fill,
            grid.Columns["ColDesc"]!.AutoSizeMode,
            $"{contexto}: la columna Descripción sigue absorbiendo el espacio sobrante.");
        CollectionAssert.AreEqual(
            new[]
            {
                "ColTipo", "ColClave", "ColDesc", "ColUnidad", "ColCantidad",
                "ColPU", "ColImporte", "ColId", "ColEliminar",
            },
            grid.Columns.Cast<DataGridViewColumn>().Select(c => c.Name).ToArray(),
            $"{contexto}: columnas y orden intactos.");

        Assert.IsFalse(grid.ReadOnly, $"{contexto}: la tabla sigue editable.");
        Assert.AreEqual(DataGridViewEditMode.EditOnKeystrokeOrF2, grid.EditMode,
            $"{contexto}: el modo de edición se conserva.");
        Assert.AreEqual(DataGridViewSelectionMode.CellSelect, grid.SelectionMode,
            $"{contexto}: la selección por celda se conserva.");
        Assert.AreEqual(DataGridViewClipboardCopyMode.Disable, grid.ClipboardCopyMode,
            $"{contexto}: el copiado nativo sigue cedido a DgvCeldaHelper.");
    }

    [TestMethod]
    public void Editor_ElFormateoDeMonedaDelUsuarioSigueVivoTrasElTema()
    {
        using var escenario = new EscenarioTablas(SoproTemaPreset.ClaroAzul);
        DataGridView grid = escenario.GridEditor;
        var culturaPrevia = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            int fila = grid.Rows.Add();
            grid.Rows[fila].Cells["colPU"].Value = 123.456m;

            string esperado = 123.456m.ToString("C2", CultureInfo.InvariantCulture);
            Assert.AreEqual(esperado, grid.Rows[fila].Cells["colPU"].FormattedValue?.ToString(),
                "El CellFormatting de moneda sigue resolviendo los importes tras tematizar.");
        }
        finally
        {
            CultureInfo.CurrentCulture = culturaPrevia;
        }
    }

    [TestMethod]
    public void BordeDeCeldaActiva_EsUnTokenResueltoDeLaPaleta()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        try
        {
            foreach (SoproTemaPreset preset in new[]
                     {
                         SoproTemaPreset.ClaroAzul, SoproTemaPreset.Grafito, SoproTemaPreset.ClaroVerde,
                         SoproTemaPreset.ClaroAzul,
                     })
            {
                SoproTheme.InitializePalette(preset);
                Assert.AreEqual(
                    SoproTheme.GetPalette(preset).BrandMd.ToArgb(),
                    MatrizGridTema.BordeCeldaActiva.ToArgb(),
                    "El borde de celda activa de las tablas de matrices es BrandMd del preset.");
            }
        }
        finally
        {
            SoproTheme.InitializePalette(presetPrevio);
        }
    }

    [TestMethod]
    public void Escenario_RestauraLaPaletaYLaCulturaPrevias()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        var culturaPrevia = CultureInfo.CurrentCulture;
        var culturaUiPrevia = CultureInfo.CurrentUICulture;

        using (var escenario = new EscenarioTablas(SoproTemaPreset.ClaroVerde))
        {
            AssertarTokensDeTabla(escenario.GridPanel, escenario.Paleta, "restauración: panel");
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario restaura EXACTAMENTE la paleta previa del proceso.");
        Assert.AreEqual(culturaPrevia.Name, CultureInfo.CurrentCulture.Name,
            "El escenario restaura la cultura previa.");
        Assert.AreEqual(culturaUiPrevia.Name, CultureInfo.CurrentUICulture.Name,
            "El escenario restaura la cultura de UI previa.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarTokensDeTabla(DataGridView grid, SoproTemaPaleta paleta, string contexto)
    {
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{contexto}: el fondo de la tabla es Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{contexto}: las líneas de la tabla son GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{contexto}: los encabezados siguen bajo el tema (sin estilos visuales del sistema).");

        var encabezado = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezado.BackColor.ToArgb(),
            $"{contexto}: el fondo de encabezado es HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezado.ForeColor.ToArgb(),
            $"{contexto}: el texto de encabezado es Ink.");
        Assert.AreEqual(SoproTheme.Fonts.GridHeader, encabezado.Font,
            $"{contexto}: la tipografía de encabezado es GridHeader (misma métrica histórica).");

        var baseStyle = grid.DefaultCellStyle;
        Assert.AreEqual(paleta.Ink2.ToArgb(), baseStyle.ForeColor.ToArgb(),
            $"{contexto}: el texto de celda es Ink2.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), baseStyle.SelectionBackColor.ToArgb(),
            $"{contexto}: el fondo de selección es SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), baseStyle.SelectionForeColor.ToArgb(),
            $"{contexto}: el primer plano de selección es OnSelection.");

        var altStyle = grid.AlternatingRowsDefaultCellStyle;
        Assert.AreEqual(paleta.RowAlt.ToArgb(), altStyle.BackColor.ToArgb(),
            $"{contexto}: la fila alterna es RowAlt.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), altStyle.SelectionBackColor.ToArgb(),
            $"{contexto}: la selección sobre fila alterna es SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), altStyle.SelectionForeColor.ToArgb(),
            $"{contexto}: el texto de selección sobre fila alterna es OnSelection.");

        var colEliminar = grid.Columns.Cast<DataGridViewColumn>().Single(c =>
            c.Name is "colEliminar" or "ColEliminar");
        Assert.AreEqual(paleta.Error.ToArgb(), colEliminar.DefaultCellStyle.ForeColor.ToArgb(),
            $"{contexto}: el glifo de eliminar usa el token Error de la paleta.");
    }

    private static void AssertarContraste(Color frente, Color fondo, double minimo, string concepto)
    {
        double ratio = Contraste(frente, fondo);
        Assert.IsTrue(ratio >= minimo,
            $"{concepto}: contraste {ratio:F2}:1 < {minimo}:1 (frente={frente}, fondo={fondo}).");
    }

    private static double Contraste(Color a, Color b)
    {
        double la = Luminancia(a);
        double lb = Luminancia(b);
        double clara = Math.Max(la, lb);
        double oscura = Math.Min(la, lb);
        return (clara + 0.05) / (oscura + 0.05);
    }

    private static double Luminancia(Color color)
    {
        double Canal(int valor)
        {
            double normalizado = valor / 255.0;
            return normalizado <= 0.03928
                ? normalizado / 12.92
                : Math.Pow((normalizado + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    /// <summary>
    /// Levanta el editor de matriz y el panel embebido sobre la misma base
    /// temporal, con la paleta del preset activa DURANTE la construcción (el
    /// tema se resuelve al construir). Restaura la paleta y el proyecto global
    /// de FormatoHelper al liberar.
    /// </summary>
    private sealed class EscenarioTablas : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(), $"sopro_tablas_tema_{Guid.NewGuid():N}");
        private readonly SOPROContext _context;
        private readonly FormEditarMatriz _editor;
        private readonly PanelMatricesEmbebido _panel;
        private readonly Form _host;
        private readonly SoproTemaPaleta _paleta;
        private readonly SoproTemaPreset _presetPrevio;
        private readonly Proyecto? _proyectoGlobalPrevio;

        public EscenarioTablas(SoproTemaPreset preset)
        {
            _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
            _presetPrevio = SoproTheme.CurrentPalette.Preset;
            SoproTheme.InitializePalette(preset);
            _paleta = SoproTheme.GetPalette(preset);

            Directory.CreateDirectory(_root);
            _context = new SOPROContext(Path.Combine(_root, "catalogo-temporal.db"));
            _context.Database.EnsureCreated();

            Proyecto proyecto = new Proyecto
            {
                Nombre = "Proyecto tema tablas de matrices",
                Descripcion = string.Empty,
                Ubicacion = string.Empty,
                Convocante = string.Empty,
                Contratista = string.Empty,
                ApoderadoLegal = string.Empty,
                FechaInicio = new DateTime(2026, 1, 1),
                FechaTermino = new DateTime(2026, 1, 31),
                PlazoEjecucion = 31,
                DecimalesCantidad = 2,
                DecimalesImporte = 2,
                DecimalesPorcentaje = 4,
                FechaCreacion = new DateTime(2026, 1, 1),
                FechaModificacion = new DateTime(2026, 1, 1),
            };
            _context.Proyectos.Add(proyecto);
            _context.SaveChanges();

            _editor = new FormEditarMatriz(_context, proyecto.Id)
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-4000, -4000),
                ShowInTaskbar = false,
            };
            _panel = new PanelMatricesEmbebido(_context, proyecto.Id);
            // El panel vive hospedado y mostrado fuera de pantalla: su modo Fill
            // de Descripción depende del viewport real (AjustarColumnasSegunViewport).
            _host = new Form
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-4000, -4000),
                ShowInTaskbar = false,
                ClientSize = new Size(800, 400),
            };
            _host.Controls.Add(_panel);
            _host.Show();
            for (int i = 0; i < 5; i++)
                System.Windows.Forms.Application.DoEvents();
        }

        public SoproTemaPaleta Paleta => _paleta;

        public DataGridView GridEditor => _editor.DgvComponentesParaPrueba;

        public DataGridView GridPanel => _panel.GridComponentesParaPrueba;

        public void Dispose()
        {
            _host.Dispose();
            _editor.Dispose();
            _panel.Dispose();
            _context.Database.EnsureDeleted();
            _context.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
            }

            // Restaurar la paleta del proceso y el proyecto global de FormatoHelper
            // tal como estaban antes del escenario.
            SoproTheme.InitializePalette(_presetPrevio);
            if (!ReferenceEquals(LeerProyectoGlobalFormato(), _proyectoGlobalPrevio))
                EstablecerProyectoGlobal(_proyectoGlobalPrevio);
        }

        private static Proyecto? LeerProyectoGlobalFormato()
            => (Proyecto?)typeof(FormatoHelper)
                .GetField("_proyectoActual", BindingFlags.Static | BindingFlags.NonPublic)
                ?.GetValue(null);

        private static void EstablecerProyectoGlobal(Proyecto? proyecto)
            => typeof(FormatoHelper)
                .GetField("_proyectoActual", BindingFlags.Static | BindingFlags.NonPublic)
                ?.SetValue(null, proyecto);
    }
}
