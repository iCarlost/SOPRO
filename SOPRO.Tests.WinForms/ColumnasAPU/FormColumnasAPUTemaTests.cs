using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.ColumnasAPU;

/// <summary>
/// Issue #239 — tema de <see cref="FormColumnasAPU"/> sobre el diálogo real en
/// los ocho modos (Matrices, Materiales, Mano de Obra, Herramientas, Maquinaria,
/// Programa de Obra, Programa de Insumos y Financiamiento) y los tres presets
/// (ClaroAzul, Grafito claro y ClaroVerde).
///
/// El tema es SOLO pintura y debe aplicarse tras <c>CargarColumnas</c>. No puede
/// escribir en la base, disparar guardados, alterar el modelo del diálogo
/// (selección, splitter, columnas, orden, filas ni banderas) ni pisar los
/// colores/fuentes literales de la columna que el usuario edita (cuatro
/// swatches y dos vistas previas). La paleta es GLOBAL al proceso: la clase está
/// marcada [DoNotParallelize] y cada escenario restaura el preset al liberar.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormColumnasAPUTemaTests
{
    private static readonly string[] Grupos =
    {
        "grpEncabezado", "grpContenido", "grpPreview",
    };

    private static readonly string[] EtiquetasCampo =
    {
        "lblFuente", "lblTamano", "lblColorFondo", "lblColorTexto",
        "lblFuenteContenido", "lblTamanoContenido", "lblAlineacion",
        "lblColorFondoContenido", "lblColorTextoContenido",
    };

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de Columnas APU construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void Constructor_TrasCargarColumnas_AplicaElTemaSinEscribir(string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormColumnasAPUTemaEscenario(Modo(modoNombre), preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        // Con las ocho tablas sembradas, el constructor no debe guardar nada:
        // ni los helpers de defaults ni el tema.
        Assert.AreEqual(0, escenario.SaveCount,
            $"{modoNombre}/{presetId}: el constructor con datos sembrados no debe escribir.");
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{modoNombre}/{presetId}: el constructor no debe dejar cambios pendientes.");

        Assert.AreEqual(paleta.CenterBg.ToArgb(), escenario.Dialogo.BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: el cuerpo del diálogo queda tematizado al construirse.");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(),
            FormColumnasAPUTemaEscenario.Buscar<Panel>(escenario.Dialogo, "panelTop").BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: la banda del encabezado queda tematizada.");
        Assert.AreEqual(paleta.Surface.ToArgb(), escenario.Grid.BackgroundColor.ToArgb(),
            $"{modoNombre}/{presetId}: el fondo del grid queda tematizado al construirse.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(),
            escenario.Grid.ColumnHeadersDefaultCellStyle.BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: el encabezado del grid queda tematizado al construirse.");

        Assert.AreEqual(escenario.CantidadFilas, escenario.Grid.Rows.Count,
            $"{modoNombre}/{presetId}: CargarColumnas publica exactamente las filas sembradas.");
        Assert.AreEqual(1, escenario.Grid.SelectedRows.Count,
            $"{modoNombre}/{presetId}: la primera columna sigue seleccionada al cargar.");
        Assert.AreEqual(escenario.InternoCustom,
            FormColumnasAPUTemaEscenario.InternoDe(FormColumnasAPUTemaEscenario.TagDeFila(escenario.Grid.SelectedRows[0])),
            $"{modoNombre}/{presetId}: la fila estilizada debe ser la primera seleccionada.");
        Assert.IsTrue(escenario.PanelFormato.Enabled,
            $"{modoNombre}/{presetId}: con columnas el panel de formato está habilitado.");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados,
            $"{modoNombre}/{presetId}: cargar y tematizar no anuncia cambios.");
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void ChromeYContraste_ConCadaPreset_UsanLosTokensDeLaPaleta(string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new FormColumnasAPUTemaEscenario(Modo(modoNombre), preset);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        escenario.AplicarTemaDosVeces();

        Form form = escenario.Dialogo;
        Assert.AreEqual(paleta.CenterBg.ToArgb(), form.BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: el aire de la ventana es CenterBg.");

        var panelTop = FormColumnasAPUTemaEscenario.Buscar<Panel>(form, "panelTop");
        Assert.AreEqual(paleta.HeaderDark.ToArgb(), panelTop.BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: la banda superior usa HeaderDark.");

        var titulo = FormColumnasAPUTemaEscenario.Buscar<Label>(form, "lblTitulo");
        Assert.AreEqual(paleta.OnHeader.ToArgb(), titulo.ForeColor.ToArgb(),
            $"{modoNombre}/{presetId}: el título usa OnHeader.");
        Assert.AreEqual(TituloEsperado(modoNombre), titulo.Text,
            $"{modoNombre}/{presetId}: el tema no cambia el texto del título.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            titulo.ForeColor, paleta.HeaderDark, 4.5, $"{modoNombre}/{presetId}: título sobre HeaderDark");

        var status = FormColumnasAPUTemaEscenario.Buscar<StatusStrip>(form, "statusStrip");
        var lblStatus = FormColumnasAPUTemaEscenario.BuscarStatusLabel(form, "lblStatus");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), status.BackColor.ToArgb(),
            $"{modoNombre}/{presetId}: la barra de estado usa HeaderBg.");
        Assert.AreEqual(paleta.Muted.ToArgb(), lblStatus.ForeColor.ToArgb(),
            $"{modoNombre}/{presetId}: el texto de estado usa Muted.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            lblStatus.ForeColor, paleta.HeaderBg, 4.5, $"{modoNombre}/{presetId}: estado sobre HeaderBg");

        Assert.IsTrue(
            EsAlguno(escenario.PanelFormato.BackColor, paleta.Surface, paleta.CenterBg, Color.Transparent),
            $"{modoNombre}/{presetId}: el panel de formato se apoya en una superficie del tema.");

        var seleccionada = FormColumnasAPUTemaEscenario.Buscar<Label>(form, "lblColumnaSeleccionada");
        Assert.IsTrue(
            EsAlguno(seleccionada.ForeColor, paleta.Brand, paleta.BrandMd, paleta.Ink, paleta.Ink2, paleta.Muted),
            $"{modoNombre}/{presetId}: 'Formato de: …' usa un rol de texto del tema.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            seleccionada.ForeColor,
            FormColumnasAPUTemaEscenario.FondoEfectivo(seleccionada),
            4.5,
            $"{modoNombre}/{presetId}: columna seleccionada");

        foreach (string nombre in Grupos)
        {
            var grupo = FormColumnasAPUTemaEscenario.Buscar<GroupBox>(form, nombre);
            Assert.IsTrue(
                EsAlguno(grupo.BackColor, paleta.Surface, paleta.CenterBg, Color.Transparent),
                $"{modoNombre}/{presetId}: la tarjeta '{nombre}' usa una superficie del tema.");
            Assert.IsTrue(
                EsAlguno(grupo.ForeColor, paleta.Ink, paleta.Ink2, SystemColors.ControlText),
                $"{modoNombre}/{presetId}: el rótulo de '{nombre}' usa tinta legible.");
            FormColumnasAPUTemaEscenario.AssertarContraste(
                grupo.ForeColor,
                FormColumnasAPUTemaEscenario.FondoEfectivo(grupo),
                4.5,
                $"{modoNombre}/{presetId}: rótulo de '{nombre}'");
        }

        foreach (string nombre in EtiquetasCampo)
        {
            var etiqueta = FormColumnasAPUTemaEscenario.Buscar<Label>(form, nombre);
            Assert.IsTrue(
                EsAlguno(etiqueta.ForeColor, paleta.Ink2, paleta.Muted, SystemColors.ControlText),
                $"{modoNombre}/{presetId}: el rótulo '{nombre}' usa un token secundario.");
            FormColumnasAPUTemaEscenario.AssertarContraste(
                etiqueta.ForeColor,
                FormColumnasAPUTemaEscenario.FondoEfectivo(etiqueta),
                4.5,
                $"{modoNombre}/{presetId}: rótulo '{nombre}'");
        }

        foreach (string nombre in new[] { "cboFuente", "cboFuenteContenido", "cboAlineacion" })
        {
            var combo = FormColumnasAPUTemaEscenario.Buscar<ComboBox>(form, nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), combo.BackColor.ToArgb(),
                $"{modoNombre}/{presetId}: el selector '{nombre}' usa Surface.");
            Assert.IsTrue(EsAlguno(combo.ForeColor, paleta.Ink, paleta.Ink2),
                $"{modoNombre}/{presetId}: el texto del selector '{nombre}' usa tinta del tema.");
            FormColumnasAPUTemaEscenario.AssertarContraste(
                combo.ForeColor, combo.BackColor, 4.5, $"{modoNombre}/{presetId}: selector '{nombre}'");
        }

        foreach (string nombre in new[] { "nudTamaño", "nudTamañoContenido" })
        {
            var tamano = FormColumnasAPUTemaEscenario.Buscar<NumericUpDown>(form, nombre);
            Assert.AreEqual(paleta.Surface.ToArgb(), tamano.BackColor.ToArgb(),
                $"{modoNombre}/{presetId}: el editor '{nombre}' usa Surface.");
            Assert.AreEqual(paleta.Ink.ToArgb(), tamano.ForeColor.ToArgb(),
                $"{modoNombre}/{presetId}: el editor '{nombre}' usa Ink.");
            Assert.IsTrue(tamano.Controls.Count > 0,
                $"{modoNombre}/{presetId}: el editor '{nombre}' expone su superficie interna.");
            Assert.AreEqual(paleta.Surface.ToArgb(), tamano.Controls[0].BackColor.ToArgb(),
                $"{modoNombre}/{presetId}: los botones de '{nombre}' usan Surface.");
            FormColumnasAPUTemaEscenario.AssertarContraste(
                tamano.ForeColor, tamano.BackColor, 4.5, $"{modoNombre}/{presetId}: editor '{nombre}'");
        }

        var negrita = FormColumnasAPUTemaEscenario.Buscar<CheckBox>(form, "chkNegrita");
        Assert.IsTrue(EsAlguno(negrita.ForeColor, paleta.Ink, paleta.Ink2, paleta.Muted),
            $"{modoNombre}/{presetId}: el texto de 'Negrita' usa un rol de tinta del tema.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            negrita.ForeColor,
            FormColumnasAPUTemaEscenario.FondoEfectivo(negrita),
            4.5,
            $"{modoNombre}/{presetId}: casilla Negrita");

        AssertarChromeGrid(escenario.Grid, paleta, modoNombre, presetId);

        var panelButtons = FormColumnasAPUTemaEscenario.Buscar<Panel>(form, "panelButtons");
        Assert.IsTrue(
            EsAlguno(panelButtons.BackColor, paleta.SecondaryBg, paleta.Surface, paleta.CenterBg),
            $"{modoNombre}/{presetId}: la banda de botones usa una superficie del tema.");

        var cerrar = FormColumnasAPUTemaEscenario.Buscar<Button>(form, "btnCerrar");
        var restaurar = FormColumnasAPUTemaEscenario.Buscar<Button>(form, "btnRestaurar");
        AssertarBotonDeTema(cerrar, paleta, modoNombre, presetId, permitirPrimario: true);
        AssertarBotonDeTema(restaurar, paleta, modoNombre, presetId, permitirPrimario: false);

        // Swatches y vistas previas de la fila seleccionada: literales del
        // usuario, nunca tokens del tema.
        AssertarFormatoLiteral(
            escenario,
            escenario.InternoCustom!,
            FormColumnasAPUTemaEscenario.CustomFondoHex,
            FormColumnasAPUTemaEscenario.CustomTextoHex,
            FormColumnasAPUTemaEscenario.CustomFuente,
            FormColumnasAPUTemaEscenario.CustomTamano,
            negrita: true,
            contexto: $"{modoNombre}/{presetId}");

        AssertarContrasteDeTokens(paleta, modoNombre, presetId);
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void AplicarTema_EsIdempotente(string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        using var escenario = new FormColumnasAPUTemaEscenario(Modo(modoNombre), Preset(presetId));

        escenario.AplicarTema();
        string primera = escenario.CapturarContratoVisual();

        escenario.AplicarTema();
        string segunda = escenario.CapturarContratoVisual();

        Assert.AreEqual(primera, segunda,
            $"{modoNombre}/{presetId}: reaplicar el tema debe dejar exactamente el mismo contrato visual.");
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void Tema_NoEscribeNiAlteraModeloSeleccionNiPendienteAislado(string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        using var escenario = new FormColumnasAPUTemaEscenario(
            Modo(modoNombre), Preset(presetId), construirDialogo: false);

        // Entidad no relacionada con las columnas, en estado Modified y sin
        // guardar: el constructor, el tema y la selección no pueden tocarla.
        escenario.PrepararPendienteAislado();
        string descripcionAntes = escenario.LeerDescripcionProyecto()!;
        Assert.AreEqual(escenario.DescripcionPendienteAnterior, descripcionAntes,
            $"{modoNombre}/{presetId}: el escenario parte de la descripción persistida intacta.");
        string baseAntes = escenario.CapturarBase();

        escenario.AbrirDialogo();
        Assert.AreEqual(0, escenario.SaveCount,
            $"{modoNombre}/{presetId}: con datos sembrados el constructor no debe guardar.");

        escenario.SeleccionarFila(escenario.InternoCustom!);
        string modeloAntes = escenario.CapturarModeloColumnas();
        string estructuraAntes = escenario.CapturarEstadoEstructural();

        escenario.SeleccionarFila(escenario.InternoOculta!);
        escenario.SeleccionarFila(escenario.InternoBlanca!);
        escenario.AplicarTemaDosVeces();
        escenario.SeleccionarFila(escenario.InternoCustom!);

        Assert.AreEqual(0, escenario.SaveCount,
            $"{modoNombre}/{presetId}: constructor, tema y selección no deben disparar SaveChanges.");
        Assert.AreEqual(baseAntes, escenario.CapturarBase(),
            $"{modoNombre}/{presetId}: el tema no debe escribir ni recargar la base.");
        Assert.AreEqual(modeloAntes, escenario.CapturarModeloColumnas(),
            $"{modoNombre}/{presetId}: el tema no debe sustituir ni mutar el modelo del grid.");
        Assert.AreEqual(estructuraAntes, escenario.CapturarEstadoEstructural(),
            $"{modoNombre}/{presetId}: el tema no debe alterar selección, orden, anchos, visibilidad, " +
            "layout, valores de controles ni banderas.");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados,
            $"{modoNombre}/{presetId}: el tema no anuncia cambios.");

        Assert.AreEqual(EntityState.Modified, escenario.EstadoPendiente,
            $"{modoNombre}/{presetId}: la entidad ajena debe seguir Modified.");
        Assert.AreEqual(descripcionAntes, escenario.LeerDescripcionProyecto(),
            $"{modoNombre}/{presetId}: la entidad ajena no debe persistirse.");
        Assert.IsTrue(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{modoNombre}/{presetId}: el cambio ajeno sigue pendiente.");
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void SwatchesYPreviews_ConservanColoresYFuentesLiteralesIncluidasFilasSemanticas(
        string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        using var escenario = new FormColumnasAPUTemaEscenario(Modo(modoNombre), Preset(presetId));

        escenario.AplicarTemaDosVeces();

        AssertarFormatoLiteral(
            escenario,
            escenario.InternoCustom!,
            FormColumnasAPUTemaEscenario.CustomFondoHex,
            FormColumnasAPUTemaEscenario.CustomTextoHex,
            FormColumnasAPUTemaEscenario.CustomFuente,
            FormColumnasAPUTemaEscenario.CustomTamano,
            negrita: true,
            contexto: $"{modoNombre}/{presetId}");

        AssertarFormatoLiteral(
            escenario,
            escenario.InternoBlanca!,
            FormColumnasAPUTemaEscenario.BlancaFondoHex,
            FormColumnasAPUTemaEscenario.BlancaTextoHex,
            FormColumnasAPUTemaEscenario.BlancaFuente,
            FormColumnasAPUTemaEscenario.BlancaTamano,
            negrita: false,
            contexto: $"{modoNombre}/{presetId}");

        AssertarFormatoLiteral(
            escenario,
            escenario.InternoOculta!,
            FormColumnasAPUTemaEscenario.OcultaFondoHex,
            FormColumnasAPUTemaEscenario.OcultaTextoHex,
            FormColumnasAPUTemaEscenario.OcultaFuente,
            FormColumnasAPUTemaEscenario.OcultaTamano,
            negrita: false,
            contexto: $"{modoNombre}/{presetId}");

        AssertarFilasSemanticas(escenario, modoNombre, presetId);

        // Recarga real: un diálogo nuevo vuelve a leer de la base y el tema del
        // constructor no pisa los literales ni las filas semánticas.
        escenario.ReabrirDialogo();
        escenario.AplicarTemaDosVeces();

        AssertarFormatoLiteral(
            escenario,
            escenario.InternoCustom!,
            FormColumnasAPUTemaEscenario.CustomFondoHex,
            FormColumnasAPUTemaEscenario.CustomTextoHex,
            FormColumnasAPUTemaEscenario.CustomFuente,
            FormColumnasAPUTemaEscenario.CustomTamano,
            negrita: true,
            contexto: $"{modoNombre}/{presetId} tras recarga");

        AssertarFilasSemanticas(escenario, modoNombre, presetId);
    }

    [TestMethod]
    [DataRow("Matrices", "claro-azul")]
    [DataRow("Matrices", "grafito")]
    [DataRow("Matrices", "claro-verde")]
    [DataRow("Materiales", "claro-azul")]
    [DataRow("Materiales", "grafito")]
    [DataRow("Materiales", "claro-verde")]
    [DataRow("ManoObra", "claro-azul")]
    [DataRow("ManoObra", "grafito")]
    [DataRow("ManoObra", "claro-verde")]
    [DataRow("Herramientas", "claro-azul")]
    [DataRow("Herramientas", "grafito")]
    [DataRow("Herramientas", "claro-verde")]
    [DataRow("Maquinaria", "claro-azul")]
    [DataRow("Maquinaria", "grafito")]
    [DataRow("Maquinaria", "claro-verde")]
    [DataRow("ProgramaObra", "claro-azul")]
    [DataRow("ProgramaObra", "grafito")]
    [DataRow("ProgramaObra", "claro-verde")]
    [DataRow("ProgramaInsumos", "claro-azul")]
    [DataRow("ProgramaInsumos", "grafito")]
    [DataRow("ProgramaInsumos", "claro-verde")]
    [DataRow("Financiamiento", "claro-azul")]
    [DataRow("Financiamiento", "grafito")]
    [DataRow("Financiamiento", "claro-verde")]
    public void EdicionReal_GuardaUnaVezYElTemaYLaRecargaNoGuardanDeNuevo(string modoNombre, string presetId)
    {
        FormColumnasAPUTemaEscenario.RequerirTemaDisponible();
        using var escenario = new FormColumnasAPUTemaEscenario(Modo(modoNombre), Preset(presetId));

        // Sin cambios ajenos aislados: la única escritura medible es la edición.
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{modoNombre}/{presetId}: no debe haber cambios ajenos antes de editar.");
        Assert.AreEqual(0, escenario.SaveCount,
            $"{modoNombre}/{presetId}: el constructor con datos sembrados no guarda.");

        escenario.SeleccionarFila(escenario.InternoCustom!);
        string baseAntes = escenario.CapturarBase();

        // Edición real: cambiar el tamaño de contenido dispara el handler del
        // producto y su SaveChanges (exactamente uno).
        decimal nuevoTamano = (decimal)FormColumnasAPUTemaEscenario.CustomTamano - 1m;
        escenario.NudTamanoContenido.Value = nuevoTamano;

        Assert.AreEqual(1, escenario.SaveCount,
            $"{modoNombre}/{presetId}: una edición real debe guardar una sola vez.");
        Assert.IsTrue(escenario.Dialogo.CambiosRealizados,
            $"{modoNombre}/{presetId}: la edición real anuncia cambios.");
        string baseEditada = escenario.CapturarBase();
        Assert.AreNotEqual(baseAntes, baseEditada,
            $"{modoNombre}/{presetId}: la edición real debe persistir el nuevo tamaño.");

        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(1, escenario.SaveCount,
            $"{modoNombre}/{presetId}: el tema no debe guardar de nuevo.");
        Assert.AreEqual(baseEditada, escenario.CapturarBase(),
            $"{modoNombre}/{presetId}: el tema no debe volver a escribir la base.");

        escenario.ReabrirDialogo();
        Assert.AreEqual(1, escenario.SaveCount,
            $"{modoNombre}/{presetId}: recargar con datos sembrados no debe guardar.");
        escenario.AplicarTemaDosVeces();
        Assert.AreEqual(1, escenario.SaveCount,
            $"{modoNombre}/{presetId}: el tema tras recargar no debe guardar.");
        Assert.AreEqual(baseEditada, escenario.CapturarBase(),
            $"{modoNombre}/{presetId}: ni el tema ni la recarga alteran la base editada.");
    }

    [TestMethod]
    [DataRow("Matrices", 7, 1)]
    [DataRow("Materiales", 5, 1)]
    [DataRow("ManoObra", 7, 1)]
    [DataRow("Herramientas", 5, 1)]
    [DataRow("Maquinaria", 7, 1)]
    [DataRow("ProgramaObra", 14, 1)]
    [DataRow("ProgramaInsumos", 0, 0)]
    [DataRow("Financiamiento", 15, 1)]
    public void BaseVacia_CaracterizaLaSiembraRealDelConstructor(
        string modoNombre, int filasEsperadas, int guardadosEsperados)
    {
        // Sin tema: este test documenta la línea base real del constructor.
        using var escenario = new FormColumnasAPUTemaEscenario(
            Modo(modoNombre), SoproTemaPreset.ClaroAzul, sembrarColumnas: false);

        Assert.AreEqual(guardadosEsperados, escenario.SaveCount,
            $"{modoNombre}: el constructor vacío guarda exactamente {guardadosEsperados} vez/veces.");
        Assert.AreEqual(filasEsperadas, escenario.Grid.Rows.Count,
            $"{modoNombre}: el constructor publica {filasEsperadas} columna(s) predeterminada(s).");
        Assert.AreEqual(filasEsperadas, escenario.FilasDelModo().Count,
            $"{modoNombre}: la base queda con {filasEsperadas} columna(s).");
        Assert.IsFalse(escenario.Dialogo.CambiosRealizados,
            $"{modoNombre}: la siembra de defaults no anuncia cambios de usuario.");
        Assert.IsFalse(escenario.Contexto.ChangeTracker.HasChanges(),
            $"{modoNombre}: tras la siembra no quedan cambios pendientes.");

        if (filasEsperadas == 0)
        {
            Assert.AreEqual(FormColumnasAPU.ModoColumnas.ProgramaInsumos, escenario.Modo,
                "El único modo sin siembra de defaults debe ser ProgramaInsumos.");
            Assert.IsFalse(escenario.PanelFormato.Enabled,
                $"{modoNombre}: sin columnas el panel de formato queda deshabilitado.");
        }
        else
        {
            Assert.IsTrue(escenario.PanelFormato.Enabled,
                $"{modoNombre}: con columnas sembradas el panel de formato queda habilitado.");
            Assert.AreEqual(1, escenario.Grid.SelectedRows.Count,
                $"{modoNombre}: la primera columna queda seleccionada.");
        }
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static FormColumnasAPU.ModoColumnas Modo(string nombre)
        => Enum.Parse<FormColumnasAPU.ModoColumnas>(nombre, ignoreCase: false);

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return preset;
    }

    private static string TituloEsperado(string modo)
        => modo switch
        {
            "Matrices" => "Configuración de columnas - Matrices",
            "Materiales" => "Configuración de columnas - Materiales",
            "ManoObra" => "Configuración de columnas - Mano de Obra",
            "Herramientas" => "Configuración de columnas - Herramientas",
            "Maquinaria" => "Configuración de columnas - Maquinaria",
            "ProgramaObra" => "Configuración de columnas - Programa de Obra",
            "ProgramaInsumos" => "Configuración de columnas - Programa de Insumos",
            "Financiamiento" => "Configuración de columnas - Financiamiento",
            _ => throw new ArgumentOutOfRangeException(nameof(modo), modo, null),
        };

    private static void AssertarChromeGrid(
        DataGridView grid, SoproTemaPaleta paleta, string modo, string preset)
    {
        string contexto = $"{modo}/{preset}";

        Assert.AreEqual(paleta.Surface.ToArgb(), grid.BackgroundColor.ToArgb(),
            $"{contexto}: el cuerpo del grid usa Surface.");
        Assert.AreEqual(paleta.GridLine.ToArgb(), grid.GridColor.ToArgb(),
            $"{contexto}: las líneas del grid usan GridLine.");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{contexto}: los encabezados se pintan con el estilo del tema.");
        Assert.IsFalse(grid.RowHeadersVisible,
            $"{contexto}: el tema no muestra los encabezados de fila ocultos por diseño.");

        DataGridViewCellStyle encabezados = grid.ColumnHeadersDefaultCellStyle;
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.BackColor.ToArgb(),
            $"{contexto}: el encabezado de columna usa HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.ForeColor.ToArgb(),
            $"{contexto}: el encabezado de columna usa Ink.");
        Assert.AreEqual(paleta.HeaderBg.ToArgb(), encabezados.SelectionBackColor.ToArgb(),
            $"{contexto}: el encabezado seleccionado conserva HeaderBg.");
        Assert.AreEqual(paleta.Ink.ToArgb(), encabezados.SelectionForeColor.ToArgb(),
            $"{contexto}: el encabezado seleccionado conserva Ink.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            encabezados.ForeColor, encabezados.BackColor, 4.5,
            $"{contexto}: encabezado de columna");

        DataGridViewCellStyle cuerpo = grid.DefaultCellStyle;
        Assert.AreEqual(paleta.SelBg.ToArgb(), cuerpo.SelectionBackColor.ToArgb(),
            $"{contexto}: la selección de fila usa SelBg.");
        Assert.AreEqual(paleta.OnSelection.ToArgb(), cuerpo.SelectionForeColor.ToArgb(),
            $"{contexto}: la selección de fila usa OnSelection.");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            cuerpo.SelectionForeColor, cuerpo.SelectionBackColor, 4.5,
            $"{contexto}: selección de fila");
    }

    private static void AssertarBotonDeTema(
        Button boton,
        SoproTemaPaleta paleta,
        string modo,
        string preset,
        bool permitirPrimario)
    {
        string contexto = $"{modo}/{preset}";

        Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle,
            $"{contexto}: '{boton.Name}' conserva el estilo plano del tema.");
        Assert.IsFalse(boton.UseVisualStyleBackColor,
            $"{contexto}: '{boton.Name}' no vuelve al fondo visual nativo.");

        bool primario = boton.BackColor.ToArgb() == paleta.RibbonActive.ToArgb();
        bool secundario = boton.BackColor.ToArgb() == paleta.Surface.ToArgb();

        Assert.IsTrue(primario || secundario,
            $"{contexto}: '{boton.Name}' debe usar el relleno de marca o la superficie del tema.");

        if (primario)
        {
            Assert.IsTrue(permitirPrimario,
                $"{contexto}: '{boton.Name}' es un comando secundario y no debe ser primario.");
            Assert.AreEqual(paleta.OnBrand.ToArgb(), boton.ForeColor.ToArgb(),
                $"{contexto}: texto de '{boton.Name}' sobre marca.");
            Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
                $"{contexto}: '{boton.Name}' primario no lleva hairline.");
            Assert.AreEqual(paleta.BrandHover.ToArgb(),
                boton.FlatAppearance.MouseOverBackColor.ToArgb(),
                $"{contexto}: hover de '{boton.Name}'.");
            Assert.AreEqual(paleta.RibbonDown.ToArgb(),
                boton.FlatAppearance.MouseDownBackColor.ToArgb(),
                $"{contexto}: presionado de '{boton.Name}'.");
        }
        else
        {
            Assert.IsTrue(
                EsAlguno(boton.ForeColor, paleta.Ink2, paleta.Muted, paleta.Error),
                $"{contexto}: el texto de '{boton.Name}' usa un rol secundario/neutral del tema.");
            Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
                $"{contexto}: '{boton.Name}' conserva su hairline.");
            Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
                boton.FlatAppearance.BorderColor.ToArgb(),
                $"{contexto}: borde de '{boton.Name}'.");
            Assert.AreEqual(paleta.HoverBg.ToArgb(),
                boton.FlatAppearance.MouseOverBackColor.ToArgb(),
                $"{contexto}: hover de '{boton.Name}'.");
            Assert.AreEqual(paleta.SelBg.ToArgb(),
                boton.FlatAppearance.MouseDownBackColor.ToArgb(),
                $"{contexto}: presionado de '{boton.Name}'.");
        }

        FormColumnasAPUTemaEscenario.AssertarContraste(
            boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: texto de '{boton.Name}'");
    }

    private static void AssertarFormatoLiteral(
        FormColumnasAPUTemaEscenario escenario,
        string nombreInterno,
        string fondoHex,
        string textoHex,
        string fuente,
        float tamano,
        bool negrita,
        string contexto)
    {
        escenario.SeleccionarFila(nombreInterno);

        Color fondo = ColorTranslator.FromHtml(fondoHex);
        Color texto = ColorTranslator.FromHtml(textoHex);

        Assert.AreEqual(1, escenario.Grid.SelectedRows.Count,
            $"{contexto}: la selección es de una sola fila ('{nombreInterno}').");

        Assert.AreEqual(fondo.ToArgb(), escenario.BtnColorFondo.BackColor.ToArgb(),
            $"{contexto}: el swatch de fondo del encabezado es literal ('{nombreInterno}').");
        Assert.AreEqual(fondo.ToArgb(), escenario.BtnColorFondoContenido.BackColor.ToArgb(),
            $"{contexto}: el swatch de fondo del contenido es literal ('{nombreInterno}').");
        Assert.AreEqual(texto.ToArgb(), escenario.BtnColorTexto.BackColor.ToArgb(),
            $"{contexto}: el swatch de texto del encabezado es literal ('{nombreInterno}').");
        Assert.AreEqual(texto.ToArgb(), escenario.BtnColorTextoContenido.BackColor.ToArgb(),
            $"{contexto}: el swatch de texto del contenido es literal ('{nombreInterno}').");

        FontStyle estilo = negrita ? FontStyle.Bold : FontStyle.Regular;
        AssertarFuente(fuente, tamano, estilo, escenario.LblPreviewEnc.Font,
            $"{contexto}: fuente de la vista previa del encabezado ('{nombreInterno}')");
        AssertarFuente(fuente, tamano, estilo, escenario.LblPreviewCon.Font,
            $"{contexto}: fuente de la vista previa del contenido ('{nombreInterno}')");

        Assert.AreEqual(fondo.ToArgb(), escenario.LblPreviewEnc.BackColor.ToArgb(),
            $"{contexto}: fondo literal de la vista previa del encabezado ('{nombreInterno}').");
        Assert.AreEqual(fondo.ToArgb(), escenario.LblPreviewCon.BackColor.ToArgb(),
            $"{contexto}: fondo literal de la vista previa del contenido ('{nombreInterno}').");
        Assert.AreEqual(texto.ToArgb(), escenario.LblPreviewEnc.ForeColor.ToArgb(),
            $"{contexto}: texto literal de la vista previa del encabezado ('{nombreInterno}').");
        Assert.AreEqual(texto.ToArgb(), escenario.LblPreviewCon.ForeColor.ToArgb(),
            $"{contexto}: texto literal de la vista previa del contenido ('{nombreInterno}').");
    }

    private static void AssertarFilasSemanticas(
        FormColumnasAPUTemaEscenario escenario, string modo, string preset)
    {
        string contexto = $"{modo}/{preset}";
        DataGridView grid = escenario.Grid;

        DataGridViewRow custom = FormColumnasAPUTemaEscenario.FilaPorInterno(
            grid, escenario.InternoCustom!);
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasAPUTemaEscenario.CustomFondoHex).ToArgb(),
            custom.DefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: la fila con fondo propio conserva su color literal.");

        DataGridViewRow oculta = FormColumnasAPUTemaEscenario.FilaPorInterno(
            grid, escenario.InternoOculta!);
        Assert.AreEqual(Color.Gray.ToArgb(), oculta.DefaultCellStyle.ForeColor.ToArgb(),
            $"{contexto}: la fila oculta conserva el gris semántico.");
        Assert.AreEqual(ColorTranslator.FromHtml(FormColumnasAPUTemaEscenario.OcultaFondoHex).ToArgb(),
            oculta.DefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: la fila oculta con color propio conserva su fondo literal.");

        DataGridViewRow blanca = FormColumnasAPUTemaEscenario.FilaPorInterno(
            grid, escenario.InternoBlanca!);
        Assert.IsTrue(blanca.DefaultCellStyle.BackColor.IsEmpty,
            $"{contexto}: una fila blanca no recibe un fondo literal pintado a mano.");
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

    private static void AssertarContrasteDeTokens(
        SoproTemaPaleta paleta, string modo, string preset)
    {
        string contexto = $"{modo}/{preset}";

        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.Surface, 4.5, $"{contexto}: tinta sobre Surface");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.Ink2, paleta.Surface, 4.5, $"{contexto}: rótulos sobre Surface");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.Surface, 4.5, $"{contexto}: texto discreto sobre Surface");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.Ink, paleta.HeaderBg, 4.5, $"{contexto}: encabezado de columna");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.Muted, paleta.HeaderBg, 4.5, $"{contexto}: estado sobre HeaderBg");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonActive, 4.5, $"{contexto}: primario en reposo");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.BrandHover, 4.5, $"{contexto}: primario en hover");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.OnBrand, paleta.RibbonDown, 4.5, $"{contexto}: primario presionado");
        FormColumnasAPUTemaEscenario.AssertarContraste(
            paleta.OnSelection, paleta.SelBg, 4.5, $"{contexto}: selección de fila");
    }

    private static bool EsAlguno(Color color, params Color[] tokens)
        => tokens.Any(token => token.ToArgb() == color.ToArgb());
}
