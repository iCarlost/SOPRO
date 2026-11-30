using System;
using System.Drawing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Financiamiento;

/// <summary>
/// Issue #219 — contraste de los pares de roles que consume el tema de
/// Financiamiento, para los tres presets. La paleta se resuelve con
/// <see cref="SoproTheme.GetPalette"/> (objeto de valor inmutable) y NUNCA se
/// activa ni muta la paleta global del proceso: estos tests no construyen
/// formularios ni llaman a <c>SoproTheme.InitializePalette</c>.
///
/// Se cubren el header (OnHeader/SubtitleText sobre HeaderDark), la toolbar
/// (Ink/Ink2/Muted sobre SecondaryBg), las tarjetas y editores (Ink2/Ink
/// sobre Surface), la barra de estado (Muted sobre HeaderBg), el encabezado
/// del grid (Ink sobre HeaderBg) y la advertencia fija DarkOrange sobre
/// HeaderDark. El tema de Financiamiento NO repinta el cuerpo del grid ni la
/// selección: esos roles de datos no se consumen aquí.
/// </summary>
[TestClass]
public class FinanciamientoTemaPaletaTests
{
    private const double ContrasteMinimo = 4.5;

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Header_UsaRolesLegiblesSobreHeaderDark(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.OnHeader, paleta.HeaderDark,
            $"{presetId}: OnHeader sobre HeaderDark");
        AssertarContraste(paleta.SubtitleText, paleta.HeaderDark,
            $"{presetId}: SubtitleText sobre HeaderDark");
        AssertarContraste(Color.DarkOrange, paleta.HeaderDark,
            $"{presetId}: DarkOrange de la advertencia sobre HeaderDark");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ToolbarYStatus_UsanRolesLegiblesSobreSusBandas(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink, paleta.SecondaryBg,
            $"{presetId}: Ink sobre SecondaryBg (comandos)");
        AssertarContraste(paleta.Ink2, paleta.SecondaryBg,
            $"{presetId}: Ink2 sobre SecondaryBg (rótulos)");
        AssertarContraste(paleta.Muted, paleta.SecondaryBg,
            $"{presetId}: Muted sobre SecondaryBg (Cerrar)");
        AssertarContraste(paleta.Muted, paleta.HeaderBg,
            $"{presetId}: Muted sobre HeaderBg (status)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TarjetasYEditores_UsanInk2EInkLegiblesSobreSurface(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink2, paleta.Surface,
            $"{presetId}: Ink2 sobre Surface (rótulos y grupos)");
        AssertarContraste(paleta.Ink, paleta.Surface,
            $"{presetId}: Ink sobre Surface (editores y valores)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Grid_UsaRolLegibleEnElEncabezado(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink, paleta.HeaderBg,
            $"{presetId}: Ink sobre HeaderBg (encabezado del grid)");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static SoproTemaPaleta Paleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return SoproTheme.GetPalette(preset);
    }

    private static void AssertarContraste(Color frente, Color fondo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= ContrasteMinimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {ContrasteMinimo:F1}:1).");
    }

    private static double Contraste(Color frente, Color fondo)
    {
        double lf = Luminancia(frente);
        double lb = Luminancia(fondo);
        return (Math.Max(lf, lb) + 0.05) / (Math.Min(lf, lb) + 0.05);
    }

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }
}
