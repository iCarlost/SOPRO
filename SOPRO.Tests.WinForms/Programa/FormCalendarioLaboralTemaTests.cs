using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Programacion;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Issue #235 — tema de <see cref="FormCalendarioLaboral"/> sobre el diálogo
/// real en ClaroAzul, Grafito claro y ClaroVerde.
///
/// El diálogo se construye con proyecto SQLite temporal real y se ejecuta su
/// <c>Load</c> REAL (sin <c>Show</c>/<c>ShowDialog</c>): así los controles y la
/// rejilla quedan poblados con el calendario y las excepciones existentes. El
/// tema debe ser SOLO pintura: no altera horas, controles, datos vinculados,
/// selección/filas, cuerpo/zebra de la rejilla, geometría redimensionable ni
/// la base; no guarda, no carga y no dispara eventos.
///
/// Los handlers reales de Guardar/Cancelar se invocan sin pasar por
/// <c>ShowDialog</c>; sólo se usan datos válidos para no entrar en el
/// <c>MessageBox</c> de error.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura la paleta previa.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormCalendarioLaboralTemaTests
{
    private static readonly string[] Rotulos =
    {
        "lblNombre", "lblHoraInicio", "lblHoraFin", "lblExcepciones",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema del Calendario laboral construyen controles WinForms y deben correr en STA.");
    }

    // ═════════════════════════ Load real ═════════════════════════

    [TestMethod]
    public void LoadReal_MuestraElCalendarioYLasExcepcionesExistentes()
    {
        using var escenario = new CalendarioLaboralTemaEscenario(SoproTemaPreset.ClaroAzul);

        Assert.AreEqual(CalendarioLaboralTemaEscenario.NombreCalendarioBase, escenario.TxtNombre.Text,
            "El Load real publica el nombre del calendario sembrado.");
        Assert.AreEqual(new TimeSpan(8, 0, 0), escenario.DtpHoraInicio.Value.TimeOfDay,
            "El Load real publica la hora de inicio.");
        Assert.AreEqual(new TimeSpan(17, 30, 0), escenario.DtpHoraFin.Value.TimeOfDay,
            "El Load real publica la hora de fin.");

        IReadOnlyList<CheckBox> dias = escenario.CasillasDias;
        Assert.IsTrue(dias[0].Checked, "Lunes laborable.");
        Assert.IsTrue(dias[1].Checked, "Martes laborable.");
        Assert.IsFalse(dias[2].Checked, "Miércoles no laborable.");
        Assert.IsFalse(dias[3].Checked, "Jueves no laborable.");
        Assert.IsTrue(dias[4].Checked, "Viernes laborable.");
        Assert.IsFalse(dias[5].Checked, "Sábado no laborable.");
        Assert.IsFalse(dias[6].Checked, "Domingo no laborable.");

        BindingList<CalendarExceptionEditDto> excepciones = escenario.LeerExcepciones();
        Assert.AreEqual(2, excepciones.Count, "El Load real recupera las dos excepciones sembradas.");
        Assert.AreEqual(CalendarioLaboralTemaEscenario.FechaSegundaExcepcion, excepciones[0].Fecha,
            "Las excepciones se ordenan por fecha ascendente.");
        Assert.AreEqual(TipoExcepcionCalendario.Suspension, excepciones[0].Tipo);
        Assert.AreEqual(CalendarioLaboralTemaEscenario.NombreSegundaExcepcion, excepciones[0].Descripcion);
        Assert.AreEqual(CalendarioLaboralTemaEscenario.FechaPrimeraExcepcion, excepciones[1].Fecha);
        Assert.AreEqual(TipoExcepcionCalendario.Inhabil, excepciones[1].Tipo);

        Assert.AreEqual(2, escenario.Grid.Rows.Count, "La rejilla muestra las dos excepciones.");
        Assert.IsTrue(ReferenceEquals(escenario.Grid.DataSource, excepciones),
            "La rejilla queda vinculada a la lista real del formulario.");
        Assert.IsFalse(escenario.Form.CalendarioActualizado,
            "Cargar no marca el calendario como actualizado.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            "Cargar no cambia el resultado del diálogo.");

        var combo = (DataGridViewComboBoxColumn?)escenario.Grid.Columns["colTipoExcepcion"]
            ?? throw new AssertFailedException("No se encontró la columna colTipoExcepcion.");
        var valoresCombo = (System.Collections.IEnumerable)(combo.DataSource
            ?? throw new AssertFailedException("El combo de tipo no tiene datasource."));
        CollectionAssert.AreEqual(
            Enum.GetValues(typeof(TipoExcepcionCalendario)).Cast<object>().ToList(),
            valoresCombo.Cast<object>().ToList(),
            "El combo de tipo ofrece exactamente el enum de excepciones.");
    }

    // ═════════════════════════ Chrome y rejilla ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYRejilla_ConCadaPreset_UsanTokensDeLaPaletaYContraste(string presetId)
    {
        Assert.IsTrue(CalendarioLaboralTemaEscenario.TemaDisponible,
            "FormCalendarioLaboral debe exponer AplicarTema() (costura de tema del producto); " +
            "sin ella el tema no puede validarse y el test falla en vez de omitirse.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CalendarioLaboralTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        string arbolAntes = escenario.CapturarArbolControles();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(arbolAntes, escenario.CapturarArbolControles(),
            $"{presetId}: el tema no agrega/quita controles ni hosts, ni cambia la estructura.");

        Form form = escenario.Form;
        Assert.AreEqual(paleta.CenterBg.ToArgb(), form.BackColor.ToArgb(),
            $"{presetId}: el fondo del cuerpo del diálogo es CenterBg.");

        var grupoDias = (GroupBox)escenario.Buscar("grpDias");
        Assert.IsTrue(
            grupoDias.BackColor.ToArgb() == paleta.Surface.ToArgb()
            || grupoDias.BackColor.ToArgb() == paleta.CenterBg.ToArgb(),
            $"{presetId}: la tarjeta de días laborables usa Surface (o hereda el aire CenterBg).");
        Assert.IsTrue(
            grupoDias.ForeColor.ToArgb() == paleta.Ink.ToArgb()
            || grupoDias.ForeColor.ToArgb() == paleta.Ink2.ToArgb(),
            $"{presetId}: los rótulos heredados de la tarjeta usan tinta del tema.");

        TextBox nombre = escenario.TxtNombre;
        Assert.AreEqual(paleta.Surface.ToArgb(), nombre.BackColor.ToArgb(),
            $"{presetId}: el campo Nombre usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), nombre.ForeColor.ToArgb(),
            $"{presetId}: el texto del campo Nombre usa Ink.");
        AssertarContraste(nombre.ForeColor, nombre.BackColor, 4.5, $"{presetId}: texto de Nombre");

        foreach (string rotulo in Rotulos)
        {
            var etiqueta = (Label)escenario.Buscar(rotulo);
            Assert.IsTrue(
                etiqueta.ForeColor.ToArgb() == paleta.Ink.ToArgb()
                || etiqueta.ForeColor.ToArgb() == paleta.Ink2.ToArgb()
                || etiqueta.ForeColor.ToArgb() == paleta.Muted.ToArgb(),
                $"{presetId}: el rótulo '{rotulo}' usa un token de texto del tema.");
            AssertarContraste(etiqueta.ForeColor, FondoEfectivo(etiqueta), 4.5,
                $"{presetId}: rótulo '{rotulo}'");
        }

        foreach (CheckBox casilla in escenario.CasillasDias)
        {
            AssertarContraste(casilla.ForeColor, FondoEfectivo(casilla), 4.5,
                $"{presetId}: casilla '{casilla.Name}'");
        }

        foreach (DateTimePicker hora in new[] { escenario.DtpHoraInicio, escenario.DtpHoraFin })
        {
            AssertarContraste(hora.ForeColor, FondoEfectivo(hora), 4.5,
                $"{presetId}: selector '{hora.Name}'");
        }

        AssertarBotonPrimario(escenario, paleta);
        AssertarBotonNeutral(escenario, paleta);

        foreach (Button secundario in new[]
                 {
                     (Button)escenario.Buscar("btnAgregarExcepcion"),
                     (Button)escenario.Buscar("btnEliminarExcepcion"),
                 })
        {
            AssertarBotonSecundario(secundario, paleta, presetId);
        }

        AssertarChromeGrid(escenario, paleta, presetId);
        AssertarContrasteDeTokens(paleta, presetId);
    }

    private static void AssertarChromeGrid(
        CalendarioLaboralTemaEscenario escenario,
        SoproTemaPaleta paleta,
        string presetId)
    {
        DataGridView grid = escenario.Grid;

        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{presetId}: el fondo del cuerpo de la rejilla es Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{presetId}: las líneas de la rejilla usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{presetId}: los encabezados se pintan con el estilo del tema.");

        DataGridViewCellStyle encabezados = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.BackColor.ToArgb(),
            $"{presetId}: el encabezado de columna usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.ForeColor.ToArgb(),
            $"{presetId}: el encabezado de columna usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.SelectionBackColor.ToArgb(),
            $"{presetId}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.SelectionForeColor.ToArgb(),
            $"{presetId}: el encabezado seleccionado conserva Ink.");
        Assert.AreEqual(FirmaFuente(SoproTheme.Fonts.GridHeader), FirmaFuente(encabezados.Font),
            $"{presetId}: el encabezado usa la tipografía del tema.");
        AssertarContraste(encabezados.ForeColor, encabezados.BackColor, 4.5,
            $"{presetId}: encabezado de columna");

        DataGridViewCellStyle encabezadosFila = grid.RowHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezadosFila.BackColor.ToArgb(),
            $"{presetId}: la banda de encabezados de fila usa HeaderBg.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), encabezadosFila.ForeColor.ToArgb(),
            $"{presetId}: la banda de encabezados de fila usa Ink2.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), encabezadosFila.SelectionBackColor.ToArgb(),
            $"{presetId}: la selección de fila usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), encabezadosFila.SelectionForeColor.ToArgb(),
            $"{presetId}: la selección de fila usa OnSelection.");
        AssertarContraste(encabezadosFila.ForeColor, encabezadosFila.BackColor, 4.5,
            $"{presetId}: encabezado de fila");
        AssertarContraste(encabezadosFila.SelectionForeColor, encabezadosFila.SelectionBackColor, 4.5,
            $"{presetId}: selección de fila");
    }

    private static void AssertarBotonSecundario(
        Button boton,
        SoproTemaPaleta paleta,
        string presetId)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{presetId}: el comando secundario '{boton.Name}' conserva el estilo plano del tema.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{presetId}: el comando secundario '{boton.Name}' no vuelve al fondo visual nativo.");
        Assert.AreEqual(paleta.Surface.ToArgb(), boton.BackColor.ToArgb(),
            $"{presetId}: el comando secundario '{boton.Name}' usa Surface.");
        Assert.AreEqual(paleta.Ink2.ToArgb(), boton.ForeColor.ToArgb(),
            $"{presetId}: el comando secundario '{boton.Name}' usa Ink2.");
        Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
            $"{presetId}: el comando secundario '{boton.Name}' conserva su hairline.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(), boton.FlatAppearance.BorderColor.ToArgb(),
            $"{presetId}: borde neutral del comando secundario '{boton.Name}'.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(), boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{presetId}: hover del comando secundario '{boton.Name}'.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{presetId}: presionado del comando secundario '{boton.Name}'.");
        AssertarContraste(boton.ForeColor, boton.BackColor, 4.5,
            $"{presetId}: botón '{boton.Name}'");
    }

    private static void AssertarBotonPrimario(
        CalendarioLaboralTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        string preset = paleta.Id;
        Button guardar = escenario.BtnGuardar;

        Assert.AreEqual(FlatStyle.Flat, guardar.FlatStyle,
            $"{preset}: Guardar conserva el estilo plano del tema.");
        Assert.IsFalse(guardar.UseVisualStyleBackColor,
            $"{preset}: Guardar no vuelve al fondo visual nativo.");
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
        AssertarContraste(guardar.ForeColor, guardar.BackColor, 4.5, $"{preset}: texto de Guardar");
    }

    private static void AssertarBotonNeutral(
        CalendarioLaboralTemaEscenario escenario,
        SoproTemaPaleta paleta)
    {
        string preset = paleta.Id;
        Button cancelar = escenario.BtnCancelar;

        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{preset}: Cancelar conserva el estilo plano del tema.");
        Assert.IsFalse(cancelar.UseVisualStyleBackColor,
            $"{preset}: Cancelar no vuelve al fondo visual nativo.");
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
        AssertarContraste(cancelar.ForeColor, cancelar.BackColor, 4.5, $"{preset}: texto de Cancelar");
    }

    // ═════════════════════════ Los siete estados ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_NoAlteraLosSieteEstadosNiDisparaEventos(string presetId)
    {
        Assert.IsTrue(CalendarioLaboralTemaEscenario.TemaDisponible,
            "FormCalendarioLaboral debe exponer AplicarTema() (costura de tema del producto); " +
            "sin ella el tema no puede validarse y el test falla en vez de omitirse.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CalendarioLaboralTemaEscenario(preset);

        EstadoCalendario antes = escenario.CapturarEstados();

        EspiaEventosCalendario espia = escenario.CrearEspia();
        espia.Reiniciar();

        escenario.AplicarTemaDosVeces();

        EstadoCalendario despues = escenario.CapturarEstados();

        Assert.AreEqual(antes.Base, despues.Base,
            $"{presetId}: el tema no escribe ni recarga la base.");
        Assert.AreEqual(antes.Ventana, despues.Ventana,
            $"{presetId}: el tema no altera ventana, estructura, hosts ni geometría.");
        Assert.AreEqual(antes.Tiempos, despues.Tiempos,
            $"{presetId}: el tema no altera las horas de inicio/fin.");
        Assert.AreEqual(antes.Controles, despues.Controles,
            $"{presetId}: el tema no altera textos, marcas, valores, bounds, anclajes ni tab order.");
        Assert.AreEqual(antes.ComboDatasource, despues.ComboDatasource,
            $"{presetId}: el combo de tipo conserva su datasource y esquema.");
        Assert.AreEqual(antes.Vinculacion, despues.Vinculacion,
            $"{presetId}: la vinculación, selección, filas y orden de la rejilla se conservan.");
        Assert.AreEqual(antes.CuerpoYZebra, despues.CuerpoYZebra,
            $"{presetId}: el cuerpo/zebra y el row header de la rejilla se conservan.");

        Assert.IsTrue(espia.SinEventos,
            $"{presetId}: el tema no debe disparar eventos ({espia.Detalle()}).");
        Assert.IsFalse(escenario.Form.CalendarioActualizado,
            $"{presetId}: el tema no marca el calendario como actualizado.");
        Assert.AreEqual(DialogResult.None, escenario.Form.DialogResult,
            $"{presetId}: el tema no cierra ni acepta el diálogo.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{presetId}: el tema no libera el formulario.");
    }

    // ═════════════════════════ Idempotencia ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        Assert.IsTrue(CalendarioLaboralTemaEscenario.TemaDisponible,
            "FormCalendarioLaboral debe exponer AplicarTema() (costura de tema del producto); " +
            "sin ella el tema no puede validarse y el test falla en vez de omitirse.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CalendarioLaboralTemaEscenario(preset);

        escenario.AplicarTema();
        Dictionary<string, string> primera = CapturarContratoVisual(escenario.Form);

        escenario.AplicarTema();
        Dictionary<string, string> segunda = CapturarContratoVisual(escenario.Form);

        CollectionAssert.AreEquivalent(primera.Keys.ToList(), segunda.Keys.ToList(),
            $"{presetId}: reaplicar el tema debe exponer las mismas claves visuales.");
        foreach (var par in primera)
        {
            Assert.AreEqual(par.Value, segunda[par.Key],
                $"{presetId}: reaplicar el tema cambió '{par.Key}'.");
        }
    }

    // ═════════════════════════ Ventana y geometría ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void VentanaRedimensionableYGeometriaReal_SeConservanYRespondenAlRedimensionar(string presetId)
    {
        Assert.IsTrue(CalendarioLaboralTemaEscenario.TemaDisponible,
            "FormCalendarioLaboral debe exponer AplicarTema() (costura de tema del producto); " +
            "sin ella el tema no puede validarse y el test falla en vez de omitirse.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CalendarioLaboralTemaEscenario(preset);
        Form form = escenario.Form;

        Assert.AreEqual(FormBorderStyle.Sizable, form.FormBorderStyle,
            $"{presetId}: el diálogo sigue siendo redimensionable.");
        Assert.IsTrue(form.MaximizeBox, $"{presetId}: el diálogo se puede maximizar.");
        Assert.IsTrue(form.MinimizeBox, $"{presetId}: el diálogo se puede minimizar.");
        Assert.AreEqual(new Size(767, 495), form.MinimumSize,
            $"{presetId}: el mínimo del diálogo se conserva.");

        Size cliente = form.ClientSize;
        Rectangle gridAntes = escenario.Grid.Bounds;
        Rectangle guardarAntes = escenario.BtnGuardar.Bounds;
        Rectangle cancelarAntes = escenario.BtnCancelar.Bounds;
        Rectangle grupoAntes = escenario.Buscar("grpDias").Bounds;
        Rectangle nombreAntes = escenario.TxtNombre.Bounds;
        Rectangle horaAntes = escenario.DtpHoraInicio.Bounds;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(cliente, form.ClientSize,
            $"{presetId}: el tema no cambia el tamaño cliente.");
        Assert.AreEqual(gridAntes, escenario.Grid.Bounds,
            $"{presetId}: el tema no mueve ni redimensiona la rejilla.");
        Assert.AreEqual(guardarAntes, escenario.BtnGuardar.Bounds,
            $"{presetId}: el tema no mueve ni redimensiona Guardar.");
        Assert.AreEqual(cancelarAntes, escenario.BtnCancelar.Bounds,
            $"{presetId}: el tema no mueve ni redimensiona Cancelar.");
        Assert.AreEqual(grupoAntes, escenario.Buscar("grpDias").Bounds,
            $"{presetId}: el tema no mueve ni redimensiona la tarjeta de días.");
        Assert.AreEqual(nombreAntes, escenario.TxtNombre.Bounds,
            $"{presetId}: el tema no mueve ni redimensiona el campo Nombre.");
        Assert.AreEqual(horaAntes, escenario.DtpHoraInicio.Bounds,
            $"{presetId}: el tema no mueve ni redimensiona la hora de inicio.");

        // La ventana es redimensionable: la rejilla se estira (anclajes) y los
        // botones inferiores acompañan al borde; las tarjetas fijas no.
        form.ClientSize = new Size(cliente.Width + 300, cliente.Height + 200);
        form.PerformLayout();

        Assert.AreEqual(gridAntes.Width + 300, escenario.Grid.Width,
            $"{presetId}: la rejilla crece con el ancho (Anchor Left|Right).");
        Assert.AreEqual(gridAntes.Height + 200, escenario.Grid.Height,
            $"{presetId}: la rejilla crece con el alto (Anchor Top|Bottom).");
        Assert.AreEqual(guardarAntes.X + 300, escenario.BtnGuardar.Left,
            $"{presetId}: Guardar acompaña al borde derecho.");
        Assert.AreEqual(guardarAntes.Y + 200, escenario.BtnGuardar.Top,
            $"{presetId}: Guardar acompaña al borde inferior.");
        Assert.AreEqual(cancelarAntes.X + 300, escenario.BtnCancelar.Left,
            $"{presetId}: Cancelar acompaña al borde derecho.");
        Assert.AreEqual(grupoAntes.Size, escenario.Buscar("grpDias").Size,
            $"{presetId}: la tarjeta de días conserva su tamaño fijo.");
        Assert.AreEqual(nombreAntes.Size, escenario.TxtNombre.Size,
            $"{presetId}: el campo Nombre conserva su tamaño fijo.");
        Assert.AreEqual(horaAntes.Size, escenario.DtpHoraInicio.Size,
            $"{presetId}: el selector de hora conserva su tamaño fijo.");

        form.ClientSize = cliente;
        form.PerformLayout();

        Assert.AreEqual(gridAntes, escenario.Grid.Bounds,
            $"{presetId}: al volver al tamaño original, la rejilla recupera sus bounds.");
        Assert.AreEqual(guardarAntes, escenario.BtnGuardar.Bounds,
            $"{presetId}: al volver al tamaño original, Guardar recupera sus bounds.");
        Assert.AreEqual(new Size(767, 495), form.MinimumSize,
            $"{presetId}: el mínimo no cambia tras redimensionar.");

        escenario.AplicarTema();
        Assert.AreEqual(cliente, form.ClientSize,
            $"{presetId}: reaplicar el tema tras redimensionar no altera el tamaño.");
        Assert.AreEqual(guardarAntes, escenario.BtnGuardar.Bounds,
            $"{presetId}: reaplicar el tema tras redimensionar no reubica Guardar.");
    }

    // ═════════════════════════ Helper real de la rejilla ═════════════════════════

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void RejillaYHelperReal_ConservanCuerpoZebraYRowHeadersVisibles(string presetId)
    {
        Assert.IsTrue(CalendarioLaboralTemaEscenario.TemaDisponible,
            "FormCalendarioLaboral debe exponer AplicarTema() (costura de tema del producto); " +
            "sin ella el tema no puede validarse y el test falla en vez de omitirse.");

        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new CalendarioLaboralTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        DataGridView grid = escenario.Grid;

        // DgvCeldaHelper.Aplicar(dgv) corre en el constructor real del producto.
        Assert.IsTrue(grid.RowHeadersVisible,
            $"{presetId}: el helper real deja visibles los encabezados de fila.");
        Assert.AreEqual(20, grid.RowHeadersWidth,
            $"{presetId}: el helper real fija el ancho compacto del encabezado de fila.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), grid.DefaultCellStyle.SelectionBackColor.ToArgb(),
            $"{presetId}: el helper real usa SelBg del preset activo.");
        Assert.AreEqual(252, grid.AlternatingRowsDefaultCellStyle.BackColor.R,
            $"{presetId}: el zebra del helper real se conserva antes del tema.");

        string cuerpoAntes = CalendarioLaboralTemaEscenario.CapturarCuerpoGrid(grid);
        string cuerpoZebraAntes = escenario.CapturarCuerpoYZebra();

        escenario.AplicarTemaDosVeces();

        Assert.IsTrue(grid.RowHeadersVisible,
            $"{presetId}: el tema NO oculta los encabezados de fila del helper real.");
        Assert.AreEqual(20, grid.RowHeadersWidth,
            $"{presetId}: el tema NO cambia el ancho del encabezado de fila.");
        Assert.AreEqual(cuerpoAntes, CalendarioLaboralTemaEscenario.CapturarCuerpoGrid(grid),
            $"{presetId}: el tema no altera cuerpo, zebra, selección ni filas del helper.");
        Assert.AreEqual(cuerpoZebraAntes, escenario.CapturarCuerpoYZebra(),
            $"{presetId}: el tema no altera el contrato de cuerpo/zebra de la rejilla.");
        Assert.AreEqual(252, grid.AlternatingRowsDefaultCellStyle.BackColor.R,
            $"{presetId}: el zebra 252,252,254 del helper real se conserva.");
        Assert.AreEqual(paleta.SelBg.ToArgb(), grid.DefaultCellStyle.SelectionBackColor.ToArgb(),
            $"{presetId}: el tema no pisa la selección del cuerpo fijada por el helper.");
    }

    // ═════════════════════════ Handlers reales sin ShowDialog ═════════════════════════

    [TestMethod]
    public void Cancelar_HandlerReal_NoEscribeNiMarcaCalendarioActualizado()
    {
        using var escenario = new CalendarioLaboralTemaEscenario(SoproTemaPreset.ClaroAzul);

        string baseAntes = escenario.CapturarBase();
        List<string> listaAntes = escenario.LeerExcepciones()
            .Select(x => $"{x.Fecha:O}|{x.Descripcion}|{x.Tipo}")
            .ToList();

        if (CalendarioLaboralTemaEscenario.TemaDisponible)
            escenario.AplicarTema();

        // Cancelar cierra el diálogo (sin ShowDialog): Close() sin handle lo libera.
        escenario.InvocarHandler("btnCancelar_Click");

        Assert.IsFalse(escenario.Form.CalendarioActualizado,
            "Cancelar no marca el calendario como actualizado.");
        Assert.AreEqual(DialogResult.Cancel, escenario.Form.DialogResult,
            "Cancelar deja DialogResult.Cancel.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            "Cancelar no escribe el calendario ni sus excepciones en la base.");

        List<string> listaDespues = escenario.LeerExcepciones()
            .Select(x => $"{x.Fecha:O}|{x.Descripcion}|{x.Tipo}")
            .ToList();
        CollectionAssert.AreEqual(listaAntes, listaDespues,
            "Cancelar no altera la lista de excepciones capturada.");
        Assert.IsFalse(escenario.LeerExcepciones().Any(x => x.Fecha == default),
            "Cancelar no fabrica excepciones con fecha por omisión.");
    }

    [TestMethod]
    public void Guardar_HandlerReal_PersisteCalendarioYExcepcionesExactos()
    {
        using var escenario = new CalendarioLaboralTemaEscenario(SoproTemaPreset.Grafito);

        string baseAntes = escenario.CapturarBase();

        if (CalendarioLaboralTemaEscenario.TemaDisponible)
            escenario.AplicarTema();

        const string nombreGuardado = "Calendario guardado tema";
        escenario.TxtNombre.Text = nombreGuardado;
        escenario.CasillasDias[2].Checked = true;  // miércoles
        escenario.CasillasDias[3].Checked = true;  // jueves
        escenario.CasillasDias[5].Checked = true;  // sábado
        escenario.DtpHoraInicio.Value = DateTime.Today.Add(new TimeSpan(7, 30, 0));
        escenario.DtpHoraFin.Value = DateTime.Today.Add(new TimeSpan(16, 45, 0));

        BindingList<CalendarExceptionEditDto> lista = escenario.LeerExcepciones();
        lista[0].Descripcion = "Suspensión actualizada";

        escenario.InvocarHandler("btnAgregarExcepcion_Click");
        CalendarExceptionEditDto nueva = lista.Last();
        nueva.Fecha = new DateTime(2026, 3, 16);
        nueva.Tipo = TipoExcepcionCalendario.LaborableEspecial;
        nueva.Descripcion = "Puente tema";

        var excepcionesEsperadas = lista
            .Where(x => x.Fecha != default)
            .GroupBy(x => x.Fecha.Date)
            .Select(g => g.First())
            .OrderBy(x => x.Fecha)
            .Select(x => new
            {
                Fecha = x.Fecha.Date,
                Descripcion = (x.Descripcion ?? string.Empty).Trim(),
                x.Tipo,
            })
            .ToList();

        bool[] diasEsperados = escenario.CasillasDias.Select(c => c.Checked).ToArray();
        TimeSpan inicioEsperado = escenario.DtpHoraInicio.Value.TimeOfDay;
        TimeSpan finEsperado = escenario.DtpHoraFin.Value.TimeOfDay;

        escenario.InvocarHandler("btnGuardar_Click");

        Assert.IsTrue(escenario.Form.CalendarioActualizado,
            "Guardar con datos válidos marca CalendarioActualizado.");
        Assert.AreEqual(DialogResult.OK, escenario.Form.DialogResult,
            "Guardar con datos válidos deja DialogResult.OK.");

        string baseDespues = escenario.CapturarBase();
        Assert.AreNotEqual(baseAntes, baseDespues,
            "Guardar sí escribe el calendario (la base cambia).");

        CalendarioLaboral calendario = escenario.LeerCalendarioEnBase();
        Assert.AreEqual(escenario.CalendarioId, calendario.Id,
            "Guardar actualiza el calendario existente, sin crear otro.");
        Assert.AreEqual(nombreGuardado, calendario.Nombre, "Se persiste el nombre capturado.");
        Assert.AreEqual(diasEsperados[0], calendario.Lunes);
        Assert.AreEqual(diasEsperados[1], calendario.Martes);
        Assert.AreEqual(diasEsperados[2], calendario.Miercoles);
        Assert.AreEqual(diasEsperados[3], calendario.Jueves);
        Assert.AreEqual(diasEsperados[4], calendario.Viernes);
        Assert.AreEqual(diasEsperados[5], calendario.Sabado);
        Assert.AreEqual(diasEsperados[6], calendario.Domingo);
        Assert.AreEqual(inicioEsperado, calendario.HoraInicio, "Se persiste la hora de inicio exacta.");
        Assert.AreEqual(finEsperado, calendario.HoraFin, "Se persiste la hora de fin exacta.");
        Assert.AreEqual(escenario.Proyecto.Id, calendario.ProyectoId,
            "El calendario conserva su proyecto.");
        Assert.IsTrue(calendario.Activo, "El calendario existente sigue activo.");

        IReadOnlyList<ExcepcionCalendario> excepciones = escenario.LeerExcepcionesEnBase();
        Assert.AreEqual(excepcionesEsperadas.Count, excepciones.Count,
            "Se persisten exactamente las excepciones capturadas.");
        for (int i = 0; i < excepcionesEsperadas.Count; i++)
        {
            Assert.AreEqual(excepcionesEsperadas[i].Fecha, excepciones[i].Fecha,
                $"Fecha exacta de la excepción #{i}.");
            Assert.AreEqual(excepcionesEsperadas[i].Descripcion, excepciones[i].Descripcion,
                $"Descripción exacta de la excepción #{i}.");
            Assert.AreEqual(excepcionesEsperadas[i].Tipo, excepciones[i].Tipo,
                $"Tipo exacto de la excepción #{i}.");
        }
    }

    // ═════════════════════════ Aislamiento global ═════════════════════════

    [TestMethod]
    public void Escenario_RestauraLaPaletaPreviaDelProceso()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;

        using (var escenario = new CalendarioLaboralTemaEscenario(SoproTemaPreset.ClaroVerde))
        {
            Assert.AreEqual(SoproTemaPreset.ClaroVerde, SoproTheme.CurrentPalette.Preset,
                "El escenario activa el preset solicitado.");
            _ = escenario.CapturarEstados();
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario debe restaurar la paleta previa del proceso.");
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static Dictionary<string, string> CapturarContratoVisual(Form form)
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

            // El DataGridView crea controles internos que no son contrato del formulario.
            if (hijo is not DataGridView)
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
        valores[$"{clave}.font"] = FirmaFuente(control.Font) ?? string.Empty;
        valores[$"{clave}.visible"] = control.Visible.ToString();
        valores[$"{clave}.enabled"] = control.Enabled.ToString();
        valores[$"{clave}.flat"] = control is Button b
            ? $"{b.FlatStyle}|{b.FlatAppearance.BorderSize}|" +
              $"{b.FlatAppearance.BorderColor.ToArgb()}|" +
              $"{b.FlatAppearance.MouseOverBackColor.ToArgb()}|" +
              $"{b.FlatAppearance.MouseDownBackColor.ToArgb()}|" +
              $"{b.UseVisualStyleBackColor}"
            : string.Empty;

        if (control is not DataGridView grid)
            return;

        valores[$"{clave}.grid.background"] = grid.BackgroundColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.grid.line"] = grid.GridColor.ToArgb().ToString(CultureInfo.InvariantCulture);
        valores[$"{clave}.grid.headers"] = grid.EnableHeadersVisualStyles.ToString();
        valores[$"{clave}.grid.columnHeaders"] =
            CalendarioLaboralTemaEscenario.FirmaEstilo(grid.ColumnHeadersDefaultCellStyle);
        valores[$"{clave}.grid.rowHeaders"] =
            CalendarioLaboralTemaEscenario.FirmaEstilo(grid.RowHeadersDefaultCellStyle);
        valores[$"{clave}.grid.body"] =
            CalendarioLaboralTemaEscenario.FirmaEstilo(grid.DefaultCellStyle);
        valores[$"{clave}.grid.zebra"] =
            CalendarioLaboralTemaEscenario.FirmaEstilo(grid.AlternatingRowsDefaultCellStyle);
    }

    private static string? FirmaFuente(Font? fuente)
        => fuente == null ? null : $"{fuente.Name}|{fuente.Size}|{fuente.Style}|{fuente.GdiCharSet}";

    private static Color FondoEfectivo(Control control)
    {
        Control? actual = control;
        while (actual != null)
        {
            Color fondo = actual.BackColor;
            if (!fondo.IsEmpty && fondo != Color.Transparent)
                return fondo;
            actual = actual.Parent;
        }

        return SystemColors.Control;
    }

    private static void AssertarContrasteDeTokens(SoproTemaPaleta paleta, string preset)
    {
        AssertarContraste(paleta.Ink, paleta.Surface, 4.5, $"{preset}: texto de captura sobre Surface");
        AssertarContraste(paleta.Ink2, paleta.Surface, 4.5, $"{preset}: rótulos sobre Surface");
        AssertarContraste(paleta.Muted, paleta.Surface, 4.5, $"{preset}: textos discretos sobre Surface");
        AssertarContraste(paleta.Ink2, paleta.CenterBg, 4.5, $"{preset}: rótulos sobre CenterBg");
        AssertarContraste(paleta.Ink, paleta.HeaderBg, 4.5, $"{preset}: encabezado de rejilla");
        AssertarContraste(paleta.Ink2, paleta.HeaderBg, 4.5, $"{preset}: encabezado de fila");
        AssertarContraste(paleta.OnBrand, paleta.RibbonActive, 4.5, $"{preset}: Guardar en reposo");
        AssertarContraste(paleta.OnBrand, paleta.BrandHover, 4.5, $"{preset}: Guardar en hover");
        AssertarContraste(paleta.OnBrand, paleta.RibbonDown, 4.5, $"{preset}: Guardar presionado");
        AssertarContraste(paleta.OnSelection, paleta.SelBg, 4.5, $"{preset}: selección de rejilla");
    }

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
