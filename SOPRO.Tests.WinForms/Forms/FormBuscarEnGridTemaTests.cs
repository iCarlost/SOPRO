using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Issue #267 — tema de <see cref="SOPRO.WinForms.Forms.FormBuscarEnGrid"/> en
/// Azul claro, Grafito claro y Verde claro sobre el diálogo real y un
/// <see cref="DataGridView"/> sintético, más el contrato público de
/// <c>BuscarSiguiente()</c>.
///
/// El tema es SOLO pintura: se aplica al final del constructor, es idempotente
/// y no altera geometría, textos, fuentes, <c>AcceptButton</c>, marco,
/// <c>TopMost</c>, <c>ShowInTaskbar</c>, <c>KeyPreview</c>, <c>StartPosition</c>
/// ni NINGUNA propiedad del grid anfitrión (apariencia, estilos, filas,
/// columnas, celda actual o selección).
///
/// La búsqueda se ejerce llamando al método público real, sin mostrar el
/// diálogo, sin pulsar botones y sin enviar mensajes. La paleta es GLOBAL al
/// proceso: la clase está marcada [DoNotParallelize] y cada escenario restaura
/// el preset y la cultura previos al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormBuscarEnGridTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de FormBuscarEnGrid construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_AplicaElTemaYConservaElContratoDelBuscador(string presetId)
    {
        FormBuscarEnGridEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormBuscarEnGridEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: constructor";

        AssertarTemaAplicado(escenario, paleta, contexto);
        AssertarContratoDelBuscador(escenario, contexto);

        Assert.IsFalse(escenario.Form.Visible,
            $"{contexto}: el diálogo no se muestra durante la construcción.");
        Assert.IsFalse(escenario.Form.Modal,
            $"{contexto}: el diálogo no se abre como modal.");
        Assert.IsFalse(escenario.Form.IsDisposed,
            $"{contexto}: el diálogo queda vivo.");
        Assert.IsFalse(
            FormBuscarEnGridEscenario.CapturarVentanas().Any(ventana =>
                ventana.StartsWith(
                    typeof(SOPRO.WinForms.Forms.FormBuscarEnGrid).FullName!,
                    StringComparison.Ordinal)),
            $"{contexto}: construir/tematizar no registra el diálogo en Application.OpenForms.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotenteYNoAlteraElGridDelAnfitrion(string presetId)
    {
        FormBuscarEnGridEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormBuscarEnGridEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}: reaplicar tema";

        // La búsqueda real deja celda actual y selección no triviales: el tema
        // tampoco puede tocarlas.
        escenario.Buscar("Pavimento");
        Assert.AreEqual(1, escenario.Grid.CurrentCell!.RowIndex,
            $"{contexto}: precondición: la búsqueda deja la celda actual en la fila 2.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell.ColumnIndex,
            $"{contexto}: precondición: la búsqueda deja la celda actual en la columna 1.");

        string estructuraAntes = escenario.CapturarEstructura();
        string gridAntes = escenario.CapturarGrid();
        string textosAntes = escenario.CapturarTextos();
        List<string> ventanasAntes = FormBuscarEnGridEscenario.CapturarVentanas();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(estructuraAntes, escenario.CapturarEstructura(),
            $"{contexto}: geometría, textos, fuentes, marco, AcceptButton y estados quedan idénticos.");
        Assert.AreEqual(gridAntes, escenario.CapturarGrid(),
            $"{contexto}: el tema no altera apariencia, estilos, filas, columnas, " +
            "celda actual ni selección del grid anfitrión.");
        Assert.AreEqual(textosAntes, escenario.CapturarTextos(),
            $"{contexto}: la consulta y el mensaje de estado quedan intactos.");
        CollectionAssert.AreEqual(ventanasAntes,
            FormBuscarEnGridEscenario.CapturarVentanas(),
            $"{contexto}: tematizar no abre ni cierra formularios.");

        AssertarTemaAplicado(escenario, paleta, contexto + " tras reaplicar");
        Assert.IsFalse(escenario.Form.Visible, $"{contexto}: el diálogo sigue oculto.");
        Assert.IsFalse(escenario.Form.Modal, $"{contexto}: el diálogo no es modal.");
        Assert.IsFalse(escenario.Form.IsDisposed, $"{contexto}: el diálogo sigue vivo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_NoTocaLosColoresYEstilosPersonalizadosDelGrid(string presetId)
    {
        FormBuscarEnGridEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormBuscarEnGridEscenario(preset);
        string contexto = $"{presetId}: grid ajeno";

        DataGridView grid = escenario.Grid;
        Assert.AreEqual(Color.FromArgb(0x12, 0x34, 0x56).ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{contexto}: el grid conserva su fondo personalizado antes de tematizar.");
        Assert.AreEqual(Color.FromArgb(0x65, 0x43, 0x21).ToArgb(), grid.GridColor.ToArgb(),
            $"{contexto}: el grid conserva su color de rejilla antes de tematizar.");
        Assert.AreEqual(Color.FromArgb(0xF1, 0xF2, 0xF3).ToArgb(),
            grid.DefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: el grid conserva su estilo de celdas antes de tematizar.");
        Assert.AreEqual(4, grid.Columns.Count, $"{contexto}: el grid conserva sus columnas.");
        Assert.AreEqual(3, grid.Rows.Count, $"{contexto}: el grid conserva sus filas.");
        Assert.AreEqual("Alcantarillado", grid.Rows[0].Cells[0].Value?.ToString(),
            $"{contexto}: el grid conserva sus datos.");
        Assert.IsFalse(grid.Columns["colOculto"].Visible,
            $"{contexto}: la columna oculta sigue oculta.");

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(Color.FromArgb(0x12, 0x34, 0x56).ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{contexto}: el tema no pisa el fondo del grid.");
        Assert.AreEqual(Color.FromArgb(0x65, 0x43, 0x21).ToArgb(), grid.GridColor.ToArgb(),
            $"{contexto}: el tema no pisa el color de rejilla.");
        Assert.AreEqual(Color.FromArgb(0xF1, 0xF2, 0xF3).ToArgb(),
            grid.DefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: el tema no pisa el estilo de celdas.");
        Assert.AreEqual(Color.FromArgb(0xD1, 0xD2, 0xD3).ToArgb(),
            grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: el tema no pisa el estilo de cabeceras.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{contexto}: el tema no reactiva los estilos visuales del grid.");
    }

    [TestMethod]
    [DataRow("Pavimento", 1, 0, "Concepto")]
    [DataRow("Tramo sur", 1, 1, "Detalle")]
    [DataRow("alcantarillado", 0, 0, "Concepto")]
    public void BuscarSiguiente_CoincidenciaSeleccionaLaCeldaVisibleEsperada(
        string consulta,
        int filaEsperada,
        int columnaEsperada,
        string cabeceraEsperada)
    {
        using var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.ClaroAzul);
        string contexto = $"búsqueda '{consulta}'";

        escenario.Buscar(consulta);

        Assert.IsNotNull(escenario.Grid.CurrentCell,
            $"{contexto}: la coincidencia deja una celda actual.");
        Assert.AreEqual(filaEsperada, escenario.Grid.CurrentCell.RowIndex,
            $"{contexto}: fila de la coincidencia.");
        Assert.AreEqual(columnaEsperada, escenario.Grid.CurrentCell.ColumnIndex,
            $"{contexto}: columna de la coincidencia.");
        Assert.IsTrue(escenario.Grid.Rows[filaEsperada].Cells[columnaEsperada].Selected,
            $"{contexto}: la celda encontrada queda seleccionada.");
        Assert.AreEqual(
            $"Coincidencia en fila {filaEsperada + 1}, columna {cabeceraEsperada}.",
            escenario.LblEstado.Text,
            $"{contexto}: el estado describe la coincidencia.");
    }

    [TestMethod]
    public void BuscarSiguiente_RepetirLaConsultaEnvuelveYLoIndicaEnElEstado()
    {
        using var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.ClaroAzul);

        escenario.Buscar("Pavimento");

        Assert.AreEqual("Coincidencia en fila 2, columna Concepto.", escenario.LblEstado.Text,
            "La primera llamada encuentra la única coincidencia.");
        Assert.AreEqual(1, escenario.Grid.CurrentCell!.RowIndex,
            "La primera llamada selecciona la fila 2.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell.ColumnIndex,
            "La primera llamada selecciona la columna 1.");

        escenario.Buscar("Pavimento");

        Assert.AreEqual(
            "Se reinició la búsqueda. Coincidencia en fila 2, columna Concepto.",
            escenario.LblEstado.Text,
            "La segunda llamada vuelve a empezar y lo indica en el estado.");
        Assert.AreEqual(1, escenario.Grid.CurrentCell.RowIndex,
            "La búsqueda envuelta vuelve a la misma coincidencia.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell.ColumnIndex,
            "La búsqueda envuelta vuelve a la misma columna.");
    }

    [TestMethod]
    public void BuscarSiguiente_SinCoincidenciasConservaLaSeleccionYMuestraElMensaje()
    {
        using var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.ClaroAzul);
        escenario.Grid.CurrentCell = escenario.Grid.Rows[0].Cells[0];
        escenario.Grid.ClearSelection();
        escenario.Grid.Rows[0].Cells[0].Selected = true;

        escenario.Buscar("inexistente");

        Assert.AreEqual("No se encontraron coincidencias para 'inexistente'.",
            escenario.LblEstado.Text,
            "El estado informa que no hubo coincidencias.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell!.RowIndex,
            "Una búsqueda fallida no mueve la celda actual.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell.ColumnIndex,
            "Una búsqueda fallida no cambia la columna actual.");
        Assert.IsTrue(escenario.Grid.Rows[0].Cells[0].Selected,
            "Una búsqueda fallida conserva la selección.");
    }

    [TestMethod]
    public void BuscarSiguiente_ConsultaEnBlancoPideTextoSinMoverLaSeleccion()
    {
        using var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.ClaroAzul);
        escenario.Grid.CurrentCell = escenario.Grid.Rows[2].Cells[2];
        escenario.Grid.ClearSelection();
        escenario.Grid.Rows[2].Cells[2].Selected = true;

        escenario.Buscar("   ");

        Assert.AreEqual("Escribe un texto para buscar.", escenario.LblEstado.Text,
            "Una consulta en blanco pide texto.");
        Assert.AreEqual(2, escenario.Grid.CurrentCell!.RowIndex,
            "Una consulta en blanco no mueve la celda actual.");
        Assert.AreEqual(2, escenario.Grid.CurrentCell.ColumnIndex,
            "Una consulta en blanco no cambia la columna actual.");
        Assert.IsTrue(escenario.Grid.Rows[2].Cells[2].Selected,
            "Una consulta en blanco conserva la selección.");
    }

    [TestMethod]
    public void BuscarSiguiente_IgnoraLasColumnasOcultas()
    {
        using var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.ClaroAzul);
        Assert.AreEqual("AGUJA-OCULTA", escenario.Grid.Rows[0].Cells[3].Value?.ToString(),
            "La aguja vive en la columna oculta.");
        Assert.IsFalse(escenario.Grid.Columns[3].Visible,
            "La columna de la aguja está oculta.");
        escenario.Grid.CurrentCell = escenario.Grid.Rows[0].Cells[0];
        escenario.Grid.ClearSelection();
        escenario.Grid.Rows[0].Cells[0].Selected = true;

        escenario.Buscar("AGUJA-OCULTA");

        Assert.AreEqual("No se encontraron coincidencias para 'AGUJA-OCULTA'.",
            escenario.LblEstado.Text,
            "El texto de una columna oculta no cuenta como coincidencia.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell!.RowIndex,
            "La búsqueda no mueve la celda actual.");
        Assert.AreEqual(0, escenario.Grid.CurrentCell.ColumnIndex,
            "La búsqueda no cambia la columna actual.");
        Assert.IsTrue(escenario.Grid.Rows[0].Cells[0].Selected,
            "La búsqueda conserva la selección.");
    }

    [TestMethod]
    public void Escenario_RestauraLaPaletaYLaCulturaPrevias()
    {
        SoproTemaPreset presetPrevio = SoproTheme.CurrentPalette.Preset;
        var culturaPrevia = System.Globalization.CultureInfo.CurrentCulture;
        var culturaUiPrevia = System.Globalization.CultureInfo.CurrentUICulture;

        using (var escenario = new FormBuscarEnGridEscenario(SoproTemaPreset.Grafito))
        {
            escenario.Buscar("Pavimento");
            escenario.AplicarTemaDosVeces();
            Assert.AreEqual(SoproTemaPreset.Grafito, SoproTheme.CurrentPalette.Preset,
                "El escenario activa el preset solicitado.");
            Assert.AreEqual(string.Empty,
                System.Globalization.CultureInfo.CurrentCulture.Name,
                "El escenario aísla la cultura durante la prueba.");
        }

        Assert.AreEqual(presetPrevio, SoproTheme.CurrentPalette.Preset,
            "El escenario restaura EXACTAMENTE la paleta previa del proceso.");
        Assert.AreEqual(culturaPrevia.Name, System.Globalization.CultureInfo.CurrentCulture.Name,
            "El escenario restaura la cultura previa.");
        Assert.AreEqual(culturaUiPrevia.Name,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            "El escenario restaura la cultura de UI previa.");
    }

    // ═════════════════════════ Aserciones compartidas ═════════════════════════

    private static void AssertarTemaAplicado(
        FormBuscarEnGridEscenario escenario,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Form.BackColor.ToArgb(),
            $"{contexto}: el cuerpo del diálogo usa CenterBg.");

        Label estado = escenario.LblEstado;
        Assert.IsTrue(EsTokenDeTexto(estado.ForeColor, paleta),
            $"{contexto}: el estado usa un token de texto del tema (Ink/Ink2/Muted); " +
            $"actual={FormBuscarEnGridEscenario.Argb(estado.ForeColor)}.");
        FormBuscarEnGridEscenario.AssertarContraste(
            estado.ForeColor, FondoEfectivo(estado), 4.5,
            $"{contexto}: texto del estado");

        TextBox buscar = escenario.TxtBuscar;
        Assert.AreEqual(paleta.Surface.ToArgb(), buscar.BackColor.ToArgb(),
            $"{contexto}: la consulta escribe sobre Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), buscar.ForeColor.ToArgb(),
            $"{contexto}: el texto de la consulta usa Ink.");
        FormBuscarEnGridEscenario.AssertarContraste(
            buscar.ForeColor, buscar.BackColor, 4.5,
            $"{contexto}: texto de la consulta");

        AssertarBotonPrimario(escenario.BtnSiguiente, paleta, contexto);
        AssertarBotonSecundario(escenario.BtnCerrar, paleta, contexto);
    }

    private static void AssertarBotonPrimario(
        Button boton,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: '{boton.Text}' es plano.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: '{boton.Text}' releva su BackColor al tema.");
        Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
            $"{contexto}: '{boton.Text}' no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), boton.ForeColor.ToArgb(),
            $"{contexto}: '{boton.Text}' es la acción primaria (OnBrand).");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: '{boton.Text}' usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de '{boton.Text}'.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de '{boton.Text}'.");
        FormBuscarEnGridEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: texto de '{boton.Text}'");
    }

    private static void AssertarBotonSecundario(
        Button boton,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: '{boton.Text}' es plano.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: '{boton.Text}' releva su BackColor al tema.");
        Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
            $"{contexto}: '{boton.Text}' lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            boton.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de '{boton.Text}'.");
        Assert.IsTrue(
            boton.ForeColor.ToArgb() == paleta.Ink2.ToArgb()
            || boton.ForeColor.ToArgb() == paleta.Muted.ToArgb(),
            $"{contexto}: '{boton.Text}' es secundaria (Ink2 o Muted); actual=" +
            $"{FormBuscarEnGridEscenario.Argb(boton.ForeColor)}.");
        Assert.AreEqual(paleta.Surface.ToArgb(), boton.BackColor.ToArgb(),
            $"{contexto}: '{boton.Text}' usa Surface.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            boton.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de '{boton.Text}'.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            boton.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de '{boton.Text}'.");
        FormBuscarEnGridEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: texto de '{boton.Text}'");
    }

    private static void AssertarContratoDelBuscador(
        FormBuscarEnGridEscenario escenario,
        string contexto)
    {
        Form form = escenario.Form;

        Assert.AreEqual("Buscar", form.Text,
            $"{contexto}: el título de la ventana no cambia.");
        Assert.AreEqual(FormBorderStyle.FixedToolWindow, form.FormBorderStyle,
            $"{contexto}: el marco sigue siendo FixedToolWindow.");
        Assert.AreEqual(FormStartPosition.CenterParent, form.StartPosition,
            $"{contexto}: la posición sigue relativa al padre.");
        Assert.IsTrue(form.TopMost, $"{contexto}: el diálogo sigue siempre visible.");
        Assert.IsFalse(form.ShowInTaskbar,
            $"{contexto}: el diálogo no aparece en la barra de tareas.");
        Assert.IsTrue(form.KeyPreview,
            $"{contexto}: el diálogo sigue interceptando F3 y Escape.");
        Assert.IsFalse(form.MaximizeBox, $"{contexto}: el diálogo no se maximiza.");
        Assert.IsFalse(form.MinimizeBox, $"{contexto}: el diálogo no se minimiza.");
        Assert.AreEqual(new Size(432, 88), form.ClientSize,
            $"{contexto}: el tema no cambia el tamaño cliente.");

        Assert.AreSame(escenario.BtnSiguiente, form.AcceptButton,
            $"{contexto}: Siguiente sigue siendo el AcceptButton.");
        Assert.AreEqual("Siguiente", escenario.BtnSiguiente.Text,
            $"{contexto}: Siguiente conserva su texto.");
        Assert.AreEqual("Cerrar", escenario.BtnCerrar.Text,
            $"{contexto}: Cerrar conserva su texto.");
        Assert.AreEqual(ContentAlignment.MiddleLeft, escenario.LblEstado.TextAlign,
            $"{contexto}: el estado conserva su alineación.");
        Assert.AreEqual(string.Empty, escenario.TxtBuscar.Text,
            $"{contexto}: la consulta inicial sigue vacía.");
        Assert.AreEqual(string.Empty, escenario.LblEstado.Text,
            $"{contexto}: el estado inicial sigue vacío.");
    }

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: {presetId}.");
        return preset;
    }

    private static bool EsTokenDeTexto(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink.ToArgb()
           || color.ToArgb() == paleta.Ink2.ToArgb()
           || color.ToArgb() == paleta.Muted.ToArgb();

    private static Color FondoEfectivo(Control control)
    {
        for (Control? actual = control; actual is not null; actual = actual.Parent)
        {
            if (actual.BackColor != Color.Transparent)
                return actual.BackColor;
        }

        return SystemColors.Control;
    }
}
