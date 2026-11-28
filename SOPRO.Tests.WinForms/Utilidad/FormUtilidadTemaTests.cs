using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Utilidad;

/// <summary>
/// Issue #215 — tema de FormUtilidad sobre el FORMULARIO VIVO en los tres
/// presets. Verifica chrome (header/toolbar/hosts), tarjetas (GroupBoxes),
/// inputs, el verde semántico de dato fijo (#16A34A), el contrato de ribbon
/// (<c>GridPrincipal</c> nulo, <c>_columnaRibbon</c> intacto) y que el tema es
/// solo pintura: no escribe configuración ni formatos persistidos.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset y el proyecto global de FormatoHelper.
/// No se ejecuta el cálculo ni la exportación: el Load no se dispara y las
/// pruebas de Utilidad existentes siguen siendo la autoridad del cálculo.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormUtilidadTemaTests
{
    private const string ModuloTitulo = ReportTitleModuleKeys.Utilidad;
    private const string ColorTituloUsuario = "#FEDCBA";

    private static readonly Color VerdeSemantico = Color.FromArgb(0x16, 0xA3, 0x4A);

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Utilidad construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYSuperficies_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg, escenario.Form.BackColor,
            $"{preset}: el fondo central del formulario es CenterBg.");
        Assert.AreEqual(paleta.CenterBg, escenario.Buscar("panelBody").BackColor,
            $"{preset}: el aire del cuerpo usa CenterBg.");

        Assert.AreEqual(paleta.HeaderDark, escenario.Buscar("panelTop").BackColor,
            $"{preset}: la banda del título usa HeaderDark.");
        var proyecto = (Label)escenario.Buscar("lblProyecto");
        Assert.AreEqual(paleta.SubtitleText, proyecto.ForeColor,
            $"{preset}: el subtítulo de proyecto usa SubtitleText.");
        Assert.AreEqual(Color.Transparent, proyecto.BackColor,
            $"{preset}: el subtítulo de proyecto es transparente sobre el header.");

        var toolbar = (ToolStrip)escenario.Buscar("panelToolbar");
        Assert.AreEqual(paleta.SecondaryBg, toolbar.BackColor,
            $"{preset}: la banda de comandos usa SecondaryBg.");

        // Los dos comandos de acción suben a tinta plena; la salida queda
        // apagada para no competir. El resto queda en texto secundario.
        foreach (ToolStripItem item in toolbar.Items)
        {
            Color esperado = item.Name switch
            {
                "btnCalcular" or "btnTransferir" => paleta.Ink,
                "btnCerrar" => paleta.Muted,
                _ => paleta.Ink2,
            };

            Assert.AreEqual(paleta.SecondaryBg, item.BackColor,
                $"{preset}: fondo del comando '{item.Name}'.");
            Assert.AreEqual(esperado, item.ForeColor,
                $"{preset}: texto del comando '{item.Name}'.");
        }

        Assert.AreEqual(paleta.Ink, BuscarItem(toolbar, "btnCalcular").ForeColor,
            $"{preset}: 'Calcular' usa Ink.");
        Assert.AreEqual(paleta.Ink, BuscarItem(toolbar, "btnTransferir").ForeColor,
            $"{preset}: 'Transferir' usa Ink.");
        Assert.AreEqual(paleta.Muted, BuscarItem(toolbar, "btnCerrar").ForeColor,
            $"{preset}: 'Cerrar' usa Muted.");

        // El ChromeFlotanteHost toma el BackColor ya tematizado del formulario.
        Assert.AreEqual(paleta.CenterBg, escenario.Buscar("panelTopHost").BackColor,
            $"{preset}: el host del header captura CenterBg.");
        Assert.AreEqual(paleta.CenterBg, escenario.Buscar("panelToolbarHost").BackColor,
            $"{preset}: el host de la toolbar captura CenterBg.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GruposEntradasYRotulos_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        foreach (string nombre in new[] { "gbBase", "gbEntrada", "gbResultado" })
        {
            var grupo = (GroupBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface, grupo.BackColor,
                $"{preset}: la tarjeta '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink2, grupo.ForeColor,
                $"{preset}: los rótulos heredados de '{nombre}' usan Ink2.");
        }

        foreach (string nombre in new[]
                 {
                     "lblCD", "lblCI", "lblF", "lblModoCalculo",
                     "lblImporteUtilidad", "lblImporteISR", "lblImportePTU", "lblUtilidadNeta"
                 })
        {
            Assert.AreEqual(paleta.Ink, escenario.Buscar(nombre).ForeColor,
                $"{preset}: el valor de dato '{nombre}' usa Ink.");
        }

        foreach (string nombre in new[] { "lblAyudaISR", "lblAyudaPTU", "lblNotaTransferencia" })
        {
            Assert.AreEqual(paleta.Muted, escenario.Buscar(nombre).ForeColor,
                $"{preset}: la ayuda/nota '{nombre}' usa Muted.");
        }

        foreach (string nombre in new[] { "nudUtilidadDirecta", "nudUtilidadNeta", "nudISR", "nudPTU" })
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface, nud.BackColor,
                $"{preset}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink, nud.ForeColor,
                $"{preset}: el texto del editor '{nombre}' usa Ink.");

            if (nud.Controls.Count > 0)
            {
                Assert.AreEqual(paleta.Surface, nud.Controls[0].BackColor,
                    $"{preset}: los botones +/- de '{nombre}' siguen la superficie.");
            }
        }

        var combo = (ComboBox)escenario.Buscar("cboModo");
        Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle,
            $"{preset}: el selector de modo pierde el estilo visual nativo.");
        Assert.AreEqual(paleta.Surface, combo.BackColor,
            $"{preset}: el selector de modo usa Surface.");
        Assert.AreEqual(paleta.Ink, combo.ForeColor,
            $"{preset}: el texto del selector de modo usa Ink.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void VerdesSemanticosDeDato_Conservan16A34A_EnCadaPreset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // El verde es DATO heredado del Designer, no un rol de chrome: no se
        // sustituye por AcentoExito ni por ningún token de la paleta.
        foreach (string nombre in new[] { "lblPorcentaje", "lblBase" })
        {
            Color color = escenario.Buscar(nombre).ForeColor;
            Assert.AreEqual(VerdeSemantico.ToArgb(), color.ToArgb(),
                $"{preset}: '{nombre}' conserva el verde semántico #16A34A.");
            Assert.AreNotEqual(paleta.AcentoExito.ToArgb(), color.ToArgb(),
                $"{preset}: '{nombre}' no reutiliza el acento de dato de Indirectos.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Titulo_ConColorDeUsuario_QuedaBajoEditableReportTitleHelper(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset, SembrarTituloDeUsuario);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarTituloDeUsuario(escenario.Form, preset.ToString());

        // Reaplicar el tema no debe robar el título al helper.
        escenario.Form.AplicarTema();
        AssertarTituloDeUsuario(escenario.Form, $"{preset} tras reaplicar el tema");

        // El título configurado por el usuario sigue siendo legible sobre la
        // banda oscura del preset.
        var titulo = (Label)escenario.Buscar("lblTitulo");
        Assert.IsTrue(Contraste(titulo.ForeColor, paleta.HeaderDark) >= 4.5,
            $"{preset}: título de usuario legible sobre HeaderDark " +
            $"({Contraste(titulo.ForeColor, paleta.HeaderDark):F2}:1).");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ContratoRibbon_GridNuloYColumnaIntacta_TrasReaplicarTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset);
        FormUtilidad form = escenario.Form;

        // Utilidad es un resumen: nunca expone un grid dummy para formatear.
        Assert.IsNull(form.GridPrincipal,
            $"{preset}: GridPrincipal debe permanecer null.");

        AssertarDefaultsRibbon(form.ColumnaSeleccionada, $"{preset}: defaults");

        int eventos = 0;
        form.ColumnaSeleccionadaCambiada += (_, __) => eventos++;

        var formato = new ColumnaPersonalizada
        {
            NombreFuente = "Arial",
            TamanoFuente = 12,
            Negrita = true,
            Cursiva = true,
            Alineacion = AlineacionColumna.Derecha,
            ColorFuente = "#112233",
            ColorFondo = "#445566",
            WrapTexto = true,
            AlineacionVertical = 2,
        };
        form.AplicarFormato(formato);

        Assert.AreEqual(1, eventos,
            $"{preset}: AplicarFormato debe notificar ColumnaSeleccionadaCambiada.");
        AssertarFormatoAplicado(form.ColumnaSeleccionada, $"{preset}: tras AplicarFormato");

        // Reaplicar el tema es solo pintura: el formato del ribbon no se toca
        // ni se duplica la notificación.
        form.AplicarTema();
        form.AplicarTema();

        Assert.AreEqual(1, eventos,
            $"{preset}: reaplicar el tema no debe notificar cambios de columna.");
        AssertarFormatoAplicado(form.ColumnaSeleccionada, $"{preset}: tras reaplicar el tema");
        Assert.IsNull(form.GridPrincipal,
            $"{preset}: GridPrincipal sigue null tras reaplicar el tema.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TemaReaplicado_NoEscribeConfiguracionNiFormatosPersistidos(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new UtilidadTemaEscenario(preset);

        // El helper del título persiste su configuración por defecto al
        // construir: la línea base se toma DESPUÉS del constructor.
        escenario.Contexto.ChangeTracker.Clear();
        (int titulos, int formatos, int columnas) antes =
            ContarFilas(escenario.DbPath, escenario.Proyecto.Id);
        TituloPersistido tituloAntes = LeerTitulo(escenario.DbPath, escenario.Proyecto.Id);

        escenario.Form.AplicarTema();
        escenario.Form.AplicarTema();

        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el tema no debe dejar cambios pendientes en el DbContext.");
        Assert.AreEqual(antes, ContarFilas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe escribir filas de configuración ni formatos.");
        Assert.AreEqual(tituloAntes, LeerTitulo(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe modificar la configuración persistida del título.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static ToolStripItem BuscarItem(ToolStrip toolbar, string nombre)
        => toolbar.Items.Find(nombre, searchAllChildren: true).Single();

    private static void SembrarTituloDeUsuario(SOPROContext ctx, int proyectoId)
    {
        new ConfiguracionTituloReporteService(ctx).Guardar(
            proyectoId,
            ModuloTitulo,
            "Utilidad propia del usuario",
            "Segoe UI",
            18f,
            negrita: true,
            cursiva: false,
            ColorTituloUsuario);
        ctx.ChangeTracker.Clear();
    }

    private static void AssertarTituloDeUsuario(FormUtilidad form, string contexto)
    {
        var titulo = (Label)form.Controls.Find("lblTitulo", searchAllChildren: true).Single();
        Assert.AreEqual("Utilidad propia del usuario", titulo.Text,
            $"{contexto}: el texto del título lo administra EditableReportTitleHelper.");
        Assert.AreEqual(ColorTranslator.FromHtml(ColorTituloUsuario).ToArgb(),
            titulo.ForeColor.ToArgb(),
            $"{contexto}: el tema no debe pisar el color de título del usuario.");
        Assert.AreEqual(18f, titulo.Font.Size,
            $"{contexto}: el tamaño del título es del usuario.");
        Assert.AreEqual(FontStyle.Bold, titulo.Font.Style,
            $"{contexto}: la negrita del título es del usuario.");

        Control editar = form.Controls.Find($"btnEditarTituloReporte_{ModuloTitulo}", searchAllChildren: true)
            .FirstOrDefault()
            ?? throw new AssertFailedException(
                $"{contexto}: el título debe seguir bajo EditableReportTitleHelper " +
                "(botón de edición ausente).");
        Assert.AreEqual(Color.Transparent, editar.BackColor,
            $"{contexto}: el botón de edición no se recolorea con el tema.");
    }

    private static void AssertarDefaultsRibbon(ColumnaPersonalizada columna, string contexto)
    {
        Assert.IsNotNull(columna, $"{contexto}: ColumnaSeleccionada no debe ser null.");
        Assert.AreEqual("Utilidad", columna.Nombre, $"{contexto}: nombre.");
        Assert.AreEqual("Utilidad", columna.NombreInterno, $"{contexto}: nombre interno.");
        Assert.AreEqual("Segoe UI", columna.NombreFuente, $"{contexto}: familia.");
        Assert.AreEqual(10, columna.TamanoFuente, $"{contexto}: tamaño.");
        Assert.IsFalse(columna.Negrita, $"{contexto}: negrita.");
        Assert.IsFalse(columna.Cursiva, $"{contexto}: cursiva.");
        Assert.AreEqual(AlineacionColumna.Izquierda, columna.Alineacion, $"{contexto}: alineación.");
        Assert.AreEqual("#000000", columna.ColorFuente, $"{contexto}: color de fuente.");
        Assert.AreEqual("#FFFFFF", columna.ColorFondo, $"{contexto}: color de fondo.");
        Assert.IsFalse(columna.WrapTexto, $"{contexto}: wrap.");
        Assert.AreEqual(1, columna.AlineacionVertical, $"{contexto}: alineación vertical.");
    }

    private static void AssertarFormatoAplicado(ColumnaPersonalizada columna, string contexto)
    {
        Assert.IsNotNull(columna, $"{contexto}: ColumnaSeleccionada no debe ser null.");
        Assert.AreEqual("Utilidad", columna.Nombre, $"{contexto}: el nombre no lo copia el formato.");
        Assert.AreEqual("Utilidad", columna.NombreInterno,
            $"{contexto}: el nombre interno no lo copia el formato.");
        Assert.AreEqual("Arial", columna.NombreFuente, $"{contexto}: familia aplicada.");
        Assert.AreEqual(12, columna.TamanoFuente, $"{contexto}: tamaño aplicado.");
        Assert.IsTrue(columna.Negrita, $"{contexto}: negrita aplicada.");
        Assert.IsTrue(columna.Cursiva, $"{contexto}: cursiva aplicada.");
        Assert.AreEqual(AlineacionColumna.Derecha, columna.Alineacion,
            $"{contexto}: alineación aplicada.");
        Assert.AreEqual("#112233", columna.ColorFuente, $"{contexto}: color de fuente aplicado.");
        Assert.AreEqual("#445566", columna.ColorFondo, $"{contexto}: color de fondo aplicado.");
        Assert.IsTrue(columna.WrapTexto, $"{contexto}: wrap aplicado.");
        Assert.AreEqual(2, columna.AlineacionVertical, $"{contexto}: alineación vertical aplicada.");
    }

    private static (int titulos, int formatos, int columnas) ContarFilas(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return (
            ctx.ConfiguracionesTituloReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.FormatosCeldaReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.ColumnasPersonalizadas.Count(x => x.ProyectoId == proyectoId));
    }

    private static TituloPersistido LeerTitulo(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        ConfiguracionTituloReporte cfg = ctx.ConfiguracionesTituloReporte
            .Single(x => x.ProyectoId == proyectoId && x.Modulo == ModuloTitulo);
        return new TituloPersistido(
            cfg.TextoTitulo, cfg.NombreFuente, cfg.TamanoFuente,
            cfg.Negrita, cfg.Cursiva, cfg.ColorTexto);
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

    private sealed record TituloPersistido(
        string TextoTitulo,
        string NombreFuente,
        float TamanoFuente,
        bool Negrita,
        bool Cursiva,
        string ColorTexto);
}
