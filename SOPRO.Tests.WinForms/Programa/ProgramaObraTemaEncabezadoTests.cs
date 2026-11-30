using System;
using System.Drawing;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Issue #227 — mapeo de los CENTINELA históricos del encabezado persistido de
/// actividades (<c>#FFFFFF</c> fondo / <c>#000000</c> fuente) a la paleta activa
/// del Programa de Obra. El cuerpo no se toca: esta función sólo resuelve el
/// color EN PANTALLA del encabezado. La paleta es global al proceso, por eso la
/// clase no se ejecuta en paralelo.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso.
public class ProgramaObraTemaEncabezadoTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "El fallback de encabezado resuelve tokens de tema del proceso.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void FondoDeEncabezado_CentinelaVacioOInvalido_UsaHeaderBgYExplicitoGana(string presetId)
    {
        if (!ProgramaObraTemaEscenario.EncabezadoTemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone ColorFondoEncabezadoTema().");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPreset previo = SoproTheme.CurrentPalette.Preset;

        try
        {
            SoproTheme.InitializePalette(preset);
            SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

            foreach (string? centinela in new[] { null, string.Empty, "   ", "#FFFFFF", "#ffffff", "White" })
            {
                Assert.AreEqual(paleta.HeaderBg.ToArgb(),
                    ProgramaObraTemaEscenario.ColorFondoEncabezadoTema(centinela).ToArgb(),
                    $"{presetId}: '{centinela ?? "<null>"}' es centinela y debe usar HeaderBg.");
            }

            Assert.AreEqual(paleta.HeaderBg.ToArgb(),
                ProgramaObraTemaEscenario.ColorFondoEncabezadoTema("#GGGGGG").ToArgb(),
                $"{presetId}: un color no parseable cae al HeaderBg del tema.");

            Assert.AreEqual(Color.FromArgb(0x33, 0x66, 0x99).ToArgb(),
                ProgramaObraTemaEscenario.ColorFondoEncabezadoTema("#336699").ToArgb(),
                $"{presetId}: un color explícito prevalece.");
            Assert.AreEqual(Color.FromArgb(0xFF, 0xFE, 0xFE).ToArgb(),
                ProgramaObraTemaEscenario.ColorFondoEncabezadoTema("#FFFEFE").ToArgb(),
                $"{presetId}: casi-blanco NO es centinela: es una elección del usuario.");
        }
        finally
        {
            SoproTheme.InitializePalette(previo);
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TintaDeEncabezado_CentinelaVacioOInvalido_UsaInkYExplicitoGana(string presetId)
    {
        if (!ProgramaObraTemaEscenario.EncabezadoTemaDisponible)
            Assert.Inconclusive("El lane de producto todavía no expone ColorFuenteEncabezadoTema().");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPreset previo = SoproTheme.CurrentPalette.Preset;

        try
        {
            SoproTheme.InitializePalette(preset);
            SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

            foreach (string? centinela in new[] { null, string.Empty, "   ", "#000000", "black", "Black" })
            {
                Assert.AreEqual(paleta.Ink.ToArgb(),
                    ProgramaObraTemaEscenario.ColorFuenteEncabezadoTema(centinela).ToArgb(),
                    $"{presetId}: '{centinela ?? "<null>"}' es centinela y debe usar Ink.");
            }

            Assert.AreEqual(paleta.Ink.ToArgb(),
                ProgramaObraTemaEscenario.ColorFuenteEncabezadoTema("#GGGGGG").ToArgb(),
                $"{presetId}: un color no parseable cae al Ink del tema.");

            Assert.AreEqual(Color.FromArgb(0xFF, 0xEE, 0xDD).ToArgb(),
                ProgramaObraTemaEscenario.ColorFuenteEncabezadoTema("#FFEEDD").ToArgb(),
                $"{presetId}: una tinta explícita prevalece.");
            Assert.AreEqual(Color.FromArgb(0x01, 0x01, 0x01).ToArgb(),
                ProgramaObraTemaEscenario.ColorFuenteEncabezadoTema("#010101").ToArgb(),
                $"{presetId}: casi-negro NO es centinela: es una elección del usuario.");
        }
        finally
        {
            SoproTheme.InitializePalette(previo);
        }
    }
}
