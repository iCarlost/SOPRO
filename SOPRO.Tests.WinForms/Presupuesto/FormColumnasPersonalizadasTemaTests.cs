using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #237 — tema de <see cref="FormColumnasPersonalizadas"/> sobre el
/// diálogo real en ClaroAzul, Grafito claro y ClaroVerde.
///
/// El tema es SOLO pintura y debe aplicarse después de <c>CargarColumnas</c>
/// (constructor y recargas). No puede crear contextos, escribir, disparar
/// servicios ni alterar el modelo del diálogo (selección, splitter, columnas,
/// orden, filas ni banderas). Los colores de usuario (swatches y vista previa)
/// y las filas semánticas (fondo propio de una columna visible y gris de una
/// oculta) se conservan literalmente.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset y el proyecto global de FormatoHelper.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormColumnasPersonalizadasTemaTests
{
    private static readonly string[] Grupos =
    {
        "grpFuente", "grpAlineacion", "grpColores", "grpPreview",
    };

    private static readonly string[] EtiquetasCampo =
    {
        "lblFuente", "lblTamaño", "lblColorFondo", "lblColorTexto",
    };

    private static readonly string[] BotonesSecundarios =
    {
        "btnRestaurarFormato", "btnNueva", "btnEliminar", "btnPredeterminadas",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Columnas construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Constructor_TrasCargarColumnas_AplicaElTema(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // El constructor ejecuta CargarColumnas y después el tema: sin una
        // invocación explícita el chrome del grid y del diálogo ya está vestido.
        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Dialogo.BackColor.ToArgb(),
            $"{presetId}: el cuerpo del diálogo queda tematizado al construirse.");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(),
            FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(escenario.Dialogo, "panelTop").BackColor.ToArgb(),
            $"{presetId}: la banda del encabezado queda tematizada al construirse.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Grid.BackgroundColor.ToArgb(),
            $"{presetId}: el fondo del grid queda tematizado al construirse.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: el encabezado del grid queda tematizado al construirse.");

        Assert.AreEqual(23, escenario.Grid.Rows.Count,
            $"{presetId}: CargarColumnas sigue publicando las 23 columnas.");
        Assert.AreEqual(1, escenario.Grid.SelectedRows.Count,
            $"{presetId}: la primera columna sigue seleccionada al cargar.");
        Assert.IsTrue(escenario.PanelFormato.Enabled,
            $"{presetId}: con columnas el panel de formato está habilitado.");
        Assert.IsTrue(escenario.Grid.Enabled,
            $"{presetId}: el grid está habilitado.");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados,
            $"{presetId}: cargar y tematizar no anuncia cambios.");
        Assert.IsFalse(escenario.Dialogo.RequiereRecargaAlCerrar);
        Assert.IsFalse(escenario.Dialogo.RequiereBloqueoParent);
        Assert.IsFalse(escenario.Dialogo.MutacionesBloqueadas);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ChromeYContraste_ConCadaPreset_UsanLosTokensDeLaPaleta(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.AplicarTemaDosVeces();

        Form form = escenario.Dialogo;
        Assert.AreEqual(paleta.CenterBg.ToArgb(), form.BackColor.ToArgb(),
            $"{presetId}: el aire de la ventana es CenterBg.");

        Panel panelTop = FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(form, "panelTop");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), panelTop.BackColor.ToArgb(),
            $"{presetId}: la banda superior usa HeaderDark.");

        var titulo = FormColumnasPersonalizadasTemaEscenario.Buscar<Label>(form, "lblTitulo");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), titulo.ForeColor.ToArgb(),
            $"{presetId}: el título usa OnHeader.");
        Assert.AreEqual("⚙  COLUMNAS PERSONALIZADAS", titulo.Text,
            $"{presetId}: el tema no cambia el texto del título.");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            titulo.ForeColor, paleta.HeaderDark, 4.5, $"{presetId}: título sobre HeaderDark");

        var status = FormColumnasPersonalizadasTemaEscenario.Buscar<StatusStrip>(form, "statusStrip");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), status.BackColor.ToArgb(),
            $"{presetId}: la barra de estado usa HeaderBg.");
        var lblStatus = FormColumnasPersonalizadasTemaEscenario.BuscarStatusLabel(form, "lblStatus");
        Assert.AreEqual(paleta.Muted.ToArgb(), lblStatus.ForeColor.ToArgb(),
            $"{presetId}: el texto de estado usa Muted.");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            lblStatus.ForeColor, paleta.HeaderBg, 4.5, $"{presetId}: estado sobre HeaderBg");

        var panelBotones = FormColumnasPersonalizadasTemaEscenario.Buscar<Panel>(form, "panelButtons");
        Assert.IsTrue(EsAlguno(panelBotones.BackColor, paleta.SecondaryBg, paleta.Surface, paleta.CenterBg),
            $"{presetId}: la banda de botones usa una superficie del tema (no el gris de diseño).");

        var panelFormato = escenario.PanelFormato;
        Assert.IsTrue(EsAlguno(panelFormato.BackColor, paleta.Surface, paleta.CenterBg, Color.Transparent),
            $"{presetId}: el panel de formato se apoya en una superficie del tema.");

        var seleccionada = FormColumnasPersonalizadasTemaEscenario.Buscar<Label>(form, "lblColumnaSeleccionada");
        Assert.IsTrue(EsAlguno(seleccionada.ForeColor, paleta.Brand, paleta.BrandMd, paleta.Ink, paleta.Ink2, paleta.Muted),
            $"{presetId}: 'Formato de: …' usa un rol de texto del tema.");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            seleccionada.ForeColor,
            FormColumnasPersonalizadasTemaEscenario.FondoEfectivo(seleccionada),
            4.5,
            $"{presetId}: columna seleccionada");

        foreach (string nombre in Grupos)
        {
            var grupo = FormColumnasPersonalizadasTemaEscenario.Buscar<GroupBox>(form, nombre);
            Assert.IsTrue(
                EsAlguno(grupo.BackColor, paleta.Surface, paleta.CenterBg, Color.Transparent),
                $"{presetId}: la tarjeta '{nombre}' usa una superficie del tema.");
            Assert.IsTrue(EsAlguno(grupo.ForeColor, paleta.Ink, paleta.Ink2),
                $"{presetId}: el rótulo de '{nombre}' usa tinta del tema.");
            FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
                grupo.ForeColor,
                FormColumnasPersonalizadasTemaEscenario.FondoEfectivo(grupo),
                4.5,
                $"{presetId}: rótulo de '{nombre}'");
        }

        foreach (string nombre in EtiquetasCampo)
        {
            var etiqueta = FormColumnasPersonalizadasTemaEscenario.Buscar<Label>(form, nombre);
            Assert.IsTrue(EsAlguno(etiqueta.ForeColor, paleta.Ink2, paleta.Muted),
                $"{presetId}: el rótulo '{nombre}' usa un token secundario.");
            FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
                etiqueta.ForeColor,
                FormColumnasPersonalizadasTemaEscenario.FondoEfectivo(etiqueta),
                4.5,
                $"{presetId}: rótulo '{nombre}'");
        }

        foreach (string nombre in new[] { "cboFuente", "cboAlineacion" })
        {
            var combo = FormColumnasPersonalizadasTemaEscenario.Buscar<ComboBox>(form, nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
                $"{presetId}: el selector '{nombre}' usa Surface.");
            Assert.IsTrue(EsAlguno(combo.ForeColor, paleta.Ink, paleta.Ink2),
                $"{presetId}: el texto del selector '{nombre}' usa tinta del tema.");
            FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
                combo.ForeColor, combo.BackColor, 4.5, $"{presetId}: selector '{nombre}'");
        }

        var tamano = FormColumnasPersonalizadasTemaEscenario.Buscar<NumericUpDown>(form, "nudTamaño");
        Assert.AreEqual(paleta.Surface.ToArgb(), tamano.BackColor.ToArgb(),
            $"{presetId}: el tamaño de fuente usa Surface.");
        Assert.AreEqual(paleta.Ink.ToArgb(), tamano.ForeColor.ToArgb(),
            $"{presetId}: el tamaño de fuente usa Ink.");
        Assert.IsTrue(tamano.Controls.Count > 0,
            $"{presetId}: el editor numérico expone su superficie interna.");
        Assert.AreEqual(paleta.Surface.ToArgb(), tamano.Controls[0].BackColor.ToArgb(),
            $"{presetId}: los botones del editor numérico usan Surface.");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            tamano.ForeColor, tamano.BackColor, 4.5, $"{presetId}: tamaño de fuente");

        foreach (string nombre in new[] { "chkNegrita", "chkCursiva" })
        {
            var casilla = FormColumnasPersonalizadasTemaEscenario.Buscar<CheckBox>(form, nombre);
            Assert.IsTrue(EsAlguno(casilla.ForeColor, paleta.Ink, paleta.Ink2, paleta.Muted),
                $"{presetId}: el texto de '{nombre}' usa un rol de tinta del tema.");
            FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
                casilla.ForeColor,
                FormColumnasPersonalizadasTemaEscenario.FondoEfectivo(casilla),
                4.5,
                $"{presetId}: casilla '{nombre}'");
        }

        AssertarChromeGrid(escenario.Grid, paleta, presetId);
        AssertarContrasteDeTokens(paleta, presetId);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void BotonesYSwatches_ConservanJerarquiaYColoresLiterales(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.AplicarTemaDosVeces();

        Form form = escenario.Dialogo;
        var cerrar = FormColumnasPersonalizadasTemaEscenario.Buscar<Button>(form, "btnCerrar");
        AssertarBotonDeTema(cerrar, paleta, presetId, permitirPrimario: true);

        var aplicarTodas = FormColumnasPersonalizadasTemaEscenario.Buscar<Button>(form, "btnAplicarATodas");
        AssertarBotonDeTema(aplicarTodas, paleta, presetId, permitirPrimario: true);

        foreach (string nombre in BotonesSecundarios)
        {
            var boton = FormColumnasPersonalizadasTemaEscenario.Buscar<Button>(form, nombre);
            AssertarBotonDeTema(boton, paleta, presetId, permitirPrimario: false);
        }

        // Swatches LITERALES: el tema no toca los colores de usuario ni el
        // texto claro del botón de color de texto.
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveFondoHex).ToArgb(),
            escenario.BtnColorFondo.BackColor.ToArgb(),
            $"{presetId}: el swatch de fondo conserva el color literal de la columna.");
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveTextoHex).ToArgb(),
            escenario.BtnColorTexto.BackColor.ToArgb(),
            $"{presetId}: el swatch de texto conserva el color literal de la columna.");
        Assert.AreEqual(Color.White.ToArgb(), escenario.BtnColorTexto.ForeColor.ToArgb(),
            $"{presetId}: el texto del swatch conserva su blanco literal.");
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnColorFondo.FlatStyle,
            $"{presetId}: el swatch conserva su estilo plano.");
        Assert.AreEqual(FlatStyle.Flat, escenario.BtnColorTexto.FlatStyle,
            $"{presetId}: el swatch conserva su estilo plano.");
        Assert.IsFalse(escenario.BtnColorFondo.UseVisualStyleBackColor,
            $"{presetId}: el swatch de fondo no vuelve al fondo visual nativo.");
        Assert.IsFalse(escenario.BtnColorTexto.UseVisualStyleBackColor,
            $"{presetId}: el swatch de texto no vuelve al fondo visual nativo.");

        // Vista previa: fuente y colores literales de la columna seleccionada
        // (Clave), no tokens del tema.
        AssertarFuente(FormColumnasPersonalizadasTemaEscenario.ClaveFuente,
            FormColumnasPersonalizadasTemaEscenario.ClaveTamano,
            FontStyle.Bold | FontStyle.Italic,
            escenario.LblPreview.Font,
            $"{presetId}: fuente de la vista previa");
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveFondoHex).ToArgb(),
            escenario.LblPreview.BackColor.ToArgb(),
            $"{presetId}: fondo de la vista previa literal.");
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveTextoHex).ToArgb(),
            escenario.LblPreview.ForeColor.ToArgb(),
            $"{presetId}: color de texto de la vista previa literal.");

        // Filas semánticas: fondo propio de la visible y gris de la oculta se
        // mantienen tras el tema; la visible en blanco NO se pinta a mano.
        DataGridView grid = escenario.Grid;
        DataGridViewRow clave = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoClave);
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveFondoHex).ToArgb(),
            clave.DefaultCellStyle.BackColor.ToArgb(),
            $"{presetId}: la fila con fondo propio conserva su color literal.");

        DataGridViewRow tipo = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoTipo);
        Assert.AreEqual(Color.Gray.ToArgb(), tipo.DefaultCellStyle.ForeColor.ToArgb(),
            $"{presetId}: la fila oculta conserva su gris semántico.");

        DataGridViewRow descripcion = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoDescripcion);
        Assert.IsTrue(descripcion.DefaultCellStyle.BackColor.IsEmpty,
            $"{presetId}: una fila blanca no recibe un fondo literal pintado a mano.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void AplicarTema_EsIdempotente(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);

        escenario.AplicarTema();
        string primera = escenario.CapturarContratoVisual();

        escenario.AplicarTema();
        string segunda = escenario.CapturarContratoVisual();

        Assert.AreEqual(primera, segunda,
            $"{presetId}: reaplicar el tema debe dejar exactamente el mismo contrato visual.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ReaplicarTema_NoCreaContextosNiEscribeNiAlteraElModelo(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);

        var fabrica = (FactoryContadoraColumnas)escenario.Factory;
        int intentosAntes = fabrica.IntentosDeCreacion;
        string baseAntes = escenario.CapturarBase();
        string modeloAntes = escenario.CapturarModeloColumnas();
        int? proyectoGlobalAntes = escenario.ProyectoGlobalFormato?.Id;

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(intentosAntes, fabrica.IntentosDeCreacion,
            $"{presetId}: el tema no debe crear contextos (lectura ni escritura).");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{presetId}: el tema no debe escribir ni recargar la base.");
        Assert.AreEqual(modeloAntes, escenario.CapturarModeloColumnas(),
            $"{presetId}: el tema no debe sustituir los snapshots del modelo.");
        Assert.AreEqual(proyectoGlobalAntes, escenario.ProyectoGlobalFormato?.Id,
            $"{presetId}: el tema no debe cambiar el proyecto global de formato.");
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{presetId}: el tema no debe dejar cambios pendientes en el contexto compartido.");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados,
            $"{presetId}: el tema no anuncia cambios.");
        Assert.IsFalse(escenario.Dialogo.RequiereRecargaAlCerrar);
        Assert.IsFalse(escenario.Dialogo.RequiereBloqueoParent);
        Assert.IsFalse(escenario.Dialogo.MutacionesBloqueadas);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_ConservaEstadoSeleccionSplitterGeometriaYColumnas(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);

        SplitContainer split = escenario.Split;
        int distanciaOriginal = split.SplitterDistance;
        split.SplitterDistance = Math.Max(split.Panel1MinSize + 1, distanciaOriginal - 40);
        System.Windows.Forms.Application.DoEvents();
        int distanciaDelUsuario = split.SplitterDistance;

        string antes = escenario.CapturarEstadoEstructural();

        escenario.AplicarTemaDosVeces();

        Assert.AreEqual(distanciaDelUsuario, split.SplitterDistance,
            $"{presetId}: el tema no debe resetear el splitter movido por el usuario.");
        Assert.AreEqual(antes, escenario.CapturarEstadoEstructural(),
            $"{presetId}: el tema no debe alterar selección, geometría, columnas, orden, filas, " +
            "formato mostrado, controles habilitados ni banderas.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void SeleccionCambianteYRecarga_ConservanSwatchesPreviewYFilasSemanticas(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset);

        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoTipo, presetId);
        escenario.AplicarTemaDosVeces();
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoTipo, presetId);

        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoDescripcion, presetId);
        escenario.AplicarTemaDosVeces();
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoDescripcion, presetId);

        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoClave, presetId);
        escenario.AplicarTemaDosVeces();
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoClave, presetId);

        AssertarFilasSemanticas(escenario.Grid, presetId);

        // Recarga real: un diálogo nuevo vuelve a cargar desde la base y el
        // tema del constructor no pisa los literales ni las filas semánticas.
        var fabrica = (FactoryContadoraColumnas)escenario.Factory;
        escenario.ReabrirDialogo();
        int intentosTrasRecarga = fabrica.IntentosDeCreacion;

        AssertarFilasSemanticas(escenario.Grid, presetId);
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoTipo, presetId);
        escenario.AplicarTemaDosVeces();
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoTipo, presetId);
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoClave, presetId);
        escenario.AplicarTemaDosVeces();
        AssertarLiteralDeFila(escenario, FormColumnasPersonalizadasTemaEscenario.InternoClave, presetId);

        Assert.AreEqual(intentosTrasRecarga, fabrica.IntentosDeCreacion,
            $"{presetId}: reaplicar el tema tras recargar no debe crear contextos.");
        AssertarFilasSemanticas(escenario.Grid, presetId);
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void ColumnasVacias_PanelFormatoSigueDeshabilitadoTrasElTema(string presetId)
    {
        FormColumnasPersonalizadasTemaEscenario.RequerirTemaDisponible();
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormColumnasPersonalizadasTemaEscenario(preset, sembrarColumnas: false);

        Assert.AreEqual(0, escenario.Grid.Rows.Count,
            $"{presetId}: el proyecto sin columnas no inventa filas.");
        Assert.IsFalse(escenario.PanelFormato.Enabled,
            $"{presetId}: sin columnas el panel de formato está deshabilitado.");

        string antes = escenario.CapturarEstadoEstructural();
        var fabrica = (FactoryContadoraColumnas)escenario.Factory;
        int intentosAntes = fabrica.IntentosDeCreacion;

        escenario.AplicarTemaDosVeces();

        Assert.IsFalse(escenario.PanelFormato.Enabled,
            $"{presetId}: el tema no puede reactivar el panel de formato vacío.");
        Assert.AreEqual(antes, escenario.CapturarEstadoEstructural(),
            $"{presetId}: el tema no altera el estado vacío (selección, geometría, controles).");
        Assert.AreEqual(intentosAntes, fabrica.IntentosDeCreacion,
            $"{presetId}: el tema no crea contextos con la lista vacía.");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados);
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static void AssertarChromeGrid(DataGridView grid, SoproTemaPaleta paleta, string preset)
    {
        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{preset}: el cuerpo del grid usa Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{preset}: las líneas del grid usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{preset}: los encabezados se pintan con el estilo del tema.");
        Assert.IsFalse(grid.RowHeadersVisible,
            $"{preset}: el tema no muestra los encabezados de fila ocultos por diseño.");

        DataGridViewCellStyle encabezados = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.BackColor.ToArgb(),
            $"{preset}: el encabezado de columna usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.ForeColor.ToArgb(),
            $"{preset}: el encabezado de columna usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.SelectionBackColor.ToArgb(),
            $"{preset}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.SelectionForeColor.ToArgb(),
            $"{preset}: el encabezado seleccionado conserva Ink.");
        Assert.AreEqual(
            FormColumnasPersonalizadasTemaEscenario.FirmaFuente(SoproTheme.Fonts.GridHeader),
            FormColumnasPersonalizadasTemaEscenario.FirmaFuente(encabezados.Font),
            $"{preset}: el encabezado usa la tipografía del tema.");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            encabezados.ForeColor, encabezados.BackColor, 4.5,
            $"{preset}: encabezado de columna");
    }

    private static void AssertarBotonDeTema(
        Button boton,
        SoproTemaPaleta paleta,
        string preset,
        bool permitirPrimario)
    {
        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{preset}: '{boton.Name}' conserva el estilo plano del tema.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{preset}: '{boton.Name}' no vuelve al fondo visual nativo.");

        bool primario = boton.BackColor.ToArgb() == paleta.RibbonActive.ToArgb();
        bool secundario = boton.BackColor.ToArgb() == paleta.Surface.ToArgb();

        Assert.IsTrue(primario || secundario,
            $"{preset}: '{boton.Name}' debe usar el relleno de marca o la superficie del tema.");

        if (primario)
        {
            Assert.IsTrue(permitirPrimario,
                $"{preset}: '{boton.Name}' es un comando secundario y no debe ser primario.");
            Assert.AreEqual(paleta.OnBrand.ToArgb(), boton.ForeColor.ToArgb(),
                $"{preset}: texto de '{boton.Name}' sobre marca.");
            Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
                $"{preset}: '{boton.Name}' primario no lleva hairline.");
            Assert.AreEqual(paleta.BrandHover.ToArgb(),
                boton.FlatAppearance.MouseOverBackColor.ToArgb(),
                $"{preset}: hover de '{boton.Name}'.");
            Assert.AreEqual(paleta.RibbonDown.ToArgb(),
                boton.FlatAppearance.MouseDownBackColor.ToArgb(),
                $"{preset}: presionado de '{boton.Name}'.");
        }
        else
        {
            Assert.IsTrue(
                EsAlguno(boton.ForeColor, paleta.Ink2, paleta.Muted, paleta.Error),
                $"{preset}: el texto de '{boton.Name}' usa un rol secundario/neutral del tema.");
            Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
                $"{preset}: '{boton.Name}' conserva su hairline.");
            Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
                boton.FlatAppearance.BorderColor.ToArgb(),
                $"{preset}: borde de '{boton.Name}'.");
            Assert.AreEqual(paleta.HoverBg.ToArgb(),
                boton.FlatAppearance.MouseOverBackColor.ToArgb(),
                $"{preset}: hover de '{boton.Name}'.");
            Assert.AreEqual(paleta.SelBg.ToArgb(),
                boton.FlatAppearance.MouseDownBackColor.ToArgb(),
                $"{preset}: presionado de '{boton.Name}'.");
        }

        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{preset}: texto de '{boton.Name}'");
    }

    private static void AssertarLiteralDeFila(
        FormColumnasPersonalizadasTemaEscenario escenario,
        string nombreInterno,
        string preset)
    {
        DataGridView grid = escenario.Grid;
        FormColumnasPersonalizadasTemaEscenario.SeleccionarFila(grid, nombreInterno);
        DataGridViewRow fila = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(grid, nombreInterno);
        BudgetColumnSnapshot columna = FormColumnasPersonalizadasTemaEscenario.SnapshotDeFila(fila);

        Assert.AreEqual(1, grid.SelectedRows.Count,
            $"{preset}: la selección es de una sola fila.");
        Assert.AreSame(fila, grid.SelectedRows[0],
            $"{preset}: el tema no mueve la selección de '{nombreInterno}'.");

        Assert.AreEqual(ColorTranslator.FromHtml(columna.ColorFondo).ToArgb(),
            escenario.BtnColorFondo.BackColor.ToArgb(),
            $"{preset}: el swatch de fondo de '{nombreInterno}' es literal.");
        Assert.AreEqual(ColorTranslator.FromHtml(columna.ColorFuente).ToArgb(),
            escenario.BtnColorTexto.BackColor.ToArgb(),
            $"{preset}: el swatch de texto de '{nombreInterno}' es literal.");
        Assert.AreEqual(Color.White.ToArgb(), escenario.BtnColorTexto.ForeColor.ToArgb(),
            $"{preset}: el texto del swatch sigue en blanco literal.");

        Assert.AreEqual(ColorTranslator.FromHtml(columna.ColorFondo).ToArgb(),
            escenario.LblPreview.BackColor.ToArgb(),
            $"{preset}: la vista previa usa el fondo literal de '{nombreInterno}'.");
        Assert.AreEqual(ColorTranslator.FromHtml(columna.ColorFuente).ToArgb(),
            escenario.LblPreview.ForeColor.ToArgb(),
            $"{preset}: la vista previa usa el texto literal de '{nombreInterno}'.");

        FontStyle estilo = FontStyle.Regular;
        if (columna.Negrita) estilo |= FontStyle.Bold;
        if (columna.Cursiva) estilo |= FontStyle.Italic;

        AssertarFuente(
            columna.NombreFuente,
            columna.TamanoFuente,
            estilo,
            escenario.LblPreview.Font,
            $"{preset}: fuente de la vista previa de '{nombreInterno}'");

        if (!columna.Visible)
            Assert.AreEqual(Color.Gray.ToArgb(), fila.DefaultCellStyle.ForeColor.ToArgb(),
                $"{preset}: la fila oculta '{nombreInterno}' conserva el gris semántico.");
    }

    private static void AssertarFilasSemanticas(DataGridView grid, string preset)
    {
        DataGridViewRow clave = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoClave);
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasPersonalizadasTemaEscenario.ClaveFondoHex).ToArgb(),
            clave.DefaultCellStyle.BackColor.ToArgb(),
            $"{preset}: la fila con fondo propio conserva su color literal.");

        DataGridViewRow tipo = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoTipo);
        Assert.AreEqual(Color.Gray.ToArgb(), tipo.DefaultCellStyle.ForeColor.ToArgb(),
            $"{preset}: la fila oculta conserva el gris semántico.");
        Assert.IsTrue(tipo.DefaultCellStyle.BackColor.IsEmpty,
            $"{preset}: la fila oculta en blanco no recibe fondo pintado a mano.");

        DataGridViewRow descripcion = FormColumnasPersonalizadasTemaEscenario.FilaPorInterno(
            grid, FormColumnasPersonalizadasTemaEscenario.InternoDescripcion);
        Assert.IsTrue(descripcion.DefaultCellStyle.BackColor.IsEmpty,
            $"{preset}: la fila visible en blanco no recibe fondo pintado a mano.");
    }

    private static void AssertarFuente(
        string nombre,
        float tamano,
        FontStyle estilo,
        Font fuente,
        string contexto)
    {
        Assert.AreEqual(nombre, fuente.Name, $"{contexto}: familia literal.");
        Assert.AreEqual(tamano, fuente.Size, $"{contexto}: tamaño literal.");
        Assert.AreEqual(estilo, fuente.Style, $"{contexto}: estilo literal.");
    }

    private static void AssertarContrasteDeTokens(SoproTemaPaleta paleta, string preset)
    {
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.Surface, 4.5, $"{preset}: tinta sobre Surface");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.Ink2, paleta.Surface, 4.5, $"{preset}: rótulos sobre Surface");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.Surface, 4.5, $"{preset}: texto discreto sobre Surface");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.HeaderBg, 4.5, $"{preset}: encabezado de columna");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HeaderBg, 4.5, $"{preset}: estado sobre HeaderBg");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonActive, 4.5, $"{preset}: primario en reposo");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5, $"{preset}: primario en hover");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5, $"{preset}: primario presionado");
        FormColumnasPersonalizadasTemaEscenario.AssertarContraste(
            paleta.OnSelection, paleta.SelBg, 4.5, $"{preset}: selección de fila");
    }

    private static bool EsAlguno(Color color, params Color[] tokens)
        => tokens.Any(token => token.ToArgb() == color.ToArgb());
}
