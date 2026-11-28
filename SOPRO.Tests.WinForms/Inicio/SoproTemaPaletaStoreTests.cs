using System;
using System.Drawing;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Inicio;

/// <summary>
/// Contrato del núcleo de temas (issues #203 y #213): datos de las tres
/// paletas (regresión exacta del azul histórico y del verde, IDs estables y
/// contraste WCAG AA de los roles semánticos) y persistencia local tolerante
/// del preset. Grafito es un preset CLARO desde #213: conserva su ID estable
/// (<c>grafito</c>) mientras su nombre visible pasa a "Grafito claro".
///
/// Estos tests NO tocan la paleta activa del proceso: resuelven paletas por
/// preset y usan carpetas temporales para el store, de modo que no dependen de
/// la preferencia real del desarrollador ni del orden de ejecución.
/// </summary>
[TestClass]
public class SoproTemaPaletaStoreTests
{
    // =====================================================================
    // Paletas: datos
    // =====================================================================

    [TestMethod]
    public void ClaroAzul_ReplicaExactamenteLosTokensVigentes()
    {
        var paleta = SoproTheme.GetPalette(SoproTemaPreset.ClaroAzul);

        Assert.AreEqual(SoproTemaPreset.ClaroAzul, paleta.Preset);
        Assert.AreEqual("claro-azul", paleta.Id);
        Assert.AreEqual("Azul claro", paleta.Nombre);

        // Marca
        AssertColor(0x1E, 0x40, 0xAF, paleta.Brand, nameof(paleta.Brand));
        AssertColor(0x1D, 0x4E, 0xD8, paleta.BrandMd, nameof(paleta.BrandMd));
        AssertColor(0x3B, 0x82, 0xF6, paleta.BrandLt, nameof(paleta.BrandLt));

        // Texto
        AssertColor(0x0A, 0x0F, 0x1E, paleta.Ink, nameof(paleta.Ink));
        AssertColor(0x1E, 0x29, 0x3B, paleta.Ink2, nameof(paleta.Ink2));
        AssertColor(0x4B, 0x5A, 0x72, paleta.Muted, nameof(paleta.Muted));

        // Fondos
        AssertColor(0xDB, 0xEA, 0xFE, paleta.BgBase, nameof(paleta.BgBase));
        AssertColor(0xE0, 0xE7, 0xFF, paleta.BgTint2, nameof(paleta.BgTint2));

        // Superficies
        AssertColor(0xFF, 0xFF, 0xFF, paleta.Surface, nameof(paleta.Surface));
        AssertColor(0xC7, 0xD7, 0xF0, paleta.SurfaceBorder, nameof(paleta.SurfaceBorder));

        // Rejilla
        AssertColor(0xF8, 0xFA, 0xFC, paleta.RowAlt, nameof(paleta.RowAlt));
        AssertColor(0xE2, 0xE8, 0xF0, paleta.GridLine, nameof(paleta.GridLine));
        AssertColor(0xDB, 0xEA, 0xFE, paleta.SelBg, nameof(paleta.SelBg));

        // Chrome
        AssertColor(0xFA, 0xFA, 0xFA, paleta.SidebarBg, nameof(paleta.SidebarBg));
        AssertColor(0xF0, 0xF0, 0xF3, paleta.SidebarHeaderBg, nameof(paleta.SidebarHeaderBg));
        AssertColor(0xC8, 0xC8, 0xC8, paleta.RibbonSeparator, nameof(paleta.RibbonSeparator));
        AssertColor(0x78, 0x78, 0x78, paleta.Disabled, nameof(paleta.Disabled));

        AssertColor(0x1E, 0x29, 0x3B, paleta.HeaderDark, nameof(paleta.HeaderDark));
        AssertColor(0x0F, 0x17, 0x2A, paleta.HeaderBottom, nameof(paleta.HeaderBottom));
        AssertColor(0xE2, 0xE8, 0xF0, paleta.RibbonText, nameof(paleta.RibbonText));
        AssertColor(0x33, 0x41, 0x55, paleta.RibbonHover, nameof(paleta.RibbonHover));
        AssertColor(0x1D, 0x4E, 0xD8, paleta.RibbonActive, nameof(paleta.RibbonActive));
        AssertColor(0x1E, 0x40, 0xAF, paleta.RibbonActiveHover, nameof(paleta.RibbonActiveHover));
        AssertColor(0x0F, 0x17, 0x2A, paleta.RibbonDown, nameof(paleta.RibbonDown));
        AssertColor(0x1E, 0x3A, 0x8A, paleta.RibbonActivePressed, nameof(paleta.RibbonActivePressed));
        AssertColor(0x94, 0xA3, 0xB8, paleta.RibbonDisabledIcon, nameof(paleta.RibbonDisabledIcon));
        AssertColor(0x47, 0x55, 0x69, paleta.RibbonSeparatorDark, nameof(paleta.RibbonSeparatorDark));
        AssertColor(0xF1, 0xF5, 0xF9, paleta.SidebarBg2, nameof(paleta.SidebarBg2));
        AssertColor(0xE2, 0xE8, 0xF0, paleta.SidebarHeaderBg2, nameof(paleta.SidebarHeaderBg2));
        AssertColor(0xCB, 0xD5, 0xE1, paleta.SidebarHairline, nameof(paleta.SidebarHairline));
        AssertColor(0x33, 0x41, 0x55, paleta.SidebarText, nameof(paleta.SidebarText));
        AssertColor(0x0F, 0x17, 0x2A, paleta.SidebarTextGroup, nameof(paleta.SidebarTextGroup));
        AssertColor(0xDB, 0xEA, 0xFE, paleta.SidebarActive, nameof(paleta.SidebarActive));

        AssertColor(0xCB, 0xD5, 0xE1, paleta.SubtitleText, nameof(paleta.SubtitleText));
        AssertColor(0xF1, 0xF5, 0xF9, paleta.HeaderBg, nameof(paleta.HeaderBg));
        AssertColor(0xF8, 0xFA, 0xFC, paleta.CenterBg, nameof(paleta.CenterBg));
        AssertColor(0xF1, 0xF5, 0xF9, paleta.SecondaryBg, nameof(paleta.SecondaryBg));
        AssertColor(0xE2, 0xE8, 0xF0, paleta.SecondaryHoverBg, nameof(paleta.SecondaryHoverBg));
        AssertColor(0x8A, 0x94, 0xA6, paleta.GlyphIdle, nameof(paleta.GlyphIdle));
        AssertColor(0xEA, 0xF2, 0xFF, paleta.HoverBg, nameof(paleta.HoverBg));

        // Glow conserva el alfa historico (sombra neutra sutil).
        Assert.AreEqual(Color.FromArgb(0x18, 0x0F, 0x17, 0x2A), paleta.Glow, nameof(paleta.Glow));

        // Roles semanticos nuevos: el azul historico usa blanco sobre marca y
        // tinta sobre la seleccion (mismo resultado visible que antes).
        AssertColor(0xFF, 0xFF, 0xFF, paleta.OnBrand, nameof(paleta.OnBrand));
        AssertColor(0xFF, 0xFF, 0xFF, paleta.OnHeader, nameof(paleta.OnHeader));
        AssertColor(0xB4, 0x23, 0x18, paleta.Error, nameof(paleta.Error));
        AssertColor(0x0A, 0x0F, 0x1E, paleta.OnSelection, nameof(paleta.OnSelection));
        AssertColor(0xDB, 0xEA, 0xFE, paleta.RibbonPressed, nameof(paleta.RibbonPressed));

        // Acentos de dato de Indirectos: el azul histórico conserva EXACTAMENTE
        // los colores fijos que estaban codificados en el Designer (issue #213).
        AssertColor(0x21, 0x96, 0xF3, paleta.AcentoInfo, nameof(paleta.AcentoInfo));
        AssertColor(0xFF, 0x98, 0x00, paleta.AcentoAviso, nameof(paleta.AcentoAviso));
        AssertColor(0x4C, 0xAF, 0x50, paleta.AcentoExito, nameof(paleta.AcentoExito));
    }

    /// <summary>
    /// Baseline aprobado de Grafito claro (issue #213): un preset CLARO con
    /// superficie blanca, fondos y chrome en piedra neutra sutil y banda de
    /// encabezado/ribbon en grafito oscuro neutro. Fija EXACTAMENTE todos los
    /// tokens resueltos del preset, de modo que cualquier deriva de color se
    /// detecte. Los acentos de dato de Indirectos se oscurecen SOLO aquí para
    /// dar ≥3:1 sobre el blanco; el resto de presets no los redefine.
    /// </summary>
    [TestMethod]
    public void GrafitoClaro_ConservaElBaselineAprobadoDeTokensActualizados()
    {
        var paleta = SoproTheme.GetPalette(SoproTemaPreset.Grafito);

        // Identidad estable: el ID de persistencia NO cambia con el nombre visible.
        Assert.AreEqual(SoproTemaPreset.Grafito, paleta.Preset);
        Assert.AreEqual("grafito", paleta.Id);
        Assert.AreEqual("Grafito claro", paleta.Nombre);

        // Marca.
        AssertTokenGrafitoClaro(0x1E, 0x40, 0xAF, paleta.Brand, nameof(paleta.Brand));
        AssertTokenGrafitoClaro(0x2C, 0x5B, 0xC4, paleta.BrandMd, nameof(paleta.BrandMd));
        AssertTokenGrafitoClaro(0x44, 0x79, 0xE0, paleta.BrandLt, nameof(paleta.BrandLt));
        AssertTokenGrafitoClaro(0x1E, 0x3A, 0x8A, paleta.BrandHover, nameof(paleta.BrandHover));

        // Texto.
        AssertTokenGrafitoClaro(0x1A, 0x1D, 0x21, paleta.Ink, nameof(paleta.Ink));
        AssertTokenGrafitoClaro(0x3A, 0x3F, 0x45, paleta.Ink2, nameof(paleta.Ink2));
        AssertTokenGrafitoClaro(0x56, 0x5E, 0x67, paleta.Muted, nameof(paleta.Muted));

        // Fondos y superficies claras.
        AssertTokenGrafitoClaro(0xEC, 0xEE, 0xF0, paleta.BgBase, nameof(paleta.BgBase));
        AssertTokenGrafitoClaro(0xF0, 0xF2, 0xF3, paleta.BgTint2, nameof(paleta.BgTint2));
        AssertTokenGrafitoClaro(0xFF, 0xFF, 0xFF, paleta.Surface, nameof(paleta.Surface));
        AssertTokenGrafitoClaro(0xD5, 0xD9, 0xDE, paleta.SurfaceBorder, nameof(paleta.SurfaceBorder));

        // Rejilla.
        AssertTokenGrafitoClaro(0xF4, 0xF6, 0xF7, paleta.RowAlt, nameof(paleta.RowAlt));
        AssertTokenGrafitoClaro(0xE3, 0xE6, 0xE9, paleta.GridLine, nameof(paleta.GridLine));
        AssertTokenGrafitoClaro(0xD3, 0xDC, 0xE3, paleta.SelBg, nameof(paleta.SelBg));
        AssertTokenGrafitoClaro(0x0B, 0x12, 0x20, paleta.OnSelection, nameof(paleta.OnSelection));

        // Chrome: sidebar y ribbon.
        AssertTokenGrafitoClaro(0xFA, 0xFA, 0xFB, paleta.SidebarBg, nameof(paleta.SidebarBg));
        AssertTokenGrafitoClaro(0xF0, 0xF1, 0xF3, paleta.SidebarHeaderBg, nameof(paleta.SidebarHeaderBg));
        AssertTokenGrafitoClaro(0xC9, 0xCE, 0xD4, paleta.RibbonSeparator, nameof(paleta.RibbonSeparator));
        AssertTokenGrafitoClaro(0x76, 0x7D, 0x85, paleta.Disabled, nameof(paleta.Disabled));

        AssertTokenGrafitoClaro(0x22, 0x27, 0x2E, paleta.HeaderDark, nameof(paleta.HeaderDark));
        AssertTokenGrafitoClaro(0x17, 0x1C, 0x22, paleta.HeaderBottom, nameof(paleta.HeaderBottom));
        AssertTokenGrafitoClaro(0xE2, 0xE8, 0xF0, paleta.RibbonText, nameof(paleta.RibbonText));
        AssertTokenGrafitoClaro(0x33, 0x3A, 0x43, paleta.RibbonHover, nameof(paleta.RibbonHover));
        AssertTokenGrafitoClaro(0x2F, 0x35, 0x3D, paleta.RibbonActive, nameof(paleta.RibbonActive));
        AssertTokenGrafitoClaro(0x27, 0x2C, 0x33, paleta.RibbonActiveHover, nameof(paleta.RibbonActiveHover));
        AssertTokenGrafitoClaro(0x1F, 0x24, 0x2A, paleta.RibbonDown, nameof(paleta.RibbonDown));
        AssertTokenGrafitoClaro(0x19, 0x1E, 0x24, paleta.RibbonActivePressed, nameof(paleta.RibbonActivePressed));
        AssertTokenGrafitoClaro(0x7C, 0x87, 0x94, paleta.RibbonDisabledIcon, nameof(paleta.RibbonDisabledIcon));
        AssertTokenGrafitoClaro(0x3A, 0x41, 0x49, paleta.RibbonSeparatorDark, nameof(paleta.RibbonSeparatorDark));
        AssertTokenGrafitoClaro(0xF0, 0xF2, 0xF3, paleta.SidebarBg2, nameof(paleta.SidebarBg2));
        AssertTokenGrafitoClaro(0xEC, 0xEE, 0xF0, paleta.SidebarHeaderBg2, nameof(paleta.SidebarHeaderBg2));
        AssertTokenGrafitoClaro(0xDD, 0xE0, 0xE4, paleta.SidebarHairline, nameof(paleta.SidebarHairline));
        AssertTokenGrafitoClaro(0x3A, 0x3F, 0x45, paleta.SidebarText, nameof(paleta.SidebarText));
        AssertTokenGrafitoClaro(0x1A, 0x1D, 0x21, paleta.SidebarTextGroup, nameof(paleta.SidebarTextGroup));
        AssertTokenGrafitoClaro(0xE4, 0xE8, 0xEC, paleta.SidebarActive, nameof(paleta.SidebarActive));

        // Derivados del encabezado y las tarjetas.
        AssertTokenGrafitoClaro(0xB9, 0xC1, 0xCA, paleta.SubtitleText, nameof(paleta.SubtitleText));
        AssertTokenGrafitoClaro(0xEF, 0xF1, 0xF2, paleta.HeaderBg, nameof(paleta.HeaderBg));
        AssertTokenGrafitoClaro(0xF5, 0xF6, 0xF7, paleta.CenterBg, nameof(paleta.CenterBg));
        AssertTokenGrafitoClaro(0xED, 0xEF, 0xF1, paleta.SecondaryBg, nameof(paleta.SecondaryBg));
        AssertTokenGrafitoClaro(0xE2, 0xE5, 0xE8, paleta.SecondaryHoverBg, nameof(paleta.SecondaryHoverBg));
        AssertTokenGrafitoClaro(0x8A, 0x92, 0x9C, paleta.GlyphIdle, nameof(paleta.GlyphIdle));
        AssertTokenGrafitoClaro(0xE8, 0xEB, 0xEE, paleta.HoverBg, nameof(paleta.HoverBg));

        // Glow: sombra neutra sutil con el alfa aprobado.
        Assert.AreEqual(Color.FromArgb(0x1E, 0x00, 0x00, 0x00), paleta.Glow, nameof(paleta.Glow));

        // Roles semánticos de primer plano y estados.
        AssertTokenGrafitoClaro(0xFF, 0xFF, 0xFF, paleta.OnBrand, nameof(paleta.OnBrand));
        AssertTokenGrafitoClaro(0xF8, 0xFA, 0xFC, paleta.OnHeader, nameof(paleta.OnHeader));
        AssertTokenGrafitoClaro(0xB4, 0x23, 0x18, paleta.Error, nameof(paleta.Error));
        AssertTokenGrafitoClaro(0xDF, 0xE3, 0xE7, paleta.RibbonPressed, nameof(paleta.RibbonPressed));

        // Acentos de dato de Indirectos: variantes oscuras aprobadas para este
        // preset claro.
        AssertTokenGrafitoClaro(0x1D, 0x4E, 0xD8, paleta.AcentoInfo, nameof(paleta.AcentoInfo));
        AssertTokenGrafitoClaro(0xC2, 0x41, 0x0C, paleta.AcentoAviso, nameof(paleta.AcentoAviso));
        AssertTokenGrafitoClaro(0x15, 0x80, 0x3D, paleta.AcentoExito, nameof(paleta.AcentoExito));
    }

    /// <summary>
    /// Grafito claro es un preset CLARO (issue #213): su superficie es el mismo
    /// blanco de las hojas de datos y los campos de edición del usuario, así
    /// que el chrome no abre un "pozo" oscuro alrededor de las rejillas
    /// blancas. El contraste superficie/blanco es exactamente 1:1 (sin costura)
    /// y su luminancia es la máxima de la escala.
    /// </summary>
    [TestMethod]
    public void GrafitoClaro_SuperficieBlancaSeFusionaConLasHojasDeDatosDelUsuario()
    {
        var paleta = SoproTheme.GetPalette(SoproTemaPreset.Grafito);

        Assert.AreEqual(Color.White.ToArgb(), paleta.Surface.ToArgb(),
            "La superficie de Grafito claro debe ser blanca, igual que las hojas de datos.");
        Assert.AreEqual(1.0, Contraste(Color.White, paleta.Surface), 0.001,
            "La superficie no debe abrir una costura de contraste contra las rejillas blancas del usuario.");
        Assert.AreEqual(1.0, Luminancia(paleta.Surface), 0.001,
            "La superficie blanca es la luminancia máxima de la escala.");
    }

    /// <summary>
    /// Acentos de dato de Indirectos (issue #213): en Grafito claro son
    /// variantes OSCURAS de los colores fijos históricos y alcanzan ≥3:1 sobre
    /// la superficie blanca (texto grande en negrita). Los presets claros
    /// históricos NO se redefinen: conservan byte a byte sus colores fijos.
    /// </summary>
    [TestMethod]
    public void GrafitoClaro_AcentosDeDatoCumplenContrasteSobreLaSuperficieBlanca()
    {
        var paleta = SoproTheme.GetPalette(SoproTemaPreset.Grafito);

        AssertContraste(paleta.AcentoInfo, paleta.Surface, 3.0, "Grafito claro: AcentoInfo sobre Surface");
        AssertContraste(paleta.AcentoAviso, paleta.Surface, 3.0, "Grafito claro: AcentoAviso sobre Surface");
        AssertContraste(paleta.AcentoExito, paleta.Surface, 3.0, "Grafito claro: AcentoExito sobre Surface");

        // Variantes oscuras aprobadas: ya no son los colores fijos históricos.
        Assert.AreNotEqual(Color.FromArgb(0x21, 0x96, 0xF3), paleta.AcentoInfo,
            "AcentoInfo de Grafito claro debe ser la variante oscura aprobada.");
        Assert.AreNotEqual(Color.FromArgb(0xFF, 0x98, 0x00), paleta.AcentoAviso,
            "AcentoAviso de Grafito claro debe ser la variante oscura aprobada.");
        Assert.AreNotEqual(Color.FromArgb(0x4C, 0xAF, 0x50), paleta.AcentoExito,
            "AcentoExito de Grafito claro debe ser la variante oscura aprobada.");

        // Los otros presets mantienen los colores fijos del Designer.
        foreach (var preset in new[] { SoproTemaPreset.ClaroAzul, SoproTemaPreset.ClaroVerde })
        {
            var historico = SoproTheme.GetPalette(preset);
            Assert.AreEqual(Color.FromArgb(0x21, 0x96, 0xF3), historico.AcentoInfo, $"{preset}: AcentoInfo");
            Assert.AreEqual(Color.FromArgb(0xFF, 0x98, 0x00), historico.AcentoAviso, $"{preset}: AcentoAviso");
            Assert.AreEqual(Color.FromArgb(0x4C, 0xAF, 0x50), historico.AcentoExito, $"{preset}: AcentoExito");
        }
    }

    /// <summary>
    /// ClaroVerde queda FUERA del rediseño de Grafito (issue #213): este pin
    /// fija sus tokens byte a byte para garantizar que el preset claro verde no
    /// cambia junto con Grafito.
    /// </summary>
    [TestMethod]
    public void ClaroVerde_ReplicaExactamenteLosTokensVigentes()
    {
        var paleta = SoproTheme.GetPalette(SoproTemaPreset.ClaroVerde);

        Assert.AreEqual(SoproTemaPreset.ClaroVerde, paleta.Preset);
        Assert.AreEqual("claro-verde", paleta.Id);
        Assert.AreEqual("Verde claro", paleta.Nombre);

        // Marca.
        AssertColor(0x0F, 0x6B, 0x4F, paleta.Brand, nameof(paleta.Brand));
        AssertColor(0x12, 0x80, 0x5F, paleta.BrandMd, nameof(paleta.BrandMd));
        AssertColor(0x2E, 0x9E, 0x7A, paleta.BrandLt, nameof(paleta.BrandLt));
        AssertColor(0x0B, 0x6B, 0x4F, paleta.BrandHover, nameof(paleta.BrandHover));

        // Texto.
        AssertColor(0x07, 0x1B, 0x14, paleta.Ink, nameof(paleta.Ink));
        AssertColor(0x1D, 0x3A, 0x2F, paleta.Ink2, nameof(paleta.Ink2));
        AssertColor(0x46, 0x69, 0x5B, paleta.Muted, nameof(paleta.Muted));

        // Fondos y superficies.
        AssertColor(0xDD, 0xF3, 0xE9, paleta.BgBase, nameof(paleta.BgBase));
        AssertColor(0xE7, 0xF7, 0xEF, paleta.BgTint2, nameof(paleta.BgTint2));
        AssertColor(0xFF, 0xFF, 0xFF, paleta.Surface, nameof(paleta.Surface));
        AssertColor(0xC7, 0xE2, 0xD5, paleta.SurfaceBorder, nameof(paleta.SurfaceBorder));

        // Rejilla.
        AssertColor(0xF5, 0xFA, 0xF7, paleta.RowAlt, nameof(paleta.RowAlt));
        AssertColor(0xDC, 0xEB, 0xE4, paleta.GridLine, nameof(paleta.GridLine));
        AssertColor(0xCF, 0xEB, 0xDE, paleta.SelBg, nameof(paleta.SelBg));
        AssertColor(0x07, 0x1B, 0x14, paleta.OnSelection, nameof(paleta.OnSelection));

        // Chrome: sidebar y ribbon.
        AssertColor(0xFA, 0xFC, 0xFB, paleta.SidebarBg, nameof(paleta.SidebarBg));
        AssertColor(0xF0, 0xF6, 0xF3, paleta.SidebarHeaderBg, nameof(paleta.SidebarHeaderBg));
        AssertColor(0xC8, 0xD8, 0xD0, paleta.RibbonSeparator, nameof(paleta.RibbonSeparator));
        AssertColor(0x6B, 0x7F, 0x76, paleta.Disabled, nameof(paleta.Disabled));

        AssertColor(0x13, 0x31, 0x29, paleta.HeaderDark, nameof(paleta.HeaderDark));
        AssertColor(0x0A, 0x21, 0x1B, paleta.HeaderBottom, nameof(paleta.HeaderBottom));
        AssertColor(0xE6, 0xF2, 0xEC, paleta.RibbonText, nameof(paleta.RibbonText));
        AssertColor(0x2F, 0x4A, 0x3F, paleta.RibbonHover, nameof(paleta.RibbonHover));
        AssertColor(0x0E, 0x7A, 0x57, paleta.RibbonActive, nameof(paleta.RibbonActive));
        AssertColor(0x0B, 0x6B, 0x4F, paleta.RibbonActiveHover, nameof(paleta.RibbonActiveHover));
        AssertColor(0x0A, 0x5C, 0x42, paleta.RibbonDown, nameof(paleta.RibbonDown));
        AssertColor(0x08, 0x4A, 0x36, paleta.RibbonActivePressed, nameof(paleta.RibbonActivePressed));
        AssertColor(0x6E, 0x8A, 0x80, paleta.RibbonDisabledIcon, nameof(paleta.RibbonDisabledIcon));
        AssertColor(0x47, 0x63, 0x5A, paleta.RibbonSeparatorDark, nameof(paleta.RibbonSeparatorDark));
        AssertColor(0xF0, 0xF7, 0xF3, paleta.SidebarBg2, nameof(paleta.SidebarBg2));
        AssertColor(0xE1, 0xEF, 0xE7, paleta.SidebarHeaderBg2, nameof(paleta.SidebarHeaderBg2));
        AssertColor(0xD5, 0xE7, 0xDE, paleta.SidebarHairline, nameof(paleta.SidebarHairline));
        AssertColor(0x2C, 0x4A, 0x3E, paleta.SidebarText, nameof(paleta.SidebarText));
        AssertColor(0x0B, 0x2A, 0x20, paleta.SidebarTextGroup, nameof(paleta.SidebarTextGroup));
        AssertColor(0xCF, 0xEB, 0xDE, paleta.SidebarActive, nameof(paleta.SidebarActive));

        // Derivados del encabezado y las tarjetas.
        AssertColor(0xB7, 0xD2, 0xC6, paleta.SubtitleText, nameof(paleta.SubtitleText));
        AssertColor(0xF0, 0xF7, 0xF3, paleta.HeaderBg, nameof(paleta.HeaderBg));
        AssertColor(0xF8, 0xFC, 0xFA, paleta.CenterBg, nameof(paleta.CenterBg));
        AssertColor(0xF0, 0xF7, 0xF3, paleta.SecondaryBg, nameof(paleta.SecondaryBg));
        AssertColor(0xE1, 0xEF, 0xE7, paleta.SecondaryHoverBg, nameof(paleta.SecondaryHoverBg));
        AssertColor(0x8A, 0x9A, 0x93, paleta.GlyphIdle, nameof(paleta.GlyphIdle));
        AssertColor(0xE9, 0xF6, 0xEF, paleta.HoverBg, nameof(paleta.HoverBg));

        Assert.AreEqual(Color.FromArgb(0x18, 0x13, 0x31, 0x29), paleta.Glow, nameof(paleta.Glow));

        // Roles semánticos y acentos de dato (fijos históricos).
        AssertColor(0xFF, 0xFF, 0xFF, paleta.OnBrand, nameof(paleta.OnBrand));
        AssertColor(0xF8, 0xFA, 0xFC, paleta.OnHeader, nameof(paleta.OnHeader));
        AssertColor(0xB4, 0x23, 0x18, paleta.Error, nameof(paleta.Error));
        AssertColor(0xCF, 0xEB, 0xDE, paleta.RibbonPressed, nameof(paleta.RibbonPressed));
        AssertColor(0x21, 0x96, 0xF3, paleta.AcentoInfo, nameof(paleta.AcentoInfo));
        AssertColor(0xFF, 0x98, 0x00, paleta.AcentoAviso, nameof(paleta.AcentoAviso));
        AssertColor(0x4C, 0xAF, 0x50, paleta.AcentoExito, nameof(paleta.AcentoExito));
    }

    [TestMethod]
    public void Paletas_TresPresetsConIdEstableYNombreVisible()
    {
        Assert.AreEqual(3, SoproTheme.Paletas.Count);

        var ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var preset in new[]
                 {
                     SoproTemaPreset.ClaroAzul,
                     SoproTemaPreset.Grafito,
                     SoproTemaPreset.ClaroVerde,
                 })
        {
            var paleta = SoproTheme.GetPalette(preset);

            Assert.AreEqual(preset, paleta.Preset);
            Assert.IsFalse(string.IsNullOrWhiteSpace(paleta.Id));
            Assert.IsFalse(string.IsNullOrWhiteSpace(paleta.Nombre));
            Assert.IsTrue(ids.Add(paleta.Id), $"ID duplicado: {paleta.Id}");

            Assert.AreEqual(paleta.Id, SoproTheme.GetPresetId(preset));
            Assert.IsTrue(SoproTheme.TryParsePreset(paleta.Id, out var resuelto));
            Assert.AreEqual(preset, resuelto);
            Assert.AreEqual(paleta, SoproTheme.GetPalette(preset));
        }

        Assert.IsTrue(ids.Contains("claro-azul"));
        Assert.IsTrue(ids.Contains("grafito"));
        Assert.IsTrue(ids.Contains("claro-verde"));

        // IDs desconocidos o vacios no se interpretan.
        Assert.IsFalse(SoproTheme.TryParsePreset(null, out _));
        Assert.IsFalse(SoproTheme.TryParsePreset(string.Empty, out _));
        Assert.IsFalse(SoproTheme.TryParsePreset("GRAFITO", out _));
        Assert.IsFalse(SoproTheme.TryParsePreset("no-existe", out _));
    }

    [TestMethod]
    public void Paletas_ContrasteSuficienteEnRolesDeTexto()
    {
        foreach (var preset in new[]
                 {
                     SoproTemaPreset.ClaroAzul,
                     SoproTemaPreset.Grafito,
                     SoproTemaPreset.ClaroVerde,
                 })
        {
            var p = SoproTheme.GetPalette(preset);

            // Texto normal (>= 4.5:1, WCAG AA).
            AssertContraste(p.Ink, p.Surface, 4.5, $"{preset}: Ink sobre Surface");
            AssertContraste(p.Ink2, p.Surface, 4.5, $"{preset}: Ink2 sobre Surface");
            AssertContraste(p.Muted, p.Surface, 4.5, $"{preset}: Muted sobre Surface");
            AssertContraste(p.Muted, p.HeaderBg, 4.5, $"{preset}: Muted sobre HeaderBg");
            AssertContraste(p.Brand, p.Surface, 4.5, $"{preset}: Brand sobre Surface");
            AssertContraste(p.BrandMd, p.Surface, 4.5, $"{preset}: BrandMd sobre Surface");

            // Primeros planos de marca y seleccion.
            AssertContraste(p.OnBrand, p.RibbonActive, 4.5, $"{preset}: OnBrand sobre RibbonActive");
            AssertContraste(p.OnBrand, p.RibbonActiveHover, 4.5, $"{preset}: OnBrand sobre RibbonActiveHover");
            AssertContraste(p.OnBrand, p.BrandHover, 4.5, $"{preset}: OnBrand sobre BrandHover");
            AssertContraste(p.OnBrand, p.RibbonDown, 4.5, $"{preset}: OnBrand sobre RibbonDown");
            AssertContraste(p.OnBrand, p.RibbonActivePressed, 4.5, $"{preset}: OnBrand sobre RibbonActivePressed");
            AssertContraste(p.OnSelection, p.SelBg, 4.5, $"{preset}: OnSelection sobre SelBg");

            // Encabezado de dialogo y estados del ribbon.
            AssertContraste(p.OnHeader, p.HeaderDark, 4.5, $"{preset}: OnHeader sobre HeaderDark");
            AssertContraste(p.SubtitleText, p.HeaderDark, 4.5, $"{preset}: SubtitleText sobre HeaderDark");
            AssertContraste(p.Ink2, p.RibbonPressed, 4.5, $"{preset}: Ink2 sobre RibbonPressed");
            AssertContraste(p.Ink2, p.HoverBg, 4.5, $"{preset}: Ink2 sobre HoverBg");

            // Error semantico: visible sobre la tarjeta (Surface) y el cuerpo
            // (CenterBg) del dialogo, y sobre el encabezado.
            AssertContraste(p.Error, p.Surface, 4.5, $"{preset}: Error sobre Surface");
            AssertContraste(p.Error, p.CenterBg, 4.5, $"{preset}: Error sobre CenterBg");
            AssertContraste(p.Error, p.HeaderBg, 4.5, $"{preset}: Error sobre HeaderBg");

            // Elementos no textuales: minimo 3:1.
            AssertContraste(p.RibbonDisabledIcon, p.HeaderDark, 3.0, $"{preset}: RibbonDisabledIcon sobre HeaderDark");
            AssertContraste(p.Muted, p.Surface, 3.0, $"{preset}: deshabilitado sobre Surface");
        }
    }

    [TestMethod]
    public void Paletas_ResuelvenVistasPreviasDelPreset()
    {
        foreach (var preset in new[]
                 {
                     SoproTemaPreset.ClaroAzul,
                     SoproTemaPreset.Grafito,
                     SoproTemaPreset.ClaroVerde,
                 })
        {
            var p = SoproTheme.GetPalette(preset);
            Assert.AreEqual(p.Surface, p.PreviewFondo, preset.ToString());
            Assert.AreEqual(p.RibbonActive, p.PreviewAcento, preset.ToString());
            Assert.AreEqual(p.Ink, p.PreviewTinta, preset.ToString());
            Assert.AreEqual(p.SurfaceBorder, p.PreviewBorde, preset.ToString());
        }
    }

    // =====================================================================
    // Store: roundtrip y tolerancia
    // =====================================================================

    [TestMethod]
    public void Store_GuardaYRecuperaCadaPresetConIdEstable()
    {
        using var carpeta = new CarpetaTemporal();
        var store = new SoproTemaStore(carpeta.Ruta);

        foreach (var preset in new[]
                 {
                     SoproTemaPreset.ClaroAzul,
                     SoproTemaPreset.Grafito,
                     SoproTemaPreset.ClaroVerde,
                 })
        {
            Assert.IsTrue(store.TrySave(preset), $"No se pudo guardar {preset}");
            Assert.AreEqual(preset, store.Load(), $"Roundtrip de {preset}");

            string json = File.ReadAllText(store.ArchivoPreferencia);
            StringAssert.Contains(json, SoproTheme.GetPresetId(preset),
                $"El JSON debe contener el ID estable de {preset}");
        }

        // Escritura atomica: no quedan temporales de la operacion.
        var archivos = Directory.GetFiles(carpeta.Ruta);
        Assert.AreEqual(1, archivos.Length, "Solo debe quedar el archivo de preferencia.");
        Assert.AreEqual(SoproTemaStore.NombreArchivo, Path.GetFileName(archivos[0]));
    }

    [TestMethod]
    public void Store_SinArchivo_CaeAlAzul()
    {
        using var carpeta = new CarpetaTemporal();
        var store = new SoproTemaStore(carpeta.Ruta);

        Assert.IsFalse(File.Exists(store.ArchivoPreferencia));
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());
        Assert.IsFalse(File.Exists(store.ArchivoPreferencia),
            "La lectura no debe crear el archivo de preferencia.");
    }

    [TestMethod]
    public void Store_ArchivoCorrupto_CaeAlAzulSinReescribirlo()
    {
        using var carpeta = new CarpetaTemporal();
        var store = new SoproTemaStore(carpeta.Ruta);
        const string corrupto = "{ esto no es json ";
        File.WriteAllText(store.ArchivoPreferencia, corrupto);

        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());
        Assert.AreEqual(corrupto, File.ReadAllText(store.ArchivoPreferencia),
            "Un archivo corrupto no se reescribe durante la lectura.");
    }

    [TestMethod]
    public void Store_IdDesconocidoOCasingDistinto_CaeAlAzul()
    {
        using var carpeta = new CarpetaTemporal();
        var store = new SoproTemaStore(carpeta.Ruta);

        File.WriteAllText(store.ArchivoPreferencia, "{ \"tema\": \"no-existe\" }");
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());

        File.WriteAllText(store.ArchivoPreferencia, "{ \"tema\": \"GRAFITO\" }");
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());

        File.WriteAllText(store.ArchivoPreferencia, "{}");
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());

        File.WriteAllText(store.ArchivoPreferencia, "null");
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());
    }

    [TestMethod]
    public void Store_GuardadoFallido_DevuelveFalseSinLanzar()
    {
        using var carpeta = new CarpetaTemporal();

        // La "carpeta" de datos es en realidad un archivo: CreateDirectory no
        // puede usarla y el guardado debe informar el fallo, sin excepcion.
        string rutaBloqueada = Path.Combine(carpeta.Ruta, "no-es-carpeta");
        File.WriteAllText(rutaBloqueada, "bloqueo");

        var store = new SoproTemaStore(rutaBloqueada);

        Assert.IsFalse(store.TrySave(SoproTemaPreset.Grafito));
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load(),
            "Un store inutilizable cae al preset por omision.");
    }

    [TestMethod]
    public void Store_NoAceptaPresetInvalidoEnDiscoYConservaElAnterior()
    {
        using var carpeta = new CarpetaTemporal();
        var store = new SoproTemaStore(carpeta.Ruta);

        Assert.IsTrue(store.TrySave(SoproTemaPreset.ClaroVerde));
        File.WriteAllText(store.ArchivoPreferencia, "{ \"tema\": 42 }");

        // Tipo incorrecto en el JSON: lectura tolerante, sin tocar el archivo.
        Assert.AreEqual(SoproTemaPreset.ClaroAzul, store.Load());
        StringAssert.Contains(File.ReadAllText(store.ArchivoPreferencia), "42");
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    private static void AssertTokenGrafitoClaro(byte r, byte g, byte b, Color color, string nombre)
        => Assert.AreEqual(Color.FromArgb(r, g, b), color,
            $"{nombre} debe conservar el token aprobado de Grafito claro (issue #213)");

    private static void AssertColor(byte r, byte g, byte b, Color color, string nombre)
        => Assert.AreEqual(Color.FromArgb(r, g, b), color, $"{nombre} debe conservar el token histórico");

    private static void AssertContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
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

    private sealed class CarpetaTemporal : IDisposable
    {
        public CarpetaTemporal()
        {
            Ruta = Path.Combine(Path.GetTempPath(), "sopro-tema-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Ruta);
        }

        public string Ruta { get; }

        public void Dispose()
        {
            try { Directory.Delete(Ruta, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
