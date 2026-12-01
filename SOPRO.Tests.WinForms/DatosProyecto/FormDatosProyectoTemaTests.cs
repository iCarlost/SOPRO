using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.DatosProyecto;

/// <summary>
/// Issue #231 — tema de <see cref="FormDatosProyecto"/> sobre el diálogo real
/// en ClaroAzul, Grafito claro y ClaroVerde.
///
/// El diálogo se construye SIN <c>Show()</c>/Load (no tiene Load propio): el
/// constructor carga los valores del proyecto y el tema debe ser solo pintura.
/// Se valida que el tema no altere valores, rangos, fechas, estado de pestaña,
/// controles deshabilitados, aviso de duplicación, geometría nativa, proyecto
/// ni filas de la base, y que no dispare eventos globales.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset, el proyecto global de FormatoHelper y
/// elimina la base temporal.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormDatosProyectoTemaTests
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly string[] EtiquetasCampo =
    {
        "lblNombre", "lblDescripcion", "lblUbicacion", "lblConvocante",
        "lblContratista", "lblApoderado", "lblInicio", "lblTermino", "lblPlazo",
        "lblIVA", "lblDecCantidad", "lblDecImporte", "lblDecPorcentaje",
    };

    private static readonly string[] EtiquetasTitulo =
    {
        "lblTituloImpuestos", "lblTituloDecimales",
    };

    private static readonly string[] CajasTexto =
    {
        "txtNombre", "txtDescripcion", "txtUbicacion", "txtConvocante",
        "txtContratista", "txtApoderado",
    };

    private static readonly string[] Fechas = { "dtpInicio", "dtpTermino" };

    private static readonly string[] NumericosObra = { "nudPlazo" };

    private static readonly string[] NumericosCalculo =
    {
        "nudIVA", "nudDecimalesCantidad", "nudDecimalesImporte",
        "nudDecimalesPorcentaje",
    };

    private static readonly string[] Numericos = NumericosObra.Concat(NumericosCalculo).ToArray();

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Datos del Proyecto construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaSinDispararEventosGlobales(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarTemaAplicado(escenario, paleta);
        AssertarGeometriaYMarcoNativo(escenario.Form);
        AssertarValoresDelProyecto(escenario, paleta);

        Assert.AreEqual(0, escenario.ConfiguracionesCambiadasEnConstruccion,
            $"{preset}: construir el diálogo no debe disparar ConfiguracionCambiada.");
        Assert.AreEqual(0, escenario.DecimalesActualizadosEnConstruccion,
            $"{preset}: construir el diálogo no debe disparar DecimalesActualizados.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ControlesEtiquetasYEntradas_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{preset}: el fondo del cuerpo del diálogo es CenterBg.");

        TabPage tabObra = ObtenerTabPage(escenario.Form, "tabObra");
        TabPage tabCalculo = ObtenerTabPage(escenario.Form, "tabCalculo");
        foreach (TabPage pagina in new[] { tabObra, tabCalculo })
        {
            Assert.IsFalse(pagina.UseVisualStyleBackColor,
                $"{preset}: el cuerpo de la pestaña '{pagina.Name}' deja de usar el fondo visual nativo.");
            Assert.AreEqual(paleta.Surface.ToArgb(), pagina.BackColor.ToArgb(),
                $"{preset}: el cuerpo de la pestaña '{pagina.Name}' usa Surface.");
        }

        foreach (string nombre in EtiquetasCampo)
        {
            var etiqueta = (Label)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Ink2.ToArgb(), etiqueta.ForeColor.ToArgb(),
                $"{preset}: el rótulo '{nombre}' usa Ink2.");
            AssertarContraste(etiqueta.ForeColor, paleta.Surface, 4.5,
                $"{preset}: rótulo '{nombre}' sobre la pestaña");
        }

        foreach (string nombre in EtiquetasTitulo)
        {
            var titulo = (Label)escenario.Buscar(nombre);
            Assert.IsTrue(
                titulo.ForeColor.ToArgb() == paleta.Ink.ToArgb()
                || titulo.ForeColor.ToArgb() == paleta.Ink2.ToArgb(),
                $"{preset}: el título de sección '{nombre}' usa un token de texto del tema.");
            AssertarContraste(titulo.ForeColor, paleta.Surface, 4.5,
                $"{preset}: título de sección '{nombre}' sobre la pestaña");
        }

        foreach (string nombre in CajasTexto)
        {
            var caja = (TextBox)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), caja.BackColor.ToArgb(),
                $"{preset}: el campo '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), caja.ForeColor.ToArgb(),
                $"{preset}: el texto del campo '{nombre}' usa Ink.");
            AssertarContraste(caja.ForeColor, caja.BackColor, 4.5,
                $"{preset}: texto de '{nombre}'");
        }

        foreach (string nombre in Fechas)
        {
            // El calendario y el campo de fecha quedan NATIVOS (#231): el tema
            // no fuerza colores del palette en el DateTimePicker.
            var fecha = (DateTimePicker)escenario.Buscar(nombre);
            Assert.AreEqual(SystemColors.Window.ToArgb(), fecha.BackColor.ToArgb(),
                $"{preset}: el selector de fecha '{nombre}' conserva el fondo nativo.");
            Assert.AreEqual(SystemColors.WindowText.ToArgb(), fecha.ForeColor.ToArgb(),
                $"{preset}: el selector de fecha '{nombre}' conserva el texto nativo.");
            Assert.AreEqual(DateTimePickerFormat.Short, fecha.Format,
                $"{preset}: el selector de fecha '{nombre}' conserva su formato corto.");
        }

        foreach (string nombre in Numericos)
        {
            var numerico = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), numerico.BackColor.ToArgb(),
                $"{preset}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), numerico.ForeColor.ToArgb(),
                $"{preset}: el texto del editor '{nombre}' usa Ink.");
            AssertarContraste(numerico.ForeColor, numerico.BackColor, 4.5,
                $"{preset}: texto de '{nombre}'");
            Assert.IsTrue(numerico.Controls.Count > 0,
                $"{preset}: '{nombre}' debe exponer su superficie interna de edición.");
            Assert.AreEqual(paleta.Surface.ToArgb(), numerico.Controls[0].BackColor.ToArgb(),
                $"{preset}: la superficie interna de edición de '{nombre}' usa Surface.");
        }

        AssertarBotonPrimario(escenario, paleta);
        AssertarBotonNeutral(escenario, paleta);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ModoDuplicacion_ConservaValoresHeredadosControlesDeshabilitadosYAviso(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset, modoDuplicacion: true);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarTemaAplicado(escenario, paleta);
        AssertarValoresDelProyecto(escenario, paleta);

        foreach (string nombre in NumericosCalculo)
        {
            var numerico = (NumericUpDown)escenario.Buscar(nombre);
            Assert.IsFalse(numerico.Enabled,
                $"{preset}: en captura aislada '{nombre}' debe seguir deshabilitado.");
        }

        foreach (string nombre in CajasTexto.Concat(Fechas).Concat(NumericosObra))
        {
            Control control = escenario.Buscar(nombre);
            Assert.IsTrue(control.Enabled,
                $"{preset}: la metadata editable '{nombre}' debe seguir habilitada.");
        }

        Label aviso = BuscarAvisoDuplicacion(escenario.Form);
        StringAssert.Contains(aviso.Text, "Duplicación",
            $"{preset}: el aviso de duplicación conserva su texto.");
        StringAssert.Contains(aviso.Text, "IVA y decimales se heredan",
            $"{preset}: el aviso explica que IVA y decimales se heredan.");
        StringAssert.Contains(aviso.Text, "Puedes ajustarlos en la copia",
            $"{preset}: el aviso indica cómo ajustarlos después.");
        Assert.AreEqual(new Point(20, 330), aviso.Location,
            $"{preset}: el tema no mueve el aviso de duplicación.");
        Assert.AreSame(ObtenerTabPage(escenario.Form, "tabCalculo"), aviso.Parent,
            $"{preset}: el aviso de duplicación sigue en la pestaña Cálculo.");
        AssertarContraste(aviso.ForeColor, paleta.Surface, 4.5,
            $"{preset}: aviso de duplicación legible sobre la pestaña");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ConstructorNuevo_TambienQuedaTematizadoYConLosValoresDelDisenador(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(
            preset, proyectoNuevo: true);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertarTemaAplicado(escenario, paleta);
        AssertarGeometriaYMarcoNativo(escenario.Form);

        Assert.AreEqual(string.Empty, ((TextBox)escenario.Buscar("txtNombre")).Text,
            $"{preset}: un proyecto nuevo no carga datos del proyecto temporal.");
        Assert.AreEqual(0m, ((NumericUpDown)escenario.Buscar("nudPlazo")).Value,
            $"{preset}: el plazo inicial del Designer se conserva.");
        Assert.AreEqual(16m, ((NumericUpDown)escenario.Buscar("nudIVA")).Value,
            $"{preset}: el IVA inicial del Designer se conserva.");
        Assert.AreEqual(2m, ((NumericUpDown)escenario.Buscar("nudDecimalesCantidad")).Value,
            $"{preset}: los decimales iniciales del Designer se conservan.");
        Assert.AreEqual(2m, ((NumericUpDown)escenario.Buscar("nudDecimalesImporte")).Value,
            $"{preset}: los decimales iniciales del Designer se conservan.");
        Assert.AreEqual(4m, ((NumericUpDown)escenario.Buscar("nudDecimalesPorcentaje")).Value,
            $"{preset}: los decimales iniciales del Designer se conservan.");
        Assert.AreEqual(0, escenario.ProyectoDelFormulario.Id,
            $"{preset}: el formulario mantiene su propio proyecto nuevo.");
        Assert.AreEqual(0, escenario.ConfiguracionesCambiadasEnConstruccion);
        Assert.AreEqual(0, escenario.DecimalesActualizadosEnConstruccion);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset);

        escenario.AplicarTema();
        Dictionary<string, string> primera = CapturarContratoVisual(escenario.Form);

        escenario.AplicarTema();
        Dictionary<string, string> segunda = CapturarContratoVisual(escenario.Form);

        AssertarDiccionariosIguales(primera, segunda,
            $"{preset}: reaplicar el tema debe ser idempotente");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReaplicarTema_NoCambiaValoresRangosEstadoProyectoNiBase(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset);

        List<string> antes = CapturarEstado(escenario);
        escenario.AplicarTema();
        escenario.AplicarTema();
        List<string> despues = CapturarEstado(escenario);

        CollectionAssert.AreEqual(antes, despues,
            $"{preset}: el tema no debe alterar valores, rangos, fechas, estados, geometría, " +
            "orden de tabulación, proyecto ni filas de la base.");

        Assert.AreEqual(escenario.Proyecto.PorcentajeIVA, escenario.LeerProyectoEnBase().PorcentajeIVA,
            $"{preset}: la base temporal conserva el IVA original.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoDisparaEventosGlobales(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset);

        (int configuraciones, int decimales) = ContarEventosGlobales(() =>
        {
            escenario.AplicarTema();
            escenario.AplicarTema();
        });

        Assert.AreEqual(0, configuraciones,
            $"{preset}: el tema no dispara ConfiguracionCambiada.");
        Assert.AreEqual(0, decimales,
            $"{preset}: el tema no dispara DecimalesActualizados.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{preset}: reaplicar el tema no cierra ni libera el formulario.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void TokensDelTemaUsadosPorElDialogo_SonLegiblesEnLosTresPresets(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // Pares exactos que consume el diálogo. Se validan aquí además de los
        // formularios vivos para que la garantía de contraste no dependa del
        // orden de las pruebas ni de la paleta activa del equipo.
        AssertarContraste(paleta.Ink2, paleta.Surface, 4.5, $"{preset}: rótulos sobre pestaña");
        AssertarContraste(paleta.Ink, paleta.Surface, 4.5, $"{preset}: texto de captura sobre pestaña");
        AssertarContraste(paleta.Muted, paleta.Surface, 4.5, $"{preset}: texto discreto sobre pestaña");
        AssertarContraste(paleta.OnBrand, paleta.RibbonActive, 4.5, $"{preset}: Guardar en reposo");
        AssertarContraste(paleta.OnBrand, paleta.BrandHover, 4.5, $"{preset}: Guardar en hover");
        AssertarContraste(paleta.OnBrand, paleta.RibbonDown, 4.5, $"{preset}: Guardar presionado");
        AssertarContraste(paleta.Muted, paleta.Surface, 4.5, $"{preset}: Cancelar neutral");
    }

    [TestMethod]
    public void Escenario_RestauraElProyectoGlobalYLaPaletaPrevios()
    {
        Proyecto? proyectoPrevio = LeerProyectoGlobalFormato();
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        using (var escenario = new FormDatosProyectoTemaEscenario(SoproTemaPreset.Grafito))
        {
            escenario.AplicarTema();
        }

        Assert.AreSame(proyectoPrevio, LeerProyectoGlobalFormato(),
            "El escenario debe restaurar EXACTAMENTE el proyecto global de FormatoHelper.");
        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario debe restaurar la paleta previa del proceso.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void AssertarTemaAplicado(
        FormDatosProyectoTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        FormDatosProyecto form = escenario.Form;
        string preset = paleta.Id;

        Assert.AreEqual(paleta.CenterBg.ToArgb(), form.BackColor.ToArgb(),
            $"{preset}: el fondo del cuerpo del diálogo es CenterBg.");

        Assert.IsFalse(
            EnumerarControles(form).OfType<ChromeFlotanteHost>().Any(),
            $"{preset}: el diálogo no debe agregar hosts de chrome flotante.");
        Assert.IsNull(form.Controls.Find("panelTop", searchAllChildren: true).FirstOrDefault(),
            $"{preset}: el diálogo no debe agregar un panel de encabezado.");

        var tabControl = (TabControl)escenario.Buscar("tabControl");
        Assert.AreEqual(TabDrawMode.Normal, tabControl.DrawMode,
            $"{preset}: la banda de pestañas sigue siendo nativa (sin owner-draw).");
        Assert.AreEqual(2, tabControl.TabPages.Count,
            $"{preset}: el tema no agrega ni quita pestañas.");
        Assert.AreEqual("📋 Obra", tabControl.TabPages[0].Text,
            $"{preset}: el texto de la pestaña Obra no cambia.");
        Assert.AreEqual("⚙ Cálculo", tabControl.TabPages[1].Text,
            $"{preset}: el texto de la pestaña Cálculo no cambia.");
    }

    private static void AssertarGeometriaYMarcoNativo(FormDatosProyecto form)
    {
        Assert.AreEqual(FormBorderStyle.FixedDialog, form.FormBorderStyle,
            "El marco del diálogo sigue siendo FixedDialog.");
        Assert.IsFalse(form.MaximizeBox, "El diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, "El diálogo no se minimiza.");
        Assert.AreEqual(AutoScaleMode.Font, form.AutoScaleMode,
            "El diálogo conserva su escalado por fuente.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            "El diálogo conserva su posición relativa al padre.");
        Assert.AreEqual("Datos del Proyecto", form.Text,
            "El título del diálogo no cambia.");

        Assert.AreEqual(new Size(734, 561), form.ClientSize,
            "El tema no cambia el tamaño cliente del diálogo.");

        var tabControl = (TabControl)form.Controls.Find("tabControl", true).Single();
        Assert.AreEqual(new Point(10, 10), tabControl.Location,
            "El tema no mueve la banda de pestañas.");
        Assert.AreEqual(new Size(715, 490), tabControl.Size,
            "El tema no redimensiona la banda de pestañas.");

        foreach (TabPage pagina in tabControl.TabPages)
        {
            Assert.AreEqual(new Point(4, 28), pagina.Location,
                $"El tema no mueve el cuerpo de la pestaña '{pagina.Name}'.");
            Assert.AreEqual(new Size(707, 458), pagina.Size,
                $"El tema no redimensiona el cuerpo de la pestaña '{pagina.Name}'.");
        }

        var guardar = (Button)form.Controls.Find("btnGuardar", true).Single();
        Assert.AreEqual(new Point(520, 515), guardar.Location,
            "El tema no mueve el botón Guardar.");
        Assert.AreEqual(new Size(100, 35), guardar.Size,
            "El tema no redimensiona el botón Guardar.");

        var cancelar = (Button)form.Controls.Find("btnCancelar", true).Single();
        Assert.AreEqual(new Point(630, 515), cancelar.Location,
            "El tema no mueve el botón Cancelar.");
        Assert.AreEqual(new Size(90, 35), cancelar.Size,
            "El tema no redimensiona el botón Cancelar.");
    }

    private static void AssertarValoresDelProyecto(
        FormDatosProyectoTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        string preset = paleta.Id;
        Proyecto proyecto = escenario.Proyecto;
        FormDatosProyecto form = escenario.Form;

        Assert.AreEqual(proyecto.Nombre, ((TextBox)escenario.Buscar("txtNombre")).Text,
            $"{preset}: el nombre del proyecto se carga sin cambios.");
        Assert.AreEqual(proyecto.Descripcion, ((TextBox)escenario.Buscar("txtDescripcion")).Text,
            $"{preset}: la descripción se carga sin cambios.");
        Assert.AreEqual(proyecto.Ubicacion, ((TextBox)escenario.Buscar("txtUbicacion")).Text,
            $"{preset}: la ubicación se carga sin cambios.");
        Assert.AreEqual(proyecto.Convocante, ((TextBox)escenario.Buscar("txtConvocante")).Text,
            $"{preset}: el convocante se carga sin cambios.");
        Assert.AreEqual(proyecto.Contratista, ((TextBox)escenario.Buscar("txtContratista")).Text,
            $"{preset}: el contratista se carga sin cambios.");
        Assert.AreEqual(proyecto.ApoderadoLegal, ((TextBox)escenario.Buscar("txtApoderado")).Text,
            $"{preset}: el apoderado legal se carga sin cambios.");

        Assert.AreEqual(proyecto.FechaInicio, ((DateTimePicker)escenario.Buscar("dtpInicio")).Value,
            $"{preset}: la fecha de inicio se carga sin cambios.");
        Assert.AreEqual(proyecto.FechaTermino, ((DateTimePicker)escenario.Buscar("dtpTermino")).Value,
            $"{preset}: la fecha de término se carga sin cambios.");
        Assert.AreEqual(proyecto.PlazoEjecucion, (int)((NumericUpDown)escenario.Buscar("nudPlazo")).Value,
            $"{preset}: el plazo se carga sin cambios.");

        Assert.AreEqual(proyecto.PorcentajeIVA, ((NumericUpDown)escenario.Buscar("nudIVA")).Value,
            $"{preset}: el IVA se carga sin cambios.");
        Assert.AreEqual(proyecto.DecimalesCantidad,
            (int)((NumericUpDown)escenario.Buscar("nudDecimalesCantidad")).Value,
            $"{preset}: los decimales de cantidad se cargan sin cambios.");
        Assert.AreEqual(proyecto.DecimalesImporte,
            (int)((NumericUpDown)escenario.Buscar("nudDecimalesImporte")).Value,
            $"{preset}: los decimales de importe se cargan sin cambios.");
        Assert.AreEqual(proyecto.DecimalesPorcentaje,
            (int)((NumericUpDown)escenario.Buscar("nudDecimalesPorcentaje")).Value,
            $"{preset}: los decimales de porcentaje se cargan sin cambios.");

        AssertarRangos(escenario, preset);

        // El estado de pestaña no lo posee el tema: se fuerza uno no inicial y
        // se reaplica el tema para demostrar que no lo devuelve a la primera.
        var tabControl = (TabControl)escenario.Buscar("tabControl");
        tabControl.SelectedIndex = 1;
        escenario.AplicarTema();
        Assert.AreEqual(1, tabControl.SelectedIndex,
            $"{preset}: reaplicar el tema no cambia la pestaña seleccionada.");
        Assert.AreSame(ObtenerTabPage(form, "tabCalculo"), tabControl.SelectedTab,
            $"{preset}: la pestaña Cálculo sigue seleccionada.");
    }

    private static void AssertarRangos(FormDatosProyectoTemaEscenario escenario, string preset)
    {
        var plazo = (NumericUpDown)escenario.Buscar("nudPlazo");
        Assert.AreEqual(0m, plazo.Minimum, $"{preset}: el mínimo del plazo no cambia.");
        Assert.AreEqual(9999m, plazo.Maximum, $"{preset}: el máximo del plazo no cambia.");
        Assert.AreEqual(0, plazo.DecimalPlaces, $"{preset}: el plazo sigue sin decimales.");

        var iva = (NumericUpDown)escenario.Buscar("nudIVA");
        Assert.AreEqual(0m, iva.Minimum, $"{preset}: el mínimo del IVA no cambia.");
        Assert.AreEqual(100m, iva.Maximum, $"{preset}: el máximo del IVA no cambia.");
        Assert.AreEqual(2, iva.DecimalPlaces, $"{preset}: el IVA sigue con dos decimales.");

        foreach (string nombre in new[]
                 {
                     "nudDecimalesCantidad", "nudDecimalesImporte", "nudDecimalesPorcentaje",
                 })
        {
            var numerico = (NumericUpDown)escenario.Buscar(nombre);
            Assert.AreEqual(0m, numerico.Minimum, $"{preset}: el mínimo de '{nombre}' no cambia.");
            Assert.AreEqual(6m, numerico.Maximum, $"{preset}: el máximo de '{nombre}' no cambia.");
            Assert.AreEqual(0, numerico.DecimalPlaces,
                $"{preset}: el editor '{nombre}' sigue sin decimales.");
        }
    }

    private static void AssertarBotonPrimario(
        FormDatosProyectoTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        string preset = paleta.Id;
        var guardar = (Button)escenario.Buscar("btnGuardar");

        Assert.AreEqual(FlatStyle.Flat, guardar.FlatStyle,
            $"{preset}: Guardar conserva el estilo plano del tema.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), guardar.ForeColor.ToArgb(),
            $"{preset}: Guardar es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), guardar.BackColor.ToArgb(),
            $"{preset}: Guardar usa el relleno de marca.");
        Assert.AreEqual(0, guardar.FlatAppearance.BorderSize,
            $"{preset}: Guardar no lleva hairline.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(), guardar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{preset}: hover de Guardar.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(), guardar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{preset}: presionado de Guardar.");
        AssertarContraste(guardar.ForeColor, guardar.BackColor, 4.5,
            $"{preset}: texto de Guardar");
    }

    private static void AssertarBotonNeutral(
        FormDatosProyectoTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        string preset = paleta.Id;
        var cancelar = (Button)escenario.Buscar("btnCancelar");

        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{preset}: Cancelar conserva el estilo plano del tema.");
        Assert.AreEqual(paleta.Muted.ToArgb(), cancelar.ForeColor.ToArgb(),
            $"{preset}: Cancelar es la salida neutral apagada (Muted).");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{preset}: Cancelar usa la superficie clara del diálogo.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{preset}: Cancelar conserva su hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{preset}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(), cancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{preset}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), cancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{preset}: presionado de Cancelar.");
        AssertarContraste(cancelar.ForeColor, cancelar.BackColor, 4.5,
            $"{preset}: texto de Cancelar");
    }

    private static Label BuscarAvisoDuplicacion(FormDatosProyecto form)
    {
        TabPage tabCalculo = ObtenerTabPage(form, "tabCalculo");
        return tabCalculo.Controls
                   .OfType<Label>()
                   .SingleOrDefault(label => label.Text.StartsWith("ℹ Duplicación", StringComparison.Ordinal))
               ?? throw new InvalidOperationException(
                   "No se encontró el aviso de duplicación en la pestaña Cálculo.");
    }

    private static TabPage ObtenerTabPage(FormDatosProyecto form, string nombre)
        => ((TabControl)form.Controls.Find("tabControl", true).Single())
            .TabPages
            .Cast<TabPage>()
            .Single(pagina => pagina.Name == nombre);

    private static IEnumerable<Control> EnumerarControles(Control raiz)
    {
        foreach (Control hijo in raiz.Controls)
        {
            yield return hijo;
            foreach (Control nieto in EnumerarControles(hijo))
                yield return nieto;
        }
    }

    private static List<string> CapturarEstado(FormDatosProyectoTemaEscenario escenario)
    {
        var lineas = new List<string>
        {
            $"form.client={escenario.Form.ClientSize.Width}x{escenario.Form.ClientSize.Height}",
            $"form.text={Texto(escenario.Form.Text)}",
            $"form.border={escenario.Form.FormBorderStyle}",
            $"form.max={escenario.Form.MaximizeBox}:min={escenario.Form.MinimizeBox}",
            $"formato={FormatoHelper.DecimalesCantidad}|" +
            $"{FormatoHelper.DecimalesImporte}|{FormatoHelper.DecimalesPorcentaje}",
            $"proyecto.form={ProyectoTexto(escenario.ProyectoDelFormulario)}",
            $"proyecto.base={ProyectoTexto(escenario.LeerProyectoEnBase())}",
        };

        CapturarControl(escenario.Form, "form", lineas);
        return lineas.OrderBy(linea => linea, StringComparer.Ordinal).ToList();
    }

    private static void CapturarControl(Control control, string ruta, List<string> lineas)
    {
        var partes = new List<string>
        {
            $"ctrl:{ruta}:type={control.GetType().FullName}",
            $"bounds={BoundsTexto(control.Bounds)}",
            $"tab={control.TabIndex}",
            $"dock={control.Dock}",
            $"visible={control.Visible}",
            $"enabled={control.Enabled}",
            $"text={Texto(control.Text)}",
        };

        if (control is TabPage pagina)
            partes.Add($"usevisual={pagina.UseVisualStyleBackColor}");
        if (control is NumericUpDown numerico)
        {
            partes.Add($"value={numerico.Value.ToString(CultureInfo.InvariantCulture)}");
            partes.Add($"min={numerico.Minimum.ToString(CultureInfo.InvariantCulture)}");
            partes.Add($"max={numerico.Maximum.ToString(CultureInfo.InvariantCulture)}");
            partes.Add($"decimales={numerico.DecimalPlaces}");
            partes.Add($"incremento={numerico.Increment.ToString(CultureInfo.InvariantCulture)}");
        }
        else if (control is DateTimePicker fecha)
        {
            partes.Add($"value={fecha.Value.ToString("O", CultureInfo.InvariantCulture)}");
            partes.Add($"format={fecha.Format}");
        }
        else if (control is TextBox caja)
        {
            partes.Add($"multiline={caja.Multiline}");
        }
        else if (control is Button boton)
        {
            partes.Add($"dialog={boton.DialogResult}");
            partes.Add($"flat={boton.FlatStyle}");
            partes.Add($"usovisual={boton.UseVisualStyleBackColor}");
        }

        lineas.Add(string.Join(":", partes));

        foreach (Control hijo in control.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{control.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            CapturarControl(hijo, $"{ruta}/{nombre}", lineas);
        }
    }

    private static Dictionary<string, string> CapturarContratoVisual(FormDatosProyecto form)
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(form, "form", valores);
        CapturarVisuales(form, "root", valores);
        return new Dictionary<string, string>(valores, StringComparer.Ordinal);
    }

    private static void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";
            CapturarVisual(hijo, rutaHija, valores);
            CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarVisual(
        Control control,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[$"{clave}.back"] = control.BackColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.fore"] = control.ForeColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.font"] = FontTexto(control.Font);
        valores[$"{clave}.flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{boton.FlatAppearance.BorderColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseOverBackColor.ToArgb()}|" +
              $"{boton.FlatAppearance.MouseDownBackColor.ToArgb()}|" +
              $"{boton.UseVisualStyleBackColor}"
            : string.Empty;
        valores[$"{clave}.usovisual"] = control is TabPage pagina
            ? pagina.UseVisualStyleBackColor.ToString()
            : string.Empty;
    }

    private static void AssertarDiccionariosIguales(
        IReadOnlyDictionary<string, string> antes,
        IReadOnlyDictionary<string, string> despues,
        string contexto)
    {
        CollectionAssert.AreEquivalent(antes.Keys.ToList(), despues.Keys.ToList(),
            $"{contexto}: mismas claves visuales.");
        foreach (var par in antes)
        {
            Assert.AreEqual(par.Value, despues[par.Key],
                $"{contexto}: '{par.Key}' cambió.");
        }
    }

    private static (int Configuraciones, int Decimales) ContarEventosGlobales(Action accion)
    {
        int configuraciones = 0;
        int decimales = 0;

        EventHandler onConfiguracion = (_, _) => configuraciones++;
        EventHandler onDecimales = (_, _) => decimales++;

        using (AislamientoEventosGlobales.Aislar())
        {
            FormatoHelper.ConfiguracionCambiada += onConfiguracion;
            FormDatosProyecto.DecimalesActualizados += onDecimales;
            try
            {
                accion();
            }
            finally
            {
                FormatoHelper.ConfiguracionCambiada -= onConfiguracion;
                FormDatosProyecto.DecimalesActualizados -= onDecimales;
            }
        }

        return (configuraciones, decimales);
    }

    private static string ProyectoTexto(Proyecto proyecto)
        => string.Join("|",
            proyecto.Id,
            Texto(proyecto.Nombre),
            Texto(proyecto.Descripcion),
            Texto(proyecto.Ubicacion),
            Texto(proyecto.Convocante),
            Texto(proyecto.Contratista),
            Texto(proyecto.ApoderadoLegal),
            proyecto.FechaInicio.ToString("O", CultureInfo.InvariantCulture),
            proyecto.FechaTermino.ToString("O", CultureInfo.InvariantCulture),
            proyecto.PlazoEjecucion,
            proyecto.PorcentajeIndirectosCentral.ToString(CultureInfo.InvariantCulture),
            proyecto.PorcentajeIndirectosCampo.ToString(CultureInfo.InvariantCulture),
            proyecto.PorcentajeFinanciamiento.ToString(CultureInfo.InvariantCulture),
            proyecto.PorcentajeUtilidad.ToString(CultureInfo.InvariantCulture),
            proyecto.PorcentajeCargosAdicionales.ToString(CultureInfo.InvariantCulture),
            proyecto.ModoCalculoPorcentajes,
            proyecto.PorcentajeIVA.ToString(CultureInfo.InvariantCulture),
            proyecto.DecimalesCantidad,
            proyecto.DecimalesImporte,
            proyecto.DecimalesPorcentaje,
            proyecto.FechaCreacion.ToString("O", CultureInfo.InvariantCulture),
            proyecto.FechaModificacion.ToString("O", CultureInfo.InvariantCulture));

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);

    private static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    private static string FontTexto(Font? font)
        => font is null
            ? string.Empty
            : $"{font.Name}|{font.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{font.Style}|{font.Unit}";

    private static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(contraste >= minimo,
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
}
