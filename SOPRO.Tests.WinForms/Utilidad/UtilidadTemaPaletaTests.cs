using System;
using System.Drawing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Utilidad;

/// <summary>
/// Issue #215 — legibilidad de los roles de paleta que consume FormUtilidad
/// (header, toolbar, tarjetas y texto) en los TRES presets. No muta la paleta
/// activa del proceso: resuelve cada preset con <c>SoproTheme.GetPalette</c>,
/// así que no depende del orden de ejecución ni del preset del equipo.
/// </summary>
[TestClass]
public class UtilidadTemaPaletaTests
{
    private static readonly SoproTemaPreset[] Presets =
    {
        SoproTemaPreset.ClaroAzul,
        SoproTemaPreset.Grafito,
        SoproTemaPreset.ClaroVerde,
    };

    [TestMethod]
    public void HeaderYSubtitulo_LegiblesSobreLaBandaOscura()
    {
        foreach (SoproTemaPreset preset in Presets)
        {
            SoproTemaPaleta p = SoproTheme.GetPalette(preset);

            AssertContraste(p.OnHeader, p.HeaderDark, 4.5, $"{preset}: título sobre header");
            AssertContraste(p.SubtitleText, p.HeaderDark, 4.5,
                $"{preset}: subtítulo de proyecto sobre header");
        }
    }

    [TestMethod]
    public void ContenidoYTarjetas_LegiblesSobreLaSuperficie()
    {
        foreach (SoproTemaPreset preset in Presets)
        {
            SoproTemaPaleta p = SoproTheme.GetPalette(preset);

            AssertContraste(p.Ink, p.Surface, 4.5, $"{preset}: valor de dato sobre tarjeta");
            AssertContraste(p.Ink2, p.Surface, 4.5, $"{preset}: rótulo sobre tarjeta");
            AssertContraste(p.Muted, p.Surface, 4.5, $"{preset}: ayuda/nota sobre tarjeta");
        }
    }

    [TestMethod]
    public void ComandosDeToolbar_LegiblesEnReposoSobreLaBanda()
    {
        foreach (SoproTemaPreset preset in Presets)
        {
            SoproTemaPaleta p = SoproTheme.GetPalette(preset);

            AssertContraste(p.Ink2, p.SecondaryBg, 4.5,
                $"{preset}: comando sobre toolbar");
            AssertContraste(p.Ink, p.SecondaryBg, 4.5,
                $"{preset}: comando de acción sobre toolbar");
            AssertContraste(p.Muted, p.SecondaryBg, 4.5,
                $"{preset}: salida apagada sobre toolbar");
        }
    }

    [TestMethod]
    public void ContornoDeMarca_ContrastaEnEstadosHoverYPresionado()
    {
        foreach (SoproTemaPreset preset in Presets)
        {
            SoproTemaPaleta p = SoproTheme.GetPalette(preset);

            AssertContraste(p.BrandMd, p.HoverBg, 3.0,
                $"{preset}: contorno de marca sobre hover de toolbar");
            AssertContraste(p.BrandMd, p.RibbonPressed, 3.0,
                $"{preset}: contorno de marca sobre toolbar presionada");
        }
    }

    [TestMethod]
    public void HeaderYToolbar_SonSuperficiesDistintas()
    {
        foreach (SoproTemaPreset preset in Presets)
        {
            SoproTemaPaleta p = SoproTheme.GetPalette(preset);

            Assert.AreNotEqual(p.HeaderDark.ToArgb(), p.SecondaryBg.ToArgb(),
                $"{preset}: el formulario distingue banda de título de banda de comandos.");
        }
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    private static void AssertContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= minimo, $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    private static double Contraste(Color a, Color b)
    {
        double la = Luminancia(a);
        double lb = Luminancia(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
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
