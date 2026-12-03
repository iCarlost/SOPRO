using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #263 — tema de <see cref="FormSeleccionReporteMO"/> sobre el diálogo
/// real en Azul claro, Grafito claro y Verde claro.
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente
/// y no altera textos, fuentes, geometría, TabIndex, estado de los radios,
/// resaltado de las tarjetas ni el contrato público/de diálogo
/// (<c>Seleccion</c> por omisión Catálogo, <c>AcceptButton = btnGenerar</c>,
/// <c>CancelButton = btnCancelar</c> y sus <c>DialogResult</c>).
///
/// Nunca se llama a <c>Show</c>/<c>ShowDialog</c> ni se pulsan Generar o
/// Cancelar: el diálogo no entra en
/// <see cref="System.Windows.Forms.Application.OpenForms"/> y no
/// abre ventanas. Los cambios de selección se hacen asignando
/// <c>RadioButton.Checked</c> para que los manejadores reales de
/// <c>CheckedChanged</c> repinten las tarjetas.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo al liberar (también si la
/// construcción falla).
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormSeleccionReporteMOTemaTests
{
    private const string TextoTitulo = "¿Qué reporte desea generar?";
    private const string TextoCatalogo = "Catálogo de Mano de Obra";
    private const string TextoTabulador = "Tabulador desglosado FSR";
    private const string TextoDescCatalogo =
        "Lista de insumos con clave, descripción, salario base, FSR y salario real.";
    private const string TextoDescTabulador =
        "Tabla con el cálculo FSR desglosado por cuotas IMSS/INFONAVIT para cada insumo.";
    private const string TextoGenerar = "Generar";
    private const string TextoCancelar = "Cancelar";
    private const string TextoVentana = "Seleccionar tipo de reporte";

    private static readonly string[] NombresEsperados =
    {
        "grpOpciones", "rbCatalogo", "rbTabulador", "lblTitulo",
        "panelOpcion1", "lblDescCatalogo", "panelOpcion2", "lblDescTabulador",
        "btnGenerar", "btnCancelar",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de FormSeleccionReporteMO construyen controles " +
            "WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaContenidoGeometriaYEstado(string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        List<string> ventanasAntes = FormSeleccionReporteMOTemaEscenario.CapturarVentanas();

        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        AssertarTemaBase(escenario, paleta, contexto);
        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: true);
        AssertarBotones(escenario, paleta, contexto);
        AssertarContenidoYGeometria(escenario, contexto);
        AssertarMarcoYContratos(escenario, contexto);
        AssertarSinVentanasNiModal(escenario, ventanasAntes, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tarjetas_RepintanConLosTokensAlCambiarLaSeleccionYVuelvenAlEstadoInicial(
        string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        List<string> ventanasAntes = FormSeleccionReporteMOTemaEscenario.CapturarVentanas();

        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: tarjetas dinámicas";

        int cambiosCatalogo = 0;
        int cambiosTabulador = 0;
        int clics = 0;
        escenario.RbCatalogo.CheckedChanged += (_, _) => cambiosCatalogo++;
        escenario.RbTabulador.CheckedChanged += (_, _) => cambiosTabulador++;
        escenario.BtnGenerar.Click += (_, _) => clics++;
        escenario.BtnCancelar.Click += (_, _) => clics++;

        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: true);
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: la selección pública inicial es Catálogo.");

        // Cambio real de selección: los manejadores existentes de
        // CheckedChanged deben repintar AMBAS tarjetas.
        escenario.RbTabulador.Checked = true;

        Assert.IsTrue(escenario.RbTabulador.Checked,
            $"{contexto}: Tabulador queda seleccionado.");
        Assert.IsFalse(escenario.RbCatalogo.Checked,
            $"{contexto}: Catálogo queda deseleccionado.");
        Assert.AreEqual(1, cambiosTabulador,
            $"{contexto}: el manejador de Tabulador se ejecuta una vez.");
        Assert.AreEqual(1, cambiosCatalogo,
            $"{contexto}: el manejador de Catálogo se ejecuta al deseleccionarse.");
        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: false);
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: cambiar el radio no toca la propiedad Seleccion (sólo Generar).");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: cambiar el radio no cierra el diálogo.");
        Assert.AreEqual(0, clics,
            $"{contexto}: cambiar el radio no pulsa Generar ni Cancelar.");

        // Reaplicar el tema con Tabulador seleccionado no revierte la
        // selección ni dispara los manejadores de CheckedChanged.
        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(1, cambiosTabulador,
            $"{contexto}: reaplicar el tema no dispara CheckedChanged de Tabulador.");
        Assert.AreEqual(1, cambiosCatalogo,
            $"{contexto}: reaplicar el tema no dispara CheckedChanged de Catálogo.");
        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: false);
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: reaplicar el tema no toca la propiedad Seleccion.");

        // Vuelta al estado inicial por el mismo camino real.
        escenario.RbCatalogo.Checked = true;

        Assert.IsTrue(escenario.RbCatalogo.Checked,
            $"{contexto}: Catálogo vuelve a quedar seleccionado.");
        Assert.IsFalse(escenario.RbTabulador.Checked,
            $"{contexto}: Tabulador queda deseleccionado.");
        Assert.AreEqual(2, cambiosTabulador,
            $"{contexto}: el manejador de Tabulador se ejecuta al deseleccionarse.");
        Assert.AreEqual(2, cambiosCatalogo,
            $"{contexto}: el manejador de Catálogo se ejecuta al volver a seleccionarse.");
        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: true);
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: la propiedad Seleccion sigue en Catálogo.");
        Assert.AreEqual(0, clics,
            $"{contexto}: la interacción de tarjetas no pulsa botones.");
        AssertarSinVentanasNiModal(escenario, ventanasAntes, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotenteYNoAlteraEstructuraEstadoNiArchivos(string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        List<string> ventanasAntes = FormSeleccionReporteMOTemaEscenario.CapturarVentanas();

        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: idempotencia";

        int cambiosCatalogo = 0;
        int cambiosTabulador = 0;
        int clics = 0;
        escenario.RbCatalogo.CheckedChanged += (_, _) => cambiosCatalogo++;
        escenario.RbTabulador.CheckedChanged += (_, _) => cambiosTabulador++;
        escenario.BtnGenerar.Click += (_, _) => clics++;
        escenario.BtnCancelar.Click += (_, _) => clics++;

        string contratoVisualAntes = escenario.CapturarContratoVisual();
        string estructuraAntes = escenario.CapturarEstructura();
        string funcionalAntes = escenario.CapturarEstadoFuncional();
        int controlesAntes = escenario.ContarControles();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(contratoVisualAntes, escenario.CapturarContratoVisual(),
            $"{contexto}: colores, fuentes y relieve nativo quedan idénticos.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: reaplicar el tema no mueve controles ni cambia textos, " +
            "fuentes, tamaños, TabIndex, DialogResult o referencias.");
        Assert.AreEqual(funcionalAntes, escenario.CapturarEstadoFuncional(),
            $"{contexto}: selección, radios, tarjetas y DialogResult quedan idénticos.");
        Assert.AreEqual(controlesAntes, escenario.ContarControles(),
            $"{contexto}: el tema no agrega ni quita controles.");
        Assert.AreEqual(0, clics,
            $"{contexto}: reaplicar el tema no pulsa Generar ni Cancelar.");
        Assert.AreEqual(0, cambiosCatalogo,
            $"{contexto}: reaplicar el tema no dispara CheckedChanged de Catálogo.");
        Assert.AreEqual(0, cambiosTabulador,
            $"{contexto}: reaplicar el tema no dispara CheckedChanged de Tabulador.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el diálogo.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: reaplicar el tema no cierra el diálogo con resultado.");
        Assert.AreSame(escenario.BtnGenerar, escenario.Form.AcceptButton,
            $"{contexto}: AcceptButton sigue apuntando a Generar.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: CancelButton sigue apuntando a Cancelar.");

        AssertarTarjetas(escenario, paleta, contexto, catalogoSeleccionado: true);
        AssertarBotones(escenario, paleta, contexto);
        AssertarSinVentanasNiModal(escenario, ventanasAntes, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Botones_ConservanReferenciasResultadosYContrastePrimarioSecundario(
        string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: botones";

        AssertarBotones(escenario, paleta, contexto);

        Assert.AreSame(escenario.BtnGenerar, escenario.Form.AcceptButton,
            $"{contexto}: AcceptButton es la misma instancia de Generar.");
        Assert.AreSame(escenario.BtnCancelar, escenario.Form.CancelButton,
            $"{contexto}: CancelButton es la misma instancia de Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.BtnGenerar.DialogResult,
            $"{contexto}: Generar conserva DialogResult.None (lo fija su Click).");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel (lo asigna Form.CancelButton).");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el diálogo conserva DialogResult.None.");

        Point ubicacionGenerar = escenario.BtnGenerar.Location;
        Point ubicacionCancelar = escenario.BtnCancelar.Location;
        Size tamanoGenerar = escenario.BtnGenerar.Size;
        Size tamanoCancelar = escenario.BtnCancelar.Size;

        escenario.AplicarTemaDosVeces();

        AssertarBotones(escenario, paleta, contexto);
        Assert.AreEqual(ubicacionGenerar, escenario.BtnGenerar.Location,
            $"{contexto}: reaplicar el tema no mueve Generar.");
        Assert.AreEqual(ubicacionCancelar, escenario.BtnCancelar.Location,
            $"{contexto}: reaplicar el tema no mueve Cancelar.");
        Assert.AreEqual(tamanoGenerar, escenario.BtnGenerar.Size,
            $"{contexto}: reaplicar el tema no redimensiona Generar.");
        Assert.AreEqual(tamanoCancelar, escenario.BtnCancelar.Size,
            $"{contexto}: reaplicar el tema no redimensiona Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.BtnGenerar.DialogResult,
            $"{contexto}: reaplicar el tema no asigna DialogResult a Generar.");
        Assert.AreEqual(DialogResult.Cancel, escenario.BtnCancelar.DialogResult,
            $"{contexto}: reaplicar el tema no cambia el DialogResult de Cancelar.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: reaplicar el tema no cambia el DialogResult del diálogo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TextosGeometriaYControles_SonLosActualesYSiguenEstablesTrasElTema(string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        string contexto = $"{presetId}: contenido y geometría";

        AssertarContenidoYGeometria(escenario, contexto);
        AssertarMarcoYContratos(escenario, contexto);

        string estructuraAntes = escenario.CapturarEstructura();
        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: textos, fuentes, geometría, TabIndex y estado no cambian.");
        AssertarContenidoYGeometria(escenario, contexto);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SeleccionPublica_PermaneceCatalogoHastaPulsarGenerar(string presetId)
    {
        FormSeleccionReporteMOTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
        string contexto = $"{presetId}: Seleccion";

        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: la propiedad pública inicia en Catálogo.");

        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: el tema no cambia Seleccion.");

        escenario.RbTabulador.Checked = true;
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: marcar Tabulador no cambia Seleccion (sólo Generar lo hace).");

        escenario.RbCatalogo.Checked = true;
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, escenario.Form.Seleccion,
            $"{contexto}: volver a Catálogo conserva Seleccion.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{contexto}: el diálogo sigue abierto y sin resultado.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Paleta_SeRestauraAlLiberarElEscenario(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        SoproTemaPreset previo = SoproTheme.CurrentPalette.Preset;
        SoproTemaPreset ajeno = previo == SoproTemaPreset.Grafito
            ? SoproTemaPreset.ClaroVerde
            : SoproTemaPreset.Grafito;

        SoproTheme.InitializePalette(ajeno);
        try
        {
            var escenario = new FormSeleccionReporteMOTemaEscenario(preset);
            try
            {
                Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                    $"{presetId}: el escenario activa el preset solicitado.");
                escenario.AplicarTemaDosVeces();
                Assert.AreEqual(preset, SoproTheme.CurrentPalette.Preset,
                    $"{presetId}: aplicar el tema no cambia la paleta activa.");
            }
            finally
            {
                escenario.Dispose();
            }

            Assert.AreEqual(ajeno, SoproTheme.CurrentPalette.Preset,
                $"{presetId}: liberar el escenario restaura la paleta previa.");
        }
        finally
        {
            SoproTheme.InitializePalette(previo);
        }
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarTemaBase(
        FormSeleccionReporteMOTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el fondo del diálogo usa CenterBg.");

        Assert.IsTrue(
            FormSeleccionReporteMOTemaEscenario.EsTokenDeTexto(paleta, escenario.LblTitulo.ForeColor),
            $"{contexto}: la pregunta usa un token de texto del tema; actual=" +
            $"{FormSeleccionReporteMOTemaEscenario.Argb(escenario.LblTitulo.ForeColor)}.");
        Assert.AreNotEqual(
            Color.FromArgb(51, 51, 76).ToArgb(),
            escenario.LblTitulo.ForeColor.ToArgb(),
            $"{contexto}: la pregunta no conserva el hexadecimal del Designer.");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            escenario.LblTitulo.ForeColor, escenario.Form.BackColor, 4.5,
            $"{contexto}: pregunta sobre el cuerpo");

        // El grupo es un contenedor transparente detrás de las tarjetas: el
        // tema puede dejarlo transparente o vestirlo con un fondo neutro.
        Assert.IsTrue(
            escenario.GrpOpciones.BackColor == Color.Transparent
            || FormSeleccionReporteMOTemaEscenario.EsTokenDeFondoNeutro(
                paleta, escenario.GrpOpciones.BackColor),
            $"{contexto}: el grupo usa Transparent o un fondo del tema; actual=" +
            $"{FormSeleccionReporteMOTemaEscenario.Argb(escenario.GrpOpciones.BackColor)}. " +
            FormSeleccionReporteMOTemaEscenario.TokensDeFondoTexto(paleta));
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            escenario.GrpOpciones.ForeColor,
            escenario.GrpOpciones.BackColor == Color.Transparent
                ? escenario.Form.BackColor
                : escenario.GrpOpciones.BackColor,
            4.5,
            $"{contexto}: texto del grupo");

        foreach (RadioButton radio in escenario.Radios)
        {
            AssertarRadioNativo(radio, contexto);
            Assert.IsTrue(
                FormSeleccionReporteMOTemaEscenario.EsTokenDeFondoNeutro(paleta, radio.BackColor)
                || FormSeleccionReporteMOTemaEscenario.EsTokenDeSeleccion(paleta, radio.BackColor),
                $"{contexto}: el radio '{radio.Name}' usa un fondo del tema; actual=" +
                $"{FormSeleccionReporteMOTemaEscenario.Argb(radio.BackColor)}. " +
                FormSeleccionReporteMOTemaEscenario.TokensDeFondoTexto(paleta));
            Assert.IsTrue(
                FormSeleccionReporteMOTemaEscenario.EsTokenDeTexto(paleta, radio.ForeColor),
                $"{contexto}: el radio '{radio.Name}' usa un token de texto; actual=" +
                $"{FormSeleccionReporteMOTemaEscenario.Argb(radio.ForeColor)}.");
            FormSeleccionReporteMOTemaEscenario.AssertarContraste(
                radio.ForeColor, radio.BackColor, 4.5,
                $"{contexto}: texto del radio '{radio.Name}'");
        }

        foreach (Label descripcion in new[] { escenario.LblDescCatalogo, escenario.LblDescTabulador })
        {
            Assert.IsTrue(
                FormSeleccionReporteMOTemaEscenario.EsTokenDeTexto(paleta, descripcion.ForeColor),
                $"{contexto}: la descripción '{descripcion.Name}' usa un token de texto; " +
                $"actual={FormSeleccionReporteMOTemaEscenario.Argb(descripcion.ForeColor)}.");
        }

        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            escenario.LblDescCatalogo.ForeColor, escenario.PanelOpcion1.BackColor, 4.5,
            $"{contexto}: descripción de Catálogo sobre su tarjeta");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            escenario.LblDescTabulador.ForeColor, escenario.PanelOpcion2.BackColor, 4.5,
            $"{contexto}: descripción de Tabulador sobre su tarjeta");
    }

    private static void AssertarTarjetas(
        FormSeleccionReporteMOTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto,
        bool catalogoSeleccionado)
    {
        RadioButton seleccionado = catalogoSeleccionado
            ? escenario.RbCatalogo
            : escenario.RbTabulador;
        RadioButton noSeleccionado = catalogoSeleccionado
            ? escenario.RbTabulador
            : escenario.RbCatalogo;
        Panel tarjetaSeleccionada = catalogoSeleccionado
            ? escenario.PanelOpcion1
            : escenario.PanelOpcion2;
        Panel tarjetaNoSeleccionada = catalogoSeleccionado
            ? escenario.PanelOpcion2
            : escenario.PanelOpcion1;
        Label descripcionSeleccionada = catalogoSeleccionado
            ? escenario.LblDescCatalogo
            : escenario.LblDescTabulador;
        Label descripcionNoSeleccionada = catalogoSeleccionado
            ? escenario.LblDescTabulador
            : escenario.LblDescCatalogo;

        Assert.IsTrue(seleccionado.Checked,
            $"{contexto}: '{seleccionado.Name}' debe estar seleccionado.");
        Assert.IsFalse(noSeleccionado.Checked,
            $"{contexto}: '{noSeleccionado.Name}' no debe estar seleccionado.");
        Assert.AreEqual(1, escenario.Radios.Count(radio => radio.Checked),
            $"{contexto}: debe haber exactamente un radio seleccionado.");

        Assert.IsTrue(
            FormSeleccionReporteMOTemaEscenario.EsTokenDeSeleccion(paleta, tarjetaSeleccionada.BackColor),
            $"{contexto}: la tarjeta seleccionada '{tarjetaSeleccionada.Name}' debe usar un " +
            $"fondo de selección del tema; actual=" +
            $"{FormSeleccionReporteMOTemaEscenario.Argb(tarjetaSeleccionada.BackColor)}. " +
            FormSeleccionReporteMOTemaEscenario.TokensDeFondoTexto(paleta));
        Assert.IsTrue(
            FormSeleccionReporteMOTemaEscenario.EsTokenDeFondoNeutro(paleta, tarjetaNoSeleccionada.BackColor),
            $"{contexto}: la tarjeta no seleccionada '{tarjetaNoSeleccionada.Name}' debe usar un " +
            $"fondo neutro del tema; actual=" +
            $"{FormSeleccionReporteMOTemaEscenario.Argb(tarjetaNoSeleccionada.BackColor)}. " +
            FormSeleccionReporteMOTemaEscenario.TokensDeFondoTexto(paleta));
        Assert.AreNotEqual(
            tarjetaSeleccionada.BackColor.ToArgb(),
            tarjetaNoSeleccionada.BackColor.ToArgb(),
            $"{contexto}: la tarjeta seleccionada debe distinguirse de la no seleccionada.");
        Assert.AreEqual(
            tarjetaSeleccionada.BackColor.ToArgb(),
            seleccionado.BackColor.ToArgb(),
            $"{contexto}: el radio '{seleccionado.Name}' acompaña el fondo de su tarjeta.");
        Assert.AreEqual(
            tarjetaNoSeleccionada.BackColor.ToArgb(),
            noSeleccionado.BackColor.ToArgb(),
            $"{contexto}: el radio '{noSeleccionado.Name}' acompaña el fondo de su tarjeta.");

        foreach (Panel tarjeta in escenario.Tarjetas)
        {
            Assert.AreEqual(BorderStyle.FixedSingle, tarjeta.BorderStyle,
                $"{contexto}: la tarjeta '{tarjeta.Name}' conserva su borde nativo.");
            Assert.AreEqual(Cursors.Hand, tarjeta.Cursor,
                $"{contexto}: la tarjeta '{tarjeta.Name}' conserva el cursor de mano.");
        }

        Assert.AreEqual(
            tarjetaSeleccionada.BackColor.ToArgb(),
            descripcionSeleccionada.Parent!.BackColor.ToArgb(),
            $"{contexto}: la descripción seleccionada pertenece a su tarjeta.");
        Assert.AreEqual(
            tarjetaNoSeleccionada.BackColor.ToArgb(),
            descripcionNoSeleccionada.Parent!.BackColor.ToArgb(),
            $"{contexto}: la descripción no seleccionada pertenece a su tarjeta.");
    }

    private static void AssertarRadioNativo(RadioButton radio, string contexto)
    {
        Assert.AreEqual(Appearance.Normal, radio.Appearance,
            $"{contexto}: '{radio.Name}' conserva el glifo nativo (Appearance.Normal).");
        Assert.IsTrue(radio.AutoCheck,
            $"{contexto}: '{radio.Name}' conserva AutoCheck.");
        Assert.AreEqual(FlatStyle.Standard, radio.FlatStyle,
            $"{contexto}: '{radio.Name}' conserva el estilo nativo (FlatStyle.Standard).");
        Assert.IsTrue(radio.AutoSize,
            $"{contexto}: '{radio.Name}' conserva su autoajuste.");
    }

    private static void AssertarBotones(
        FormSeleccionReporteMOTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Button generar = escenario.BtnGenerar;
        Assert.AreEqual(TextoGenerar, generar.Text,
            $"{contexto}: Generar conserva su texto.");
        Assert.AreEqual(FlatStyle.Flat, generar.FlatStyle,
            $"{contexto}: Generar conserva el estilo plano.");
        Assert.IsFalse(generar.UseVisualStyleBackColor,
            $"{contexto}: Generar releva su BackColor al tema.");
        Assert.AreEqual(0, generar.FlatAppearance.BorderSize,
            $"{contexto}: Generar no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), generar.ForeColor.ToArgb(),
            $"{contexto}: Generar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), generar.BackColor.ToArgb(),
            $"{contexto}: Generar usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            generar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Generar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            generar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Generar.");

        Button cancelar = escenario.BtnCancelar;
        Assert.AreEqual(TextoCancelar, cancelar.Text,
            $"{contexto}: Cancelar conserva su texto.");
        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{contexto}: Cancelar conserva el estilo plano.");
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

        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            generar.ForeColor, generar.BackColor, 4.5,
            $"{contexto}: texto de Generar");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            cancelar.ForeColor, cancelar.BackColor, 4.5,
            $"{contexto}: texto de Cancelar");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5,
            $"{contexto}: primario en hover");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5,
            $"{contexto}: primario presionado");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HoverBg, 4.5,
            $"{contexto}: neutral en hover");
        FormSeleccionReporteMOTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.SelBg, 4.5,
            $"{contexto}: neutral presionado");

        Assert.AreNotEqual(generar.BackColor.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: primario y neutral no comparten relleno.");
        Assert.AreNotEqual(generar.ForeColor.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{contexto}: primario y neutral se distinguen por el texto.");
        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(generar.Bounds),
            $"{contexto}: Generar queda dentro del área cliente.");
        Assert.IsTrue(escenario.Form.ClientRectangle.Contains(cancelar.Bounds),
            $"{contexto}: Cancelar queda dentro del área cliente.");
    }

    private static void AssertarContenidoYGeometria(
        FormSeleccionReporteMOTemaEscenario escenario,
        string contexto)
    {
        Assert.AreEqual(TextoVentana, escenario.Form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(TextoTitulo, escenario.LblTitulo.Text,
            $"{contexto}: la pregunta no cambia.");
        Assert.AreEqual(TextoCatalogo, escenario.RbCatalogo.Text,
            $"{contexto}: el texto de Catálogo no cambia.");
        Assert.AreEqual(TextoTabulador, escenario.RbTabulador.Text,
            $"{contexto}: el texto de Tabulador no cambia.");
        Assert.AreEqual(TextoDescCatalogo, escenario.LblDescCatalogo.Text,
            $"{contexto}: la descripción de Catálogo no cambia.");
        Assert.AreEqual(TextoDescTabulador, escenario.LblDescTabulador.Text,
            $"{contexto}: la descripción de Tabulador no cambia.");
        Assert.AreEqual(TextoGenerar, escenario.BtnGenerar.Text,
            $"{contexto}: el texto de Generar no cambia.");
        Assert.AreEqual(TextoCancelar, escenario.BtnCancelar.Text,
            $"{contexto}: el texto de Cancelar no cambia.");

        Assert.AreEqual(new Point(16, 16), escenario.LblTitulo.Location,
            $"{contexto}: el tema no mueve la pregunta.");
        Assert.AreEqual(new Size(380, 22), escenario.LblTitulo.Size,
            $"{contexto}: el tema no redimensiona la pregunta.");
        Assert.IsFalse(escenario.LblTitulo.AutoSize,
            $"{contexto}: la pregunta conserva su alto fijo.");
        Assert.AreEqual(10F, escenario.LblTitulo.Font.Size,
            $"{contexto}: la pregunta conserva 10pt.");
        Assert.IsTrue(escenario.LblTitulo.Font.Bold,
            $"{contexto}: la pregunta conserva su negrita.");
        Assert.AreEqual(1, escenario.LblTitulo.TabIndex,
            $"{contexto}: la pregunta conserva su TabIndex.");

        Assert.AreEqual(new Point(16, 48), escenario.GrpOpciones.Location,
            $"{contexto}: el tema no mueve el grupo.");
        Assert.AreEqual(new Size(376, 134), escenario.GrpOpciones.Size,
            $"{contexto}: el tema no redimensiona el grupo.");
        Assert.AreEqual(FlatStyle.Flat, escenario.GrpOpciones.FlatStyle,
            $"{contexto}: el grupo conserva su estilo plano.");
        Assert.AreEqual(0, escenario.GrpOpciones.TabIndex,
            $"{contexto}: el grupo conserva su TabIndex.");
        Assert.IsFalse(escenario.GrpOpciones.TabStop,
            $"{contexto}: el grupo no entra en la tabulación.");

        Assert.AreEqual(new Point(26, 37), escenario.RbCatalogo.Location,
            $"{contexto}: el tema no mueve Catálogo.");
        Assert.AreEqual(new Point(26, 78), escenario.RbTabulador.Location,
            $"{contexto}: el tema no mueve Tabulador.");
        Assert.AreEqual(9F, escenario.RbCatalogo.Font.Size,
            $"{contexto}: Catálogo conserva 9pt.");
        Assert.IsTrue(escenario.RbCatalogo.Font.Bold,
            $"{contexto}: Catálogo conserva su negrita.");
        Assert.AreEqual(9F, escenario.RbTabulador.Font.Size,
            $"{contexto}: Tabulador conserva 9pt.");
        Assert.IsTrue(escenario.RbTabulador.Font.Bold,
            $"{contexto}: Tabulador conserva su negrita.");
        Assert.AreEqual(0, escenario.RbCatalogo.TabIndex,
            $"{contexto}: Catálogo conserva su TabIndex.");
        Assert.AreEqual(0, escenario.RbTabulador.TabIndex,
            $"{contexto}: Tabulador conserva su TabIndex.");
        Assert.IsTrue(escenario.RbCatalogo.TabStop,
            $"{contexto}: Catálogo entra en la tabulación.");
        Assert.IsFalse(escenario.RbTabulador.TabStop,
            $"{contexto}: Tabulador conserva el comportamiento nativo del grupo " +
            "(sólo el primer radio es parada de tabulación).");

        Assert.AreEqual(new Point(16, 48), escenario.PanelOpcion1.Location,
            $"{contexto}: el tema no mueve la tarjeta de Catálogo.");
        Assert.AreEqual(new Size(376, 60), escenario.PanelOpcion1.Size,
            $"{contexto}: el tema no redimensiona la tarjeta de Catálogo.");
        Assert.AreEqual(0, escenario.PanelOpcion1.TabIndex,
            $"{contexto}: la tarjeta de Catálogo conserva su TabIndex.");
        Assert.AreEqual(new Point(16, 118), escenario.PanelOpcion2.Location,
            $"{contexto}: el tema no mueve la tarjeta de Tabulador.");
        Assert.AreEqual(new Size(376, 60), escenario.PanelOpcion2.Size,
            $"{contexto}: el tema no redimensiona la tarjeta de Tabulador.");
        Assert.AreEqual(1, escenario.PanelOpcion2.TabIndex,
            $"{contexto}: la tarjeta de Tabulador conserva su TabIndex.");

        Assert.AreEqual(new Point(28, 30), escenario.LblDescCatalogo.Location,
            $"{contexto}: el tema no mueve la descripción de Catálogo.");
        Assert.AreEqual(new Size(336, 22), escenario.LblDescCatalogo.Size,
            $"{contexto}: el tema no redimensiona la descripción de Catálogo.");
        Assert.IsFalse(escenario.LblDescCatalogo.AutoSize,
            $"{contexto}: la descripción de Catálogo conserva su alto fijo.");
        Assert.AreEqual(8F, escenario.LblDescCatalogo.Font.Size,
            $"{contexto}: la descripción de Catálogo conserva 8pt.");
        Assert.AreEqual(new Point(28, 30), escenario.LblDescTabulador.Location,
            $"{contexto}: el tema no mueve la descripción de Tabulador.");
        Assert.AreEqual(new Size(336, 22), escenario.LblDescTabulador.Size,
            $"{contexto}: el tema no redimensiona la descripción de Tabulador.");
        Assert.IsFalse(escenario.LblDescTabulador.AutoSize,
            $"{contexto}: la descripción de Tabulador conserva su alto fijo.");
        Assert.AreEqual(8F, escenario.LblDescTabulador.Font.Size,
            $"{contexto}: la descripción de Tabulador conserva 8pt.");

        Assert.AreEqual(new Point(208, 196), escenario.BtnGenerar.Location,
            $"{contexto}: el tema no mueve Generar.");
        Assert.AreEqual(new Size(90, 30), escenario.BtnGenerar.Size,
            $"{contexto}: el tema no redimensiona Generar.");
        Assert.AreEqual(2, escenario.BtnGenerar.TabIndex,
            $"{contexto}: Generar conserva su TabIndex.");
        Assert.AreEqual(9F, escenario.BtnGenerar.Font.Size,
            $"{contexto}: Generar conserva 9pt.");
        Assert.IsTrue(escenario.BtnGenerar.Font.Bold,
            $"{contexto}: Generar conserva su negrita.");
        Assert.AreEqual(new Point(306, 196), escenario.BtnCancelar.Location,
            $"{contexto}: el tema no mueve Cancelar.");
        Assert.AreEqual(new Size(80, 30), escenario.BtnCancelar.Size,
            $"{contexto}: el tema no redimensiona Cancelar.");
        Assert.AreEqual(3, escenario.BtnCancelar.TabIndex,
            $"{contexto}: Cancelar conserva su TabIndex.");
        Assert.AreEqual(9F, escenario.BtnCancelar.Font.Size,
            $"{contexto}: Cancelar conserva 9pt.");
        Assert.IsFalse(escenario.BtnCancelar.Font.Bold,
            $"{contexto}: Cancelar conserva su estilo regular.");

        Assert.AreEqual(3, Contar<Label>(escenario.Form),
            $"{contexto}: el tema no agrega ni quita rótulos.");
        Assert.AreEqual(2, Contar<Panel>(escenario.Form),
            $"{contexto}: el tema no agrega ni quita tarjetas.");
        Assert.AreEqual(2, Contar<RadioButton>(escenario.Form),
            $"{contexto}: el tema no agrega ni quita radios.");
        Assert.AreEqual(2, Contar<Button>(escenario.Form),
            $"{contexto}: el tema no agrega ni quita botones.");
        Assert.AreEqual(1, escenario.Form.Controls.OfType<GroupBox>().Count(),
            $"{contexto}: el tema no agrega ni quita grupos.");
        Assert.AreEqual(10, escenario.ContarControles(),
            $"{contexto}: el árbol de controles es el del Designer.");
        CollectionAssert.AreEquivalent(
            NombresEsperados,
            escenario.NombresControles().ToList(),
            $"{contexto}: los nombres de control son los del Designer.");
    }

    private static void AssertarMarcoYContratos(
        FormSeleccionReporteMOTemaEscenario escenario,
        string contexto)
    {
        FormSeleccionReporteMO form = escenario.Form;

        Assert.AreEqual(new Size(408, 242), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedDialog.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: el diálogo conserva su posición relativa al padre.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.AreEqual(9F, form.Font.Size,
            $"{contexto}: la fuente base del diálogo conserva 9pt.");

        Assert.AreSame(escenario.BtnGenerar, form.AcceptButton,
            $"{contexto}: AcceptButton es Generar.");
        Assert.AreSame(escenario.BtnCancelar, form.CancelButton,
            $"{contexto}: CancelButton es Cancelar.");
        Assert.AreEqual(DialogResult.None, form.DialogResult,
            $"{contexto}: el diálogo conserva DialogResult.None.");
        Assert.AreEqual(FormSeleccionReporteMO.TipoReporte.Catalogo, form.Seleccion,
            $"{contexto}: la propiedad pública inicia en Catálogo.");
    }

    private static void AssertarSinVentanasNiModal(
        FormSeleccionReporteMOTemaEscenario escenario,
        List<string> ventanasAntes,
        string contexto)
    {
        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo nunca se muestra.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el diálogo nunca se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
        Assert.IsFalse(
            System.Windows.Forms.Application.OpenForms.Cast<Form>().Contains(escenario.Form),
            $"{contexto}: el diálogo no entra en Application.OpenForms.");

        List<string> ventanasDespues = FormSeleccionReporteMOTemaEscenario.CapturarVentanas();
        List<string> nuevas = ventanasDespues
            .Where(ventana => !ventanasAntes.Contains(ventana, StringComparer.Ordinal))
            .ToList();

        Assert.AreEqual(0, nuevas.Count,
            $"{contexto}: no deben aparecer ventanas nuevas: " +
            $"{string.Join(" | ", nuevas)}");
    }

    private static int Contar<T>(Control padre) where T : Control
    {
        int total = 0;
        foreach (Control hijo in padre.Controls)
        {
            if (hijo is T)
                total++;
            total += Contar<T>(hijo);
        }
        return total;
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        if (!SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset))
            Assert.Fail($"Preset desconocido: {presetId}");

        return preset;
    }
}
