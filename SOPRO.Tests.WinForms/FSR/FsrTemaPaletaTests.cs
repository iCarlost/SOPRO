using System;
using System.Drawing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.FSR;

/// <summary>
/// Issue #217 — contraste de los pares de roles que usa el tema de FSR, para
/// los tres presets. La paleta se resuelve con <see cref="SoproTheme.GetPalette"/>
/// (objeto de valor inmutable) y NUNCA se activa ni muta la paleta global del
/// proceso: estos tests no construyen formularios ni cambian
/// <c>SoproTheme.InitializePalette</c>.
///
/// Cubre el header (OnHeader/SubtitleText sobre HeaderDark), la barra inferior
/// (Brand/Muted sobre SecondaryBg), grupos y editores (Ink2/Ink sobre Surface),
/// botones primario y destructivo (OnBrand sobre RibbonActive, BrandHover,
/// RibbonDown y Error) y los estados de Restaurar (Ink2 sobre HoverBg y SelBg).
/// </summary>
[TestClass]
public class FsrTemaPaletaTests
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
    public void BarraInferior_UsaBrandYMutedLegiblesSobreSecondaryBg(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Brand, paleta.SecondaryBg,
            $"{presetId}: Brand sobre SecondaryBg (FSR y resultado)");
        AssertarContraste(paleta.Muted, paleta.SecondaryBg,
            $"{presetId}: Muted sobre SecondaryBg (adimensional)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GruposYEditores_UsanInk2EInkLegiblesSobreSurface(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink2, paleta.Surface,
            $"{presetId}: Ink2 sobre Surface (rótulos y grupos)");
        AssertarContraste(paleta.Ink, paleta.Surface,
            $"{presetId}: Ink sobre Surface (editores numéricos)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void BotonesPrimarioYDestructivo_UsanOnBrandLegible(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.OnBrand, paleta.RibbonActive,
            $"{presetId}: OnBrand sobre RibbonActive (Aplicar)");
        AssertarContraste(paleta.OnBrand, paleta.BrandHover,
            $"{presetId}: OnBrand sobre BrandHover (Aplicar hover)");
        AssertarContraste(paleta.OnBrand, paleta.RibbonDown,
            $"{presetId}: OnBrand sobre RibbonDown (presionado)");
        AssertarContraste(paleta.OnBrand, paleta.Error,
            $"{presetId}: OnBrand sobre Error (Cerrar)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Restaurar_UsaInk2LegibleEnSusEstados(string presetId)
    {
        SoproTemaPaleta paleta = Paleta(presetId);

        AssertarContraste(paleta.Ink2, paleta.HoverBg,
            $"{presetId}: Ink2 sobre HoverBg (Restaurar hover)");
        AssertarContraste(paleta.Ink2, paleta.SelBg,
            $"{presetId}: Ink2 sobre SelBg (Restaurar presionado)");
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
