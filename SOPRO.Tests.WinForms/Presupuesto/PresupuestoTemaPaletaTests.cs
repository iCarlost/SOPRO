using System;
using System.Drawing;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #223 — contraste de los pares de roles que consume el tema de
/// Presupuesto, en los tres presets. Resuelve paletas inmutables con
/// <see cref="SoproTheme.GetPalette"/> y NUNCA activa ni muta la paleta global
/// del proceso.
///
/// Cubre SOLO los pares que consume el formulario: subtítulo sobre HeaderDark,
/// comandos/cierre sobre SecondaryBg, encabezados de columna y fila sobre
/// HeaderBg, selección (OnSelection/SelBg), estado sobre HeaderBg y el contorno
/// de affordance BrandMd (no textual ≥3:1) sobre las bandas del renderer.
/// </summary>
[TestClass]
public class PresupuestoTemaPaletaTests
{
    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Header_UsaSubtitleLegibleSobreHeaderDark(string presetId)
    {
        SoproTemaPaleta p = Paleta(presetId);

        AssertarContraste(p.SubtitleText, p.HeaderDark, true, $"{presetId}: SubtitleText sobre HeaderDark");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ToolbarYCierre_UsanRolesLegiblesSobreSecondaryBg(string presetId)
    {
        SoproTemaPaleta p = Paleta(presetId);

        AssertarContraste(p.Ink, p.SecondaryBg, true, $"{presetId}: Ink sobre SecondaryBg (comandos)");
        AssertarContraste(p.Ink2, p.SecondaryBg, true, $"{presetId}: Ink2 sobre SecondaryBg (workspace)");
        AssertarContraste(p.Muted, p.SecondaryBg, true, $"{presetId}: Muted sobre SecondaryBg (cierre)");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GridYStatus_UsanRolesLegiblesSobreHeaderBg(string presetId)
    {
        SoproTemaPaleta p = Paleta(presetId);

        AssertarContraste(p.Ink, p.HeaderBg, true, $"{presetId}: Ink sobre HeaderBg (encabezado de columna)");
        AssertarContraste(p.Ink2, p.HeaderBg, true, $"{presetId}: Ink2 sobre HeaderBg (encabezado de fila)");
        AssertarContraste(p.Muted, p.HeaderBg, true, $"{presetId}: Muted sobre HeaderBg (status)");
        AssertarContraste(p.OnSelection, p.SelBg, true, $"{presetId}: OnSelection sobre SelBg");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ContornoDeAffordance_EsVisibleComoElementoNoTextual(string presetId)
    {
        SoproTemaPaleta p = Paleta(presetId);

        AssertarContraste(p.BrandMd, p.SecondaryBg, false, $"{presetId}: BrandMd sobre SecondaryBg");
        AssertarContraste(p.BrandMd, p.HoverBg, false, $"{presetId}: BrandMd sobre HoverBg");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void HeaderYToolbar_SonSuperficiesDistintas(string presetId)
    {
        SoproTemaPaleta p = Paleta(presetId);

        Assert.AreNotEqual(p.HeaderDark.ToArgb(), p.SecondaryBg.ToArgb(),
            $"{presetId}: el header y la toolbar no comparten superficie.");
    }

    [TestMethod]
    public void ResolverLosTresPresets_NoMutaLaPaletaGlobalDelProceso()
    {
        SoproTemaPreset previo = SoproTheme.CurrentPalette.Preset;

        foreach (string id in new[] { "claro-azul", "grafito", "claro-verde" })
            _ = Paleta(id);

        Assert.AreEqual(previo, SoproTheme.CurrentPalette.Preset,
            "GetPalette es solo lectura; no debe activar/mezclar la paleta del proceso.");
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static SoproTemaPaleta Paleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return SoproTheme.GetPalette(preset);
    }

    private static void AssertarContraste(
        Color frente,
        Color fondo,
        bool texto,
        string contexto)
    {
        double minimo = texto ? 4.5 : 3.0;
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1).");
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
