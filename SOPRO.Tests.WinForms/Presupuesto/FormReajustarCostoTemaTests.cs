using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #249 — tema del diálogo <see cref="FormReajustarCosto"/> en los tres
/// presets (Azul claro, Grafito claro y Verde claro) y sus dos contextos reales
/// (concepto hoja con <c>Reajustar costo</c> y agrupador con
/// <c>Reajustar costo de agrupador</c>).
///
/// El diálogo se construye directamente, sin <c>Show</c>/<c>ShowDialog</c>, sin
/// base de datos y sin persistencia. El tema es SOLO pintura: debe aplicarse al
/// final del constructor, ser idempotente y no alterar geometría, fuentes,
/// textos, estados (casillas, valor numérico), DialogResult, referencias
/// AcceptButton/CancelButton, archivos ni ventanas. El formulario y Aplicar
/// conservan <c>DialogResult.None</c>; Cancelar conserva <c>Cancel</c>, que
/// WinForms asigna al fijar <c>Form.CancelButton</c>. La paleta es GLOBAL al
/// proceso: la clase está marcada [DoNotParallelize] y cada escenario restaura
/// el preset al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y la cultura durante la construcción.
public class FormReajustarCostoTemaTests
{
    private const decimal ActualHoja = 1017.80m;
    private const decimal ActualAgrupador = 700m;
    private const decimal ActualNegativo = -250.75m;

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de reajuste de costo construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Constructor_AplicaElTemaYConservaElContenidoDelDialogo(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        decimal actual = ActualPositivo(agrupador);
        using var escenario = new FormReajustarCostoTemaEscenario(preset, agrupador, actual);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{Modo(agrupador)}/{presetId}";

        // El constructor ya dejó el diálogo vestido sin invocar la costura.
        AssertarTema(escenario, paleta, contexto);
        AssertarGeometriaYTextos(escenario, contexto);
        AssertarEstadoInicial(escenario, contexto, actual);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
        Assert.AreEqual(0, escenario.CapturarArchivos().Count,
            $"{contexto}: construir/tematizar no crea archivos.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void MontoObjetivo_InicialPositivoSeConservaYNoPositivoCaeAUno(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        decimal positivo = ActualPositivo(agrupador);
        string contexto = $"{Modo(agrupador)}/{presetId}";

        using var escenarioPositivo = new FormReajustarCostoTemaEscenario(preset, agrupador, positivo);
        Assert.AreEqual(positivo, escenarioPositivo.Form.TargetAmount,
            $"{contexto}: el objetivo inicial es el monto actual positivo.");
        Assert.AreEqual(2, escenarioPositivo.Objetivo.DecimalPlaces,
            $"{contexto}: el objetivo conserva dos decimales.");
        Assert.AreEqual(1000000000m, escenarioPositivo.Objetivo.Maximum,
            $"{contexto}: el objetivo conserva su máximo.");
        Assert.IsTrue(escenarioPositivo.Objetivo.ThousandsSeparator,
            $"{contexto}: el objetivo conserva el separador de miles.");
        Assert.AreEqual(escenarioPositivo.TextoActualEsperado, escenarioPositivo.MontoActual.Text,
            $"{contexto}: el monto actual positivo conserva su texto cultural.");

        escenarioPositivo.AplicarTemaDosVeces();
        Assert.AreEqual(positivo, escenarioPositivo.Form.TargetAmount,
            $"{contexto}: reaplicar el tema no cambia el objetivo positivo.");
        Assert.AreEqual(MatrixAdjustmentScopes.ManoDeObra,
            escenarioPositivo.Form.SelectedScopes,
            $"{contexto}: reaplicar el tema no cambia el alcance inicial.");

        using var escenarioCero = new FormReajustarCostoTemaEscenario(preset, agrupador, 0m);
        Assert.AreEqual(1m, escenarioCero.Form.TargetAmount,
            $"{contexto}: un monto actual cero cae al fallback 1.");
        Assert.AreEqual(
            $"Monto actual: {0m.ToString("C2", FormReajustarCostoTemaEscenario.Cultura)}",
            escenarioCero.MontoActual.Text,
            $"{contexto}: el texto del monto actual cero conserva la cultura.");

        using var escenarioNegativo =
            new FormReajustarCostoTemaEscenario(preset, agrupador, ActualNegativo);
        Assert.AreEqual(1m, escenarioNegativo.Form.TargetAmount,
            $"{contexto}: un monto actual negativo cae al fallback 1.");
        Assert.AreEqual(
            $"Monto actual: {ActualNegativo.ToString("C2", FormReajustarCostoTemaEscenario.Cultura)}",
            escenarioNegativo.MontoActual.Text,
            $"{contexto}: el texto del monto actual negativo conserva la cultura.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void AplicarTema_EsIdempotenteYNoAlteraEstructuraEstadosNiArchivos(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario =
            new FormReajustarCostoTemaEscenario(preset, agrupador, ActualPositivo(agrupador));
        string contexto = $"{Modo(agrupador)}/{presetId}";

        string contratoAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        string funcionalAntes = escenario.CapturarEstadoFuncional();
        List<string> archivosAntes = escenario.CapturarArchivos();
        List<string> ventanasAntes = FormReajustarCostoTemaEscenario.CapturarVentanas();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(contratoAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes, textos y estado nativo quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: no se mueven controles ni cambian textos, fuentes, tamaños, tabulación o referencias.");
        Assert.AreEqual(funcionalAntes, escenario.CapturarEstadoFuncional(),
            $"{contexto}: objetivo, alcances, casillas, DialogResult y textos funcionales quedan idénticos.");
        CollectionAssert.AreEquivalent(archivosAntes, escenario.CapturarArchivos(),
            $"{contexto}: reaplicar el tema no crea ni modifica archivos.");
        CollectionAssert.AreEquivalent(ventanasAntes,
            FormReajustarCostoTemaEscenario.CapturarVentanas(),
            $"{contexto}: reaplicar el tema no abre ni cierra ventanas.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void AlcancesYValor_SobrevivenLaReaplicacionDelTema(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario =
            new FormReajustarCostoTemaEscenario(preset, agrupador, ActualPositivo(agrupador));
        string contexto = $"{Modo(agrupador)}/{presetId}";

        // Por omisión sólo Mano de obra.
        Assert.AreEqual(MatrixAdjustmentScopes.ManoDeObra,
            escenario.Form.SelectedScopes,
            $"{contexto}: sólo Mano de obra viene seleccionada.");
        Assert.IsTrue(escenario.CasillaManoObra.Checked,
            $"{contexto}: Mano de obra está marcada por omisión.");
        Assert.IsFalse(escenario.CasillaMateriales.Checked,
            $"{contexto}: Materiales no está marcado por omisión.");
        Assert.IsFalse(escenario.CasillaMaquinaria.Checked,
            $"{contexto}: Maquinaria no está marcada por omisión.");
        Assert.IsFalse(escenario.CasillaHerramienta.Checked,
            $"{contexto}: Herramienta no está marcada por omisión.");

        escenario.CasillaManoObra.Checked = false;
        escenario.CasillaMateriales.Checked = true;
        escenario.CasillaMaquinaria.Checked = true;
        escenario.CasillaHerramienta.Checked = false;
        escenario.Objetivo.Value = 2500.75m;

        MatrixAdjustmentScopes esperado =
            MatrixAdjustmentScopes.Materiales | MatrixAdjustmentScopes.Maquinaria;
        Assert.AreEqual(esperado, escenario.Form.SelectedScopes,
            $"{contexto}: el alcance refleja las casillas elegidas.");
        Assert.AreEqual(2500.75m, escenario.Form.TargetAmount,
            $"{contexto}: el valor numérico elegido se conserva antes del tema.");

        int clics = 0;
        int cambiosCasilla = 0;
        int cambiosValor = 0;
        escenario.BtnAplicar.Click += (_, __) => clics++;
        escenario.BtnCancelar.Click += (_, __) => clics++;
        escenario.CasillaManoObra.CheckedChanged += (_, __) => cambiosCasilla++;
        escenario.CasillaMateriales.CheckedChanged += (_, __) => cambiosCasilla++;
        escenario.CasillaMaquinaria.CheckedChanged += (_, __) => cambiosCasilla++;
        escenario.CasillaHerramienta.CheckedChanged += (_, __) => cambiosCasilla++;
        escenario.Objetivo.ValueChanged += (_, __) => cambiosValor++;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(esperado, escenario.Form.SelectedScopes,
            $"{contexto}: reaplicar el tema no cambia el alcance elegido.");
        Assert.AreEqual(2500.75m, escenario.Form.TargetAmount,
            $"{contexto}: reaplicar el tema no cambia el valor numérico elegido.");
        Assert.IsFalse(escenario.CasillaManoObra.Checked,
            $"{contexto}: Mano de obra conserva su desmarque.");
        Assert.IsTrue(escenario.CasillaMateriales.Checked,
            $"{contexto}: Materiales conserva su marca.");
        Assert.IsTrue(escenario.CasillaMaquinaria.Checked,
            $"{contexto}: Maquinaria conserva su marca.");
        Assert.IsFalse(escenario.CasillaHerramienta.Checked,
            $"{contexto}: Herramienta conserva su desmarque.");
        Assert.AreEqual(0, clics,
            $"{contexto}: el tema no dispara clics (ni manejadores con MessageBox).");
        Assert.AreEqual(0, cambiosCasilla,
            $"{contexto}: el tema no dispara CheckedChanged.");
        Assert.AreEqual(0, cambiosValor,
            $"{contexto}: el tema no dispara ValueChanged.");
        Assert.AreEqual(DialogResult.None, escenario.BtnAplicar.DialogResult,
            $"{contexto}: el tema no toca el DialogResult de Aplicar.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: el tema no toca el DialogResult de Cancelar.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Botones_ConservanReferenciasResultadosYGeometria(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario =
            new FormReajustarCostoTemaEscenario(preset, agrupador, ActualPositivo(agrupador));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{Modo(agrupador)}/{presetId}";

        Button aplicar = escenario.BtnAplicar;
        Button cancelar = escenario.BtnCancelar;

        Assert.AreSame(aplicar, escenario.Form.AcceptButton,
            $"{contexto}: Aplicar es el AcceptButton.");
        Assert.AreSame(cancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar es el CancelButton.");
        Assert.AreEqual(DialogResult.None, aplicar.DialogResult,
            $"{contexto}: Aplicar conserva DialogResult.None (su Click decide el resultado).");
        Assert.AreEqual(DialogResult.Cancel, cancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel (lo asigna Form.CancelButton).");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el diálogo conserva DialogResult.None.");

        escenario.AplicarTemaDosVeces();

        Assert.AreSame(aplicar, escenario.Form.AcceptButton,
            $"{contexto}: reaplicar el tema no reemplaza el AcceptButton.");
        Assert.AreSame(cancelar, escenario.Form.CancelButton,
            $"{contexto}: reaplicar el tema no reemplaza el CancelButton.");
        Assert.AreEqual(DialogResult.None, aplicar.DialogResult,
            $"{contexto}: reaplicar el tema no asigna DialogResult a Aplicar.");
        Assert.AreEqual(DialogResult.Cancel, cancelar.DialogResult,
            $"{contexto}: reaplicar el tema no cambia el DialogResult de Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: reaplicar el tema no cambia el DialogResult del diálogo.");
        Assert.AreEqual("Aplicar", aplicar.Text, $"{contexto}: el texto de Aplicar no cambia.");
        Assert.AreEqual("Cancelar", cancelar.Text, $"{contexto}: el texto de Cancelar no cambia.");
        Assert.AreEqual(new Point(274, 222), aplicar.Location,
            $"{contexto}: el tema no mueve Aplicar.");
        Assert.AreEqual(new Point(368, 222), cancelar.Location,
            $"{contexto}: el tema no mueve Cancelar.");
        Assert.AreEqual(86, aplicar.Width, $"{contexto}: el tema no redimensiona Aplicar.");
        Assert.AreEqual(86, cancelar.Width, $"{contexto}: el tema no redimensiona Cancelar.");
        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(aplicar.Bounds),
            $"{contexto}: Aplicar queda dentro del área cliente.");
        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(cancelar.Bounds),
            $"{contexto}: Cancelar queda dentro del área cliente.");

        AssertarBotones(escenario, paleta, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Botones_RelevanSuBackColorAlTemaEnAplicarYCancelar(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario =
            new FormReajustarCostoTemaEscenario(preset, agrupador, ActualPositivo(agrupador));
        string contexto = $"{Modo(agrupador)}/{presetId}";

        // Sin UseVisualStyleBackColor=false el botón con estilo visual del
        // sistema ignora el BackColor temático. Debe ser false en AMBOS.
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnAplicar.FlatStyle,
            $"{contexto}: Aplicar es plano.");
        Assert.IsFalse(escenario.BtnAplicar.UseVisualStyleBackColor,
            $"{contexto}: Aplicar releva su BackColor al tema.");
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnCancelar.FlatStyle,
            $"{contexto}: Cancelar es plano.");
        Assert.IsFalse(escenario.BtnCancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar releva su BackColor al tema.");

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(FlatStyle.Flat, escenario.BtnAplicar.FlatStyle,
            $"{contexto}: reaplicar conserva Aplicar plano.");
        Assert.IsFalse(escenario.BtnAplicar.UseVisualStyleBackColor,
            $"{contexto}: reaplicar conserva el relevo del BackColor en Aplicar.");
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnCancelar.FlatStyle,
            $"{contexto}: reaplicar conserva Cancelar plano.");
        Assert.IsFalse(escenario.BtnCancelar.UseVisualStyleBackColor,
            $"{contexto}: reaplicar conserva el relevo del BackColor en Cancelar.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void MontoActual_ConservaElTextoDeLaCulturaYElTemaNoLoReformatea(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        decimal actual = ActualPositivo(agrupador);
        using var escenario = new FormReajustarCostoTemaEscenario(preset, agrupador, actual);
        string contexto = $"{Modo(agrupador)}/{presetId}";

        string esperadoCultural = escenario.TextoActualEsperado;
        string esperadoInvariante =
            $"Monto actual: {actual.ToString("C2", CultureInfo.InvariantCulture)}";

        Assert.AreEqual(esperadoCultural, escenario.MontoActual.Text,
            $"{contexto}: el texto usa la cultura activa al construir.");
        Assert.AreNotEqual(esperadoInvariante, esperadoCultural,
            $"{contexto}: el caso debe distinguir la cultura de la invariante.");
        Assert.AreEqual(esperadoCultural, escenario.MontoActual.Text,
            $"{contexto}: el tema no reformatea el monto actual.");

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(esperadoCultural, escenario.MontoActual.Text,
            $"{contexto}: reaplicar el tema conserva el texto cultural del monto actual.");
        Assert.AreEqual(new Point(16, 62), escenario.MontoActual.Location,
            $"{contexto}: reaplicar el tema no mueve el monto actual.");
        Assert.AreEqual(438, escenario.MontoActual.Width,
            $"{contexto}: reaplicar el tema no redimensiona el monto actual.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Tema_NoEscribeArchivosNiAbreVentanasYRestauraLaPaleta(
        string presetId,
        bool agrupador)
    {
        FormReajustarCostoTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        string culturaPrevia = CultureInfo.CurrentCulture.Name;
        string culturaUiPrevia = CultureInfo.CurrentUICulture.Name;
        List<string> ventanasAntes = FormReajustarCostoTemaEscenario.CapturarVentanas();
        string contexto = $"{Modo(agrupador)}/{presetId}";

        var escenario = new FormReajustarCostoTemaEscenario(
            preset, agrupador, ActualPositivo(agrupador));
        try
        {
            Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                $"{contexto}: el escenario activa el preset solicitado.");
            Assert.AreEqual(culturaPrevia, CultureInfo.CurrentCulture.Name,
                $"{contexto}: el escenario restaura la cultura del proceso tras construir.");
            Assert.AreEqual(culturaUiPrevia, CultureInfo.CurrentUICulture.Name,
                $"{contexto}: el escenario restaura la cultura de UI tras construir.");
            Assert.IsFalse(escenario.Form.Visible,
                $"{contexto}: el formulario nunca se muestra.");
            Assert.IsFalse(System.Windows.Forms.Application.OpenForms.Cast<Form>().Contains(escenario.Form),
                $"{contexto}: el formulario no entra en OpenForms.");
            Assert.AreEqual(0, escenario.CapturarArchivos().Count,
                $"{contexto}: construir no crea archivos ni bases.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormReajustarCostoTemaEscenario.CapturarVentanas(),
                $"{contexto}: construir no abre ventanas.");

            int clics = 0;
            escenario.BtnAplicar.Click += (_, __) => clics++;
            escenario.BtnCancelar.Click += (_, __) => clics++;

            escenario.AplicarTemaDosVeces();

            Assert.AreEqual(0, escenario.CapturarArchivos().Count,
                $"{contexto}: tematizar no crea archivos ni bases.");
            CollectionAssert.AreEquivalent(ventanasAntes,
                FormReajustarCostoTemaEscenario.CapturarVentanas(),
                $"{contexto}: tematizar no abre ventanas ni diálogos.");
            Assert.AreEqual(0, clics,
                $"{contexto}: tematizar no dispara los manejadores de clic (MessageBox).");
            Assert.IsFalse(escenario.Form.IsDisposed,
                $"{contexto}: tematizar no cierra el diálogo.");
            Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
                $"{contexto}: tematizar no cierra el diálogo con un resultado.");
        }
        finally
        {
            escenario.Dispose();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            $"{contexto}: el escenario restaura la paleta global previa.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarTema(
        FormReajustarCostoTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del diálogo es CenterBg.");

        // Rótulos: tinta de dato activa sobre el aire del cuerpo y leyenda de
        // campo en tinta secundaria, con contraste AA en los tres presets.
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.RotuloContexto.ForeColor.ToArgb(),
            $"{contexto}: el rótulo de contexto usa Ink.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.MontoActual.ForeColor.ToArgb(),
            $"{contexto}: el monto actual usa Ink.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.MontoObjetivo.ForeColor.ToArgb(),
            $"{contexto}: el rótulo del monto objetivo usa Ink2.");

        FormReajustarCostoTemaEscenario.AssertarContraste(
            escenario.RotuloContexto.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: rótulo de contexto sobre CenterBg");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            escenario.MontoActual.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: monto actual sobre CenterBg");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            escenario.MontoObjetivo.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: rótulo del monto objetivo sobre CenterBg");

        // Grupo de rubros: superficie del tema con rótulo en tinta secundaria.
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.GrupoRubros.BackColor.ToArgb(),
            $"{contexto}: el grupo de rubros usa Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), escenario.GrupoRubros.ForeColor.ToArgb(),
            $"{contexto}: el rótulo del grupo de rubros usa Ink2.");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            escenario.GrupoRubros.ForeColor, escenario.GrupoRubros.BackColor, 4.5,
            $"{contexto}: rótulo del grupo sobre Surface");

        // Casillas: relevan su BackColor (UseVisualStyleBackColor=false) y
        // usan tinta secundaria sobre la superficie del grupo.
        foreach (CheckBox casilla in escenario.Casillas)
        {
            Assert.IsFalse(casilla.UseVisualStyleBackColor,
                $"{contexto}: la casilla '{casilla.Text}' debe relevar su BackColor al tema.");
            Assert.AreEqual(paleta.Surface.ToArgb(), casilla.BackColor.ToArgb(),
                $"{contexto}: la casilla '{casilla.Text}' usa Surface.");
            Assert.AreEqual(paleta.Ink2.ToArgb(), casilla.ForeColor.ToArgb(),
                $"{contexto}: la casilla '{casilla.Text}' usa Ink2.");
            FormReajustarCostoTemaEscenario.AssertarContraste(
                casilla.ForeColor, casilla.BackColor, 4.5,
                $"{contexto}: texto de la casilla '{casilla.Text}'");
        }

        // Editor numérico: superficie con tinta y botones +/- alineados con el
        // mismo campo (los pinta el sistema).
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Objetivo.BackColor.ToArgb(),
            $"{contexto}: el objetivo usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), escenario.Objetivo.ForeColor.ToArgb(),
            $"{contexto}: el objetivo usa Ink.");
        Assert.IsTrue(escenario.Objetivo.Controls.Count > 0,
            $"{contexto}: el numérico debe exponer sus botones internos.");
        foreach (Control hijo in escenario.Objetivo.Controls)
        {
            Assert.AreEqual(paleta.Surface.ToArgb(), hijo.BackColor.ToArgb(),
                $"{contexto}: el botón interno del numérico usa Surface.");
        }
        FormReajustarCostoTemaEscenario.AssertarContraste(
            escenario.Objetivo.ForeColor, escenario.Objetivo.BackColor, 4.5,
            $"{contexto}: valor del objetivo");

        AssertarBotones(escenario, paleta, contexto);
    }

    private static void AssertarBotones(
        FormReajustarCostoTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Button aplicar = escenario.BtnAplicar;
        Assert.AreEqual(FlatStyle.Flat, aplicar.FlatStyle,
            $"{contexto}: Aplicar conserva el estilo plano del tema.");
        Assert.IsFalse(aplicar.UseVisualStyleBackColor,
            $"{contexto}: Aplicar releva su BackColor al tema.");
        Assert.AreEqual(0, aplicar.FlatAppearance.BorderSize,
            $"{contexto}: Aplicar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), aplicar.ForeColor.ToArgb(),
            $"{contexto}: Aplicar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), aplicar.BackColor.ToArgb(),
            $"{contexto}: Aplicar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            aplicar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Aplicar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            aplicar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Aplicar.");

        Button cancelar = escenario.BtnCancelar;
        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{contexto}: Cancelar conserva el estilo plano del tema.");
        Assert.IsFalse(cancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar releva su BackColor al tema.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.Muted.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{contexto}: Cancelar es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            cancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            cancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Cancelar.");

        FormReajustarCostoTemaEscenario.AssertarContraste(
            aplicar.ForeColor, aplicar.BackColor, 4.5,
            $"{contexto}: texto de Aplicar");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            cancelar.ForeColor, cancelar.BackColor, 4.5,
            $"{contexto}: texto de Cancelar");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5,
            $"{contexto}: primario en hover");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5,
            $"{contexto}: primario presionado");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HoverBg, 4.5,
            $"{contexto}: neutral en hover");
        FormReajustarCostoTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.SelBg, 4.5,
            $"{contexto}: neutral presionado");

        Assert.AreNotEqual(aplicar.BackColor.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: primario y neutral no comparten relleno.");
        Assert.AreNotEqual(aplicar.ForeColor.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{contexto}: primario y neutral se distinguen por el texto.");
    }

    private static void AssertarGeometriaYTextos(
        FormReajustarCostoTemaEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual(escenario.Titulo, form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(new Size(470, 260), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedDialog.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: el diálogo conserva su posición relativa al padre.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.IsFalse(form.ShowInTaskbar,
            $"{contexto}: el diálogo no aparece en la barra de tareas.");
        Assert.AreEqual(Padding.Empty, form.Padding,
            $"{contexto}: el tema no agrega padding al formulario.");
        Assert.AreEqual(9F, form.Font.Size,
            $"{contexto}: la fuente base del diálogo conserva 9pt.");

        Assert.AreEqual(escenario.ContextoTexto, escenario.RotuloContexto.Text,
            $"{contexto}: el contexto no cambia.");
        Assert.IsTrue(escenario.RotuloContexto.Font.Bold,
            $"{contexto}: el contexto conserva su negrita.");
        Assert.AreEqual(9F, escenario.RotuloContexto.Font.Size,
            $"{contexto}: el contexto conserva 9pt.");
        Assert.AreEqual(new Point(16, 16), escenario.RotuloContexto.Location,
            $"{contexto}: el tema no mueve el contexto.");
        Assert.AreEqual(new Size(438, 38), escenario.RotuloContexto.Size,
            $"{contexto}: el tema no redimensiona el contexto.");
        Assert.IsFalse(escenario.RotuloContexto.AutoSize,
            $"{contexto}: el contexto conserva su alto fijo.");

        Assert.AreEqual(escenario.TextoActualEsperado, escenario.MontoActual.Text,
            $"{contexto}: el monto actual conserva su texto cultural.");
        Assert.IsFalse(escenario.MontoActual.Font.Bold,
            $"{contexto}: el monto actual conserva su estilo regular.");
        Assert.AreEqual(new Point(16, 62), escenario.MontoActual.Location,
            $"{contexto}: el tema no mueve el monto actual.");
        Assert.AreEqual(new Size(438, 20), escenario.MontoActual.Size,
            $"{contexto}: el tema no redimensiona el monto actual.");
        Assert.IsFalse(escenario.MontoActual.AutoSize,
            $"{contexto}: el monto actual conserva su alto fijo.");

        Assert.AreEqual("Monto objetivo:", escenario.MontoObjetivo.Text,
            $"{contexto}: el rótulo del monto objetivo no cambia.");
        Assert.IsFalse(escenario.MontoObjetivo.Font.Bold,
            $"{contexto}: el rótulo del monto objetivo conserva su estilo regular.");
        Assert.AreEqual(new Point(16, 95), escenario.MontoObjetivo.Location,
            $"{contexto}: el tema no mueve el rótulo del monto objetivo.");

        Assert.AreEqual(new Point(180, 92), escenario.Objetivo.Location,
            $"{contexto}: el tema no mueve el numérico.");
        Assert.AreEqual(160, escenario.Objetivo.Width,
            $"{contexto}: el tema no redimensiona el numérico.");
        Assert.AreEqual(2, escenario.Objetivo.DecimalPlaces,
            $"{contexto}: el numérico conserva dos decimales.");
        Assert.AreEqual(1000000000m, escenario.Objetivo.Maximum,
            $"{contexto}: el numérico conserva su máximo.");
        Assert.IsTrue(escenario.Objetivo.ThousandsSeparator,
            $"{contexto}: el numérico conserva el separador de miles.");

        Assert.AreEqual(
            "Rubros a reajustar (por rendimiento/cantidad)",
            escenario.GrupoRubros.Text,
            $"{contexto}: el título del grupo no cambia.");
        Assert.AreEqual(new Point(16, 126), escenario.GrupoRubros.Location,
            $"{contexto}: el tema no mueve el grupo.");
        Assert.AreEqual(new Size(438, 82), escenario.GrupoRubros.Size,
            $"{contexto}: el tema no redimensiona el grupo.");

        Assert.AreEqual(new Point(16, 28), escenario.CasillaManoObra.Location,
            $"{contexto}: el tema no mueve Mano de obra.");
        Assert.AreEqual(new Point(152, 28), escenario.CasillaMateriales.Location,
            $"{contexto}: el tema no mueve Materiales.");
        Assert.AreEqual(new Point(268, 28), escenario.CasillaMaquinaria.Location,
            $"{contexto}: el tema no mueve Maquinaria.");
        Assert.AreEqual(new Point(16, 52), escenario.CasillaHerramienta.Location,
            $"{contexto}: el tema no mueve Herramienta.");

        Assert.AreEqual(new Point(274, 222), escenario.BtnAplicar.Location,
            $"{contexto}: el tema no mueve Aplicar.");
        Assert.AreEqual(86, escenario.BtnAplicar.Width,
            $"{contexto}: el tema no redimensiona Aplicar.");
        Assert.AreEqual(new Point(368, 222), escenario.BtnCancelar.Location,
            $"{contexto}: el tema no mueve Cancelar.");
        Assert.AreEqual(86, escenario.BtnCancelar.Width,
            $"{contexto}: el tema no redimensiona Cancelar.");

        Assert.AreEqual(3, form.Controls.OfType<Label>().Count(),
            $"{contexto}: el tema no agrega ni quita rótulos.");
        Assert.AreEqual(2, form.Controls.OfType<Button>().Count(),
            $"{contexto}: el tema no agrega ni quita botones.");
        Assert.AreEqual(1, form.Controls.OfType<GroupBox>().Count(),
            $"{contexto}: el tema no agrega ni quita grupos.");
        Assert.AreEqual(1, form.Controls.OfType<NumericUpDown>().Count(),
            $"{contexto}: el tema no agrega ni quita numéricos.");
        Assert.AreEqual(4, escenario.Casillas.Count(),
            $"{contexto}: el tema no agrega ni quita casillas.");
    }

    private static void AssertarEstadoInicial(
        FormReajustarCostoTemaEscenario escenario,
        string contexto,
        decimal objetivoEsperado)
    {
        Assert.AreEqual(objetivoEsperado, escenario.Form.TargetAmount,
            $"{contexto}: el objetivo inicial es el monto actual positivo.");
        Assert.AreEqual(MatrixAdjustmentScopes.ManoDeObra,
            escenario.Form.SelectedScopes,
            $"{contexto}: sólo Mano de obra viene seleccionada.");
        Assert.IsTrue(escenario.CasillaManoObra.Checked,
            $"{contexto}: Mano de obra está marcada.");
        Assert.IsFalse(escenario.CasillaMateriales.Checked,
            $"{contexto}: Materiales no está marcado.");
        Assert.IsFalse(escenario.CasillaMaquinaria.Checked,
            $"{contexto}: Maquinaria no está marcada.");
        Assert.IsFalse(escenario.CasillaHerramienta.Checked,
            $"{contexto}: Herramienta no está marcada.");
        Assert.AreEqual(escenario.TextoActualEsperado, escenario.MontoActual.Text,
            $"{contexto}: el monto actual conserva el texto cultural.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el diálogo conserva DialogResult.None.");
        Assert.AreEqual(DialogResult.None, escenario.BtnAplicar.DialogResult,
            $"{contexto}: Aplicar conserva DialogResult.None.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel.");
        Assert.AreSame(escenario.BtnAplicar, escenario.Form.AcceptButton,
            $"{contexto}: Aplicar es el AcceptButton.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: Cancelar es el CancelButton.");
    }

    private static decimal ActualPositivo(bool agrupador)
        => agrupador ? ActualAgrupador : ActualHoja;

    private static string Modo(bool agrupador) => agrupador ? "agrupador" : "hoja";

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }
}
