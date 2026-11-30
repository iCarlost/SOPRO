using System;
using System.Drawing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Explosion;

/// <summary>
/// Issue #221 — contraste de los pares de roles que consume el tema de
/// Explosión de Insumos en los tres presets. La paleta se resuelve con
/// <see cref="SoproTheme.GetPalette"/> (objeto de valor inmutable) y NUNCA se
/// activa ni muta la paleta global del proceso.
///
/// Cubre el header (OnHeader y SubtitleText sobre HeaderDark), el filtro y el
/// cierre secundario (Ink/Ink2 sobre Surface) y la rejilla (Ink/Ink2 sobre
/// HeaderBg y OnSelection sobre SelBg en los encabezados de fila). No se
/// prueban roles que el tema no consume (marca, zebra, SecondaryBg ni acentos
/// de dato).
/// </summary>
[TestClass]
public class ExplosionTemaPaletaTests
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
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FiltroYSuperficies_UsanInkEInk2LegiblesSobreSurface(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink, paleta.Surface,
            $"{presetId}: Ink sobre Surface (selector de filtro)");
        AssertarContraste(paleta.Ink2, paleta.Surface,
            $"{presetId}: Ink2 sobre Surface (rótulos secundarios)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Grid_UsaInkLegibleSobreHeaderBg(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink, paleta.HeaderBg,
            $"{presetId}: Ink sobre HeaderBg (encabezado del grid)");
        AssertarContraste(paleta.Ink2, paleta.HeaderBg,
            $"{presetId}: Ink2 sobre HeaderBg (encabezados de fila)");
        AssertarContraste(paleta.OnSelection, paleta.SelBg,
            $"{presetId}: OnSelection sobre SelBg (encabezado de fila seleccionado)");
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

    private static double Contraste(Color a, Color b)
    {
        static double Luminancia(Color color)
        {
            static double Canal(int valor)
            {
                double s = valor / 255d;
                return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
        }

        double la = Luminancia(a);
        double lb = Luminancia(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
