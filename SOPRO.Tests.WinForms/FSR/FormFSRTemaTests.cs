using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.FSR;

/// <summary>
/// Issue #217 — tema de <see cref="FormFSR"/> sobre el FORMULARIO VIVO en los
/// tres presets. Verifica chrome flotante (header y barra inferior), cuerpo de
/// grupos, valores/entradas/control tokens, el contrato de ribbon (FSR no
/// expone grid) y que el tema es sólo pintura: no escribe parámetros ni
/// configuraciones persistidas.
///
/// La prueba central es <c>lblDNLAVal</c>: la rama de advertencia conserva
/// EXACTAMENTE <see cref="Color.Red"/> y la rama normal usa el token de tinta
/// de la paleta; reaplicar el tema no puede pisar ninguna de las dos. La
/// condición la posee <c>Recalcular()</c> (vía <c>nudDiasCalendario</c>), no el
/// test.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset y el proyecto global de FormatoHelper.
/// No se ejecuta <c>Show()</c>; los tests de cálculo/exportación existentes
/// siguen siendo la autoridad del comportamiento de negocio.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormFSRTemaTests
{
    private const string ModuloTitulo = ReportTitleModuleKeys.FSR;
    private const string ColorTituloUsuario = "#FEDCBA";

    private static readonly string[] GruposTinta =
    {
        "grpBasicos", "grpDiasPagados", "grpDiasNL", "grpIMSS",
        "grpDiasCalc", "grpIMSSCalc", "grpIFCalc"
    };

    private static readonly string[] GruposResultados =
    {
        "grpDiasCalc", "grpIMSSCalc", "grpIFCalc", "grpFSRCalc"
    };

    private static readonly string[] EditoresNumericos =
    {
        "nudDiasCalendario", "nudSalarioNominal", "nudSalarioMinimo", "nudAnio",
        "nudHorasJornada", "nudDiasAguinaldo", "nudDiasVacaciones", "nudPrimaVacacional",
        "nudDiasDominical", "nudPctDominical", "nudOtrosDiasPagados", "nudDiasDescanso",
        "nudDiasFestivos", "nudDiasContrato", "nudDiasSindicato", "nudDiasEnfermedad",
        "nudDiasClima", "nudDiasArrastre", "nudDiasGuardia", "nudOtrosDiasNL",
        "nudPctGuarderias", "nudPctRetiro", "nudPctRiesgos", "nudPctINFONAVIT",
        "nudPctNomina", "nudOtrosImpuestos"
    };

    private const string ParametrosFsrSeed = """
    {
      "SalarioNominal":"100",
      "SalarioMinimo":"278.80",
      "Anio":"2026",
      "Semestre":"0",
      "Jornada":"0",
      "HorasJornada":"8",
      "DiasCalendario":"365",
      "DiasAguinaldo":"15",
      "DiasVacaciones":"6",
      "PrimaVacacional":"25",
      "DiasDescanso":"52.18",
      "DiasFestivos":"7.17",
      "DiasSindicato":"1",
      "DiasEnfermedad":"0.45",
      "DiasClima":"3.85",
      "OtrosDiasNL":"5",
      "PctGuarderias":"1",
      "PctRetiro":"2",
      "PctRiesgos":"7.58875",
      "PctINFONAVIT":"5"
    }
    """;

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FSR construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYBarraInferior_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{preset}: el fondo central del formulario es CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelMain").BackColor.ToArgb(),
            $"{preset}: el cuerpo usa CenterBg.");

        Assert.AreEqual(paleta.HeaderDark.ToArgb(), escenario.Buscar("panelTop").BackColor.ToArgb(),
            $"{preset}: la banda del título usa HeaderDark.");
        var subtitulo = (Label)escenario.Buscar("lblSubtitulo");
        Assert.AreEqual(paleta.SubtitleText.ToArgb(), subtitulo.ForeColor.ToArgb(),
            $"{preset}: el subtítulo usa SubtitleText.");
        Assert.AreEqual(Color.Transparent.ToArgb(), subtitulo.BackColor.ToArgb(),
            $"{preset}: el subtítulo es transparente sobre el header.");

        Assert.AreEqual(paleta.SecondaryBg.ToArgb(), escenario.Buscar("panelBottom").BackColor.ToArgb(),
            $"{preset}: la barra de acciones usa SecondaryBg.");
        Assert.AreEqual(paleta.Brand.ToArgb(), escenario.Buscar("lblTextoFSR").ForeColor.ToArgb(),
            $"{preset}: 'FSR =' usa el acento de marca.");
        Assert.AreEqual(paleta.Brand.ToArgb(), escenario.Buscar("lblResultadoFSR").ForeColor.ToArgb(),
            $"{preset}: el resultado grande usa el acento de marca.");
        Assert.AreEqual(paleta.Muted.ToArgb(), escenario.Buscar("lblUnidadFSR").ForeColor.ToArgb(),
            $"{preset}: '(adimensional)' usa Muted.");

        // Los hosts se crean DESPUÉS del tema y capturan el BackColor ya
        // tematizado del formulario como aire de la tarjeta.
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelTopHost").BackColor.ToArgb(),
            $"{preset}: el host del header captura CenterBg.");
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Buscar("panelBottomHost").BackColor.ToArgb(),
            $"{preset}: el host de la barra inferior captura CenterBg.");

        var aplicar = (Button)escenario.Buscar("btnAplicar");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), aplicar.BackColor.ToArgb(),
            $"{preset}: 'Aplicar' es la acción primaria.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), aplicar.ForeColor.ToArgb(),
            $"{preset}: 'Aplicar' usa primer plano OnBrand.");
        Assert.AreEqual(0, aplicar.FlatAppearance.BorderSize,
            $"{preset}: 'Aplicar' no dibuja borde propio.");

        var restaurar = (Button)escenario.Buscar("btnRestaurar");
        Assert.AreEqual(paleta.Surface.ToArgb(), restaurar.BackColor.ToArgb(),
            $"{preset}: 'Restaurar' es secundario neutral.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), restaurar.ForeColor.ToArgb(),
            $"{preset}: el texto de 'Restaurar' usa Ink2.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), restaurar.FlatAppearance.BorderColor.ToArgb(),
            $"{preset}: 'Restaurar' conserva el hairline de superficie.");
        Assert.AreEqual(1, restaurar.FlatAppearance.BorderSize,
            $"{preset}: 'Restaurar' conserva su borde.");

        var cerrar = (Button)escenario.Buscar("btnCerrar");
        Assert.AreEqual(paleta.Error.ToArgb(), cerrar.BackColor.ToArgb(),
            $"{preset}: 'Cerrar' es destructiva (Error).");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), cerrar.ForeColor.ToArgb(),
            $"{preset}: 'Cerrar' usa primer plano OnBrand.");
        Assert.AreEqual(0, cerrar.FlatAppearance.BorderSize,
            $"{preset}: 'Cerrar' no dibuja borde propio.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GruposValoresEntradasYCombos_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        foreach (string nombre in GruposTinta)
        {
            var grupo = (GroupBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), grupo.BackColor.ToArgb(),
                $"{preset}: la tarjeta '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), grupo.ForeColor.ToArgb(),
                $"{preset}: los rótulos heredados de '{nombre}' usan Ink2.");
        }

        var grupoFsr = (GroupBox)escenario.Buscar("grpFSRCalc");
        Assert.AreEqual(paleta.Surface.ToArgb(), grupoFsr.BackColor.ToArgb(),
            $"{preset}: la tarjeta del FSR final usa Surface.");
        Assert.AreEqual(paleta.Brand.ToArgb(), grupoFsr.ForeColor.ToArgb(),
            $"{preset}: el rótulo del FSR final usa el acento de marca.");

        // Valores en marca y rótulos en Ink2; lblDNLAVal queda excluido porque
        // ActualizarUI() posee su color de advertencia. lblFSRTxt es la
        // excepción acentuada dentro de los rótulos.
        foreach (string nombreGrupo in GruposResultados)
        {
            var grupo = (GroupBox)escenario.Buscar(nombreGrupo);
            foreach (Label etiqueta in grupo.Controls.OfType<Label>())
            {
                if (etiqueta.Name == "lblDNLAVal")
                    continue;

                if (etiqueta.Name.EndsWith("Val", StringComparison.Ordinal))
                {
                    Assert.AreEqual(paleta.Brand.ToArgb(), etiqueta.ForeColor.ToArgb(),
                        $"{preset}: el valor '{etiqueta.Name}' usa el acento de marca.");
                }
                else if (etiqueta.Name.EndsWith("Txt", StringComparison.Ordinal)
                         && etiqueta.Name != "lblFSRTxt")
                {
                    Assert.AreEqual(paleta.Ink2.ToArgb(), etiqueta.ForeColor.ToArgb(),
                        $"{preset}: el rótulo '{etiqueta.Name}' usa Ink2.");
                }
            }
        }

        Assert.AreEqual(paleta.Brand.ToArgb(), escenario.Buscar("lblFSRTxt").ForeColor.ToArgb(),
            $"{preset}: el rótulo de fórmula final usa el acento de marca.");

        foreach (string nombre in EditoresNumericos)
        {
            var nud = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), nud.BackColor.ToArgb(),
                $"{preset}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), nud.ForeColor.ToArgb(),
                $"{preset}: el texto del editor '{nombre}' usa Ink.");

            if (nud.Controls.Count > 0)
            {
                Assert.AreEqual(paleta.Surface.ToArgb(), nud.Controls[0].BackColor.ToArgb(),
                    $"{preset}: los botones +/- de '{nombre}' siguen la superficie.");
            }
        }

        foreach (string nombre in new[] { "cboSemestre", "cboJornada" })
        {
            var combo = (ComboBox)escenario.Buscar(nombre);
            Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle,
                $"{preset}: el selector '{nombre}' pierde el estilo nativo.");
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
                $"{preset}: el selector '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), combo.ForeColor.ToArgb(),
                $"{preset}: el texto del selector '{nombre}' usa Ink.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void DNLA_ConservaAdvertenciaRojaYRamaNormal_TrasReaplicarElTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        var dnla = (Label)escenario.Buscar("lblDNLAVal");
        var calendario = (NumericUpDown)escenario.Buscar("nudDiasCalendario");

        // Defaults reales: días no laborados < días calendario => rama normal.
        // La condición la sigue poseyendo Recalcular(): nudDiasCalendario
        // dispara ValueChanged; el mínimo (1) queda por debajo de los días no
        // laborados por defecto (~75.65) y el máximo (366) por encima de ellos.
        // Así ambos estados son deterministas sin duplicar la lógica del FSR.
        Assert.AreEqual(paleta.Ink.ToArgb(), dnla.ForeColor.ToArgb(),
            $"{preset}: con los defaults la rama normal usa Ink.");

        // El propio Recalcular() del producto decide la advertencia al mover el
        // editor al mínimo: días no laborados >= 1 => rojo exacto.
        calendario.Value = calendario.Minimum;
        Assert.AreEqual(Color.Red.ToArgb(), dnla.ForeColor.ToArgb(),
            $"{preset}: la advertencia debe ser el Color.Red exacto.");

        escenario.Form.AplicarTema();
        Assert.AreEqual(Color.Red.ToArgb(), dnla.ForeColor.ToArgb(),
            $"{preset}: reaplicar el tema no puede borrar la advertencia roja.");

        // Máximo de calendario: la condición deja de cumplirse y vuelve la
        // tinta de la paleta; el tema reaplicado tampoco la pisa.
        calendario.Value = calendario.Maximum;
        Assert.AreEqual(paleta.Ink.ToArgb(), dnla.ForeColor.ToArgb(),
            $"{preset}: la rama normal usa el token Ink de la paleta activa.");

        escenario.Form.AplicarTema();
        Assert.AreEqual(paleta.Ink.ToArgb(), dnla.ForeColor.ToArgb(),
            $"{preset}: reaplicar el tema conserva la rama normal en Ink.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Titulo_ConColorDeUsuario_QuedaBajoEditableReportTitleHelper(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset, SembrarTituloDeUsuario);

        AssertarTituloDeUsuario(escenario.Form, preset.ToString());

        // Reaplicar el tema no debe robar el título al helper.
        escenario.Form.AplicarTema();
        escenario.Form.AplicarTema();
        AssertarTituloDeUsuario(escenario.Form, $"{preset} tras reaplicar el tema");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ContratoRibbon_GridYColumnaPermanecenNulos_TrasReaplicarTema(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset);
        FormFSR form = escenario.Form;

        // FSR no expone grid formateable: nunca crea un grid dummy.
        Assert.IsNull(form.GridPrincipal, $"{preset}: GridPrincipal debe permanecer null.");
        Assert.IsNull(form.ColumnaSeleccionada, $"{preset}: ColumnaSeleccionada debe permanecer null.");

        form.AplicarTema();
        form.AplicarTema();

        Assert.IsNull(form.GridPrincipal,
            $"{preset}: GridPrincipal sigue null tras reaplicar el tema.");
        Assert.IsNull(form.ColumnaSeleccionada,
            $"{preset}: ColumnaSeleccionada sigue null tras reaplicar el tema.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TemaReaplicado_NoEscribeParametrosNiConfiguracionPersistida(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FsrTemaEscenario(preset, SembrarEstadoPersistido);

        // El helper del título persiste al construir: la línea base se toma
        // DESPUÉS del constructor.
        escenario.Contexto.ChangeTracker.Clear();
        (int titulos, int formatos, int columnas) antes =
            ContarFilas(escenario.DbPath, escenario.Proyecto.Id);
        string? parametrosAntes = LeerParametrosFsr(escenario.DbPath, escenario.Proyecto.Id);
        TituloPersistido tituloAntes = LeerTitulo(escenario.DbPath, escenario.Proyecto.Id);

        Assert.IsFalse(string.IsNullOrEmpty(parametrosAntes),
            $"{preset}: la semilla de parámetros debe persistirse para que la aserción sea significativa.");

        escenario.Form.AplicarTema();
        escenario.Form.AplicarTema();

        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{preset}: el tema no debe dejar cambios pendientes en el DbContext.");
        Assert.AreEqual(antes, ContarFilas(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe crear filas de configuración ni formatos.");
        Assert.AreEqual(parametrosAntes, LeerParametrosFsr(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe reescribir ParametrosFSR.");
        Assert.AreEqual(tituloAntes, LeerTitulo(escenario.DbPath, escenario.Proyecto.Id),
            $"{preset}: el tema no debe modificar la configuración persistida del título.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void SembrarTituloDeUsuario(SOPROContext ctx, int proyectoId)
    {
        new ConfiguracionTituloReporteService(ctx).Guardar(
            proyectoId,
            ModuloTitulo,
            "FSR propio del usuario",
            "Segoe UI",
            18f,
            negrita: true,
            cursiva: false,
            ColorTituloUsuario);
        ctx.ChangeTracker.Clear();
    }

    private static void SembrarEstadoPersistido(SOPROContext ctx, int proyectoId)
    {
        SembrarTituloDeUsuario(ctx, proyectoId);

        Proyecto proyecto = ctx.Proyectos.Single(p => p.Id == proyectoId);
        proyecto.ParametrosFSR = ParametrosFsrSeed;
        ctx.SaveChanges();
        ctx.ChangeTracker.Clear();
    }

    private static void AssertarTituloDeUsuario(FormFSR form, string contexto)
    {
        var titulo = (Label)form.Controls.Find("lblTitulo", searchAllChildren: true).Single();
        Assert.AreEqual("FSR propio del usuario", titulo.Text,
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
        Assert.AreEqual(Color.Transparent.ToArgb(), editar.BackColor.ToArgb(),
            $"{contexto}: el botón de edición no se recolorea con el tema.");
    }

    private static (int titulos, int formatos, int columnas) ContarFilas(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return (
            ctx.ConfiguracionesTituloReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.FormatosCeldaReporte.Count(x => x.ProyectoId == proyectoId),
            ctx.ColumnasPersonalizadas.Count(x => x.ProyectoId == proyectoId));
    }

    private static string? LeerParametrosFsr(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        return ctx.Proyectos.AsNoTracking()
            .Where(x => x.Id == proyectoId)
            .Select(x => x.ParametrosFSR)
            .Single();
    }

    private static TituloPersistido LeerTitulo(string dbPath, int proyectoId)
    {
        using var ctx = new SOPROContext(dbPath);
        ConfiguracionTituloReporte cfg = ctx.ConfiguracionesTituloReporte
            .AsNoTracking()
            .Single(x => x.ProyectoId == proyectoId && x.Modulo == ModuloTitulo);
        return new TituloPersistido(
            cfg.TextoTitulo, cfg.NombreFuente, cfg.TamanoFuente,
            cfg.Negrita, cfg.Cursiva, cfg.ColorTexto);
    }

    private sealed record TituloPersistido(
        string TextoTitulo, string NombreFuente, float TamanoFuente,
        bool Negrita, bool Cursiva, string ColorTexto);
}
