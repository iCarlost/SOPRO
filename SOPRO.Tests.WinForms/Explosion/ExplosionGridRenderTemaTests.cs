using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Explosion;

/// <summary>
/// Issue #221 — el encabezado del grid de Explosión se pinta a mano en
/// <see cref="ExplosionGridRenderService.PaintHeader"/>. El tema debe usar la
/// paleta como FALLBACK (HeaderBg/Ink) cuando la columna no define color o
/// trae el centinela histórico #FFFFFF/#000000, y respetar el color explícito
/// del usuario. Estos tests ejercitan el camino de pintado REAL sobre un
/// bitmap: no agregan ninguna costura al producto.
/// </summary>
[STATestClass]
[DoNotParallelize] // El fallback resuelve SoproTheme.Colors contra la paleta global del proceso.
public class ExplosionGridRenderTemaTests
{
    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void PaintHeader_SinColorConfigurado_UsaHeaderBgEInkDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var paletaActiva = new PaletaActiva(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarFallbackDePaleta(
            new ColumnaExplosion(),
            paleta,
            $"{preset}: columna con los valores por defecto del modelo");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void PaintHeader_ConCentinelasVacioBlancoYNegro_UsaLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var paletaActiva = new PaletaActiva(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarFallbackDePaleta(
            new ColumnaExplosion { ColorFondo = string.Empty, ColorFuente = string.Empty },
            paleta,
            $"{preset}: colores vacíos");

        AssertarFallbackDePaleta(
            new ColumnaExplosion { ColorFondo = "#FFFFFF", ColorFuente = "#000000" },
            paleta,
            $"{preset}: centinelas #FFFFFF/#000000");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void PaintHeader_ColorExplicitoDelUsuario_GanaSobreLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var paletaActiva = new PaletaActiva(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        var colDef = new ColumnaExplosion
        {
            ColorFondo = "#123456",
            ColorFuente = "#FEDCBA",
            NombreFuente = "Segoe UI",
            TamanoFuente = 28,
        };

        using Bitmap lienzo = Pintar(colDef, out bool manejado);
        Assert.IsTrue(manejado, $"{preset}: PaintHeader debe manejar el encabezado.");

        Assert.AreEqual(Color.FromArgb(0x12, 0x34, 0x56).ToArgb(), lienzo.GetPixel(2, 2).ToArgb(),
            $"{preset}: el fondo explícito del usuario gana sobre HeaderBg.");

        int pixelesTexto = ContarCercanos(
            lienzo,
            new Rectangle(5, 1, lienzo.Width - 7, lienzo.Height - 3),
            Color.FromArgb(0xFE, 0xDC, 0xBA),
            tolerancia: 12);

        Assert.IsTrue(pixelesTexto >= 8,
            $"{preset}: el texto explícito del usuario gana sobre Ink (píxeles encontrados: {pixelesTexto}).");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void AssertarFallbackDePaleta(
        ColumnaExplosion colDef, SoproTemaPaleta paleta, string contexto)
    {
        colDef.NombreFuente = "Segoe UI";
        colDef.TamanoFuente = 28;

        using Bitmap lienzo = Pintar(colDef, out bool manejado);
        Assert.IsTrue(manejado, $"{contexto}: PaintHeader debe manejar el encabezado.");

        Assert.AreEqual(paleta.HeaderBg.ToArgb(), lienzo.GetPixel(2, 2).ToArgb(),
            $"{contexto}: el fondo cae a HeaderBg de la paleta.");
        Assert.AreEqual(paleta.GridLine.ToArgb(),
            lienzo.GetPixel(lienzo.Width / 2, lienzo.Height - 1).ToArgb(),
            $"{contexto}: el hairline inferior cae a GridLine de la paleta.");

        int pixelesTexto = ContarCercanos(
            lienzo,
            new Rectangle(5, 1, lienzo.Width - 7, lienzo.Height - 3),
            paleta.Ink,
            tolerancia: 12);

        Assert.IsTrue(pixelesTexto >= 8,
            $"{contexto}: el texto cae a Ink de la paleta (píxeles encontrados: {pixelesTexto}).");
    }

    private static Bitmap Pintar(ColumnaExplosion colDef, out bool manejado)
    {
        var lienzo = new Bitmap(360, 56);
        using Graphics graphics = Graphics.FromImage(lienzo);
        graphics.Clear(Color.Fuchsia);
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var bounds = new Rectangle(0, 0, lienzo.Width, lienzo.Height);
        using var grid = new DataGridView();
        grid.Columns.Add(new DataGridViewTextBoxColumn());

        var args = new DataGridViewCellPaintingEventArgs(
            grid,
            graphics,
            bounds,
            bounds,
            rowIndex: -1,
            columnIndex: 0,
            DataGridViewElementStates.Visible,
            "Clave",
            "Clave",
            string.Empty,
            new DataGridViewCellStyle(),
            new DataGridViewAdvancedBorderStyle(),
            DataGridViewPaintParts.All);

        manejado = new ExplosionGridRenderService().PaintHeader(args, colDef);
        graphics.Flush();
        return lienzo;
    }

    private static int ContarCercanos(Bitmap lienzo, Rectangle area, Color esperado, int tolerancia)
    {
        int encontrados = 0;
        int limiteDerecho = Math.Min(area.Right, lienzo.Width);
        int limiteInferior = Math.Min(area.Bottom, lienzo.Height);

        for (int y = Math.Max(0, area.Top); y < limiteInferior; y++)
        {
            for (int x = Math.Max(0, area.Left); x < limiteDerecho; x++)
            {
                Color pixel = lienzo.GetPixel(x, y);
                if (Math.Abs(pixel.R - esperado.R) <= tolerancia
                    && Math.Abs(pixel.G - esperado.G) <= tolerancia
                    && Math.Abs(pixel.B - esperado.B) <= tolerancia)
                {
                    encontrados++;
                }
            }
        }

        return encontrados;
    }

    private sealed class PaletaActiva : IDisposable
    {
        private readonly SoproTemaPreset _previa;

        public PaletaActiva(SoproTemaPreset preset)
        {
            _previa = SoproTheme.CurrentPalette.Preset;
            SoproTheme.InitializePalette(preset);
        }

        public void Dispose() => SoproTheme.InitializePalette(_previa);
    }
}
