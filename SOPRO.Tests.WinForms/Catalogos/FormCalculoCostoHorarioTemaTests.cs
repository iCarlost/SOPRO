using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Issue #253 — tema de <c>FormCalculoCostoHorario</c> sobre el formulario REAL
/// en Azul claro, Grafito claro y Verde claro, y en los tres escenarios
/// funcionales del diálogo: sin vínculo, con vínculo válido a
/// combustible/lubricante/operador del mismo proyecto y con IDs de vínculo no
/// disponibles. Se construye el formulario y se reaplica el tema dos veces,
/// pero NUNCA se muestra, se hace clic, se estima, se vincula, se cancela ni se
/// guarda: los botones de vínculo/estimación abren diálogos modales y no se
/// abren en tests.
///
/// Jerarquía visual exigida por la issue: fórmulas <c>Muted</c>, datos
/// <c>Ink</c>/<c>Ink2</c>, resultados y totales <c>Brand</c>; Guardar es la
/// única acción primaria y Cancelar/Restaurar/Estimar/los seis controles
/// runtime de vínculo son secundarios. Los montos no usan los acentos de
/// éxito/advertencia. Se verifican umbrales WCAG AA: 4.5:1 para texto normal y
/// 3.0:1 sólo para negritas genuinamente grandes.
///
/// LÍMITES EXPLÍCITOS: la franja nativa de las pestañas y el cromo de los
/// controles deshabilitados (NUDs y botones "Quitar" inactivos) los pinta
/// Windows; no se asertan colores de esos píxeles ni se usa owner-draw. El
/// cuerpo de cada <see cref="TabPage"/> sí se valida.
///
/// La paleta es GLOBAL al proceso: la clase está marcada [DoNotParallelize] y
/// cada escenario restaura el preset previo en su Dispose.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y construye formularios reales.
public class FormCalculoCostoHorarioTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            ApartmentState.STA,
            Thread.CurrentThread.GetApartmentState(),
            "Los tests de tema de costo horario construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", "sin-vinculo")]
    [DataRow("claro-azul", "vinculo-valido")]
    [DataRow("claro-azul", "vinculo-no-disponible")]
    [DataRow("grafito", "sin-vinculo")]
    [DataRow("grafito", "vinculo-valido")]
    [DataRow("grafito", "vinculo-no-disponible")]
    [DataRow("claro-verde", "sin-vinculo")]
    [DataRow("claro-verde", "vinculo-valido")]
    [DataRow("claro-verde", "vinculo-no-disponible")]
    public void Constructor_AplicaTemaAlChromeYAPaginas(string presetId, string escenarioId)
    {
        FormCalculoCostoHorarioTemaEscenario.RequerirTemaDisponible();
        (SoproTemaPreset preset, EscenarioVinculoCostoHorario escenario) = Resolver(presetId, escenarioId);
        using var escenarioForm = new FormCalculoCostoHorarioTemaEscenario(preset, escenario);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{escenarioId}";

        // Cuerpo y chrome de encabezado.
        AssertarColor(paleta.CenterBg, escenarioForm.Form.BackColor, $"{contexto}: fondo del formulario");
        AssertarColor(paleta.HeaderDark, escenarioForm.Buscar("panelTop").BackColor, $"{contexto}: banda del encabezado");

        var titulo = (Label)escenarioForm.Buscar("lblTitulo");
        AssertarColor(paleta.OnHeader, titulo.ForeColor, $"{contexto}: título del encabezado");
        AssertarContrasteEtiqueta(titulo, paleta.HeaderDark, $"{contexto}: título sobre HeaderDark");

        // Banda informativa y pie.
        AssertarColor(paleta.SecondaryBg, escenarioForm.Buscar("panelInfo").BackColor, $"{contexto}: banda informativa");
        foreach (string nombre in new[] { "label1", "label2", "label3", "label4" })
        {
            var rotulo = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink2, rotulo.ForeColor, $"{contexto}: rótulo '{nombre}' de la banda informativa");
            AssertarContrasteEtiqueta(rotulo, paleta.SecondaryBg, $"{contexto}: '{nombre}' sobre SecondaryBg");
        }

        foreach (string nombre in new[] { "lblClaveVal", "lblDescVal", "lblPotenciaVal", "lblCombVal" })
        {
            var valor = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink, valor.ForeColor, $"{contexto}: dato '{nombre}' de la banda informativa");
            AssertarContrasteEtiqueta(valor, paleta.SecondaryBg, $"{contexto}: '{nombre}' sobre SecondaryBg");
        }

        AssertarColor(paleta.SecondaryBg, escenarioForm.Buscar("panelBottom").BackColor, $"{contexto}: barra inferior");
        var textoTotal = (Label)escenarioForm.Buscar("lblTextoTotal");
        AssertarColor(paleta.Ink, textoTotal.ForeColor, $"{contexto}: rótulo del total inferior");
        AssertarContrasteEtiqueta(textoTotal, paleta.SecondaryBg, $"{contexto}: rótulo del total sobre SecondaryBg");

        var costoTotal = (Label)escenarioForm.Buscar("lblCostoTotal");
        AssertarColor(paleta.Brand, costoTotal.ForeColor, $"{contexto}: total inferior");
        AssertarContrasteEtiqueta(costoTotal, paleta.SecondaryBg, $"{contexto}: total inferior sobre SecondaryBg");

        // Las cuatro páginas: cuerpo tematizado; la franja de pestañas queda
        // nativa (sin owner-draw) y no se aserta.
        foreach (string nombre in new[] { "tabResumen", "tabCargosFijos", "tabConsumos", "tabOperacion" })
        {
            var pagina = (TabPage)escenarioForm.Buscar(nombre);
            Assert.IsFalse(pagina.UseVisualStyleBackColor,
                $"{contexto}: '{nombre}' debe desactivar el fondo visual del sistema.");
            AssertarColor(paleta.Surface, pagina.BackColor, $"{contexto}: cuerpo de '{nombre}'");
        }

        AssertarColor(paleta.Surface, escenarioForm.Buscar("panelResumen").BackColor,
            $"{contexto}: panel del resumen");
        Assert.AreEqual(TabDrawMode.Normal, ((TabControl)escenarioForm.Buscar("tabControl")).DrawMode,
            $"{contexto}: sin owner-draw, la franja de pestañas la dibuja el sistema.");

        // Grupos: superficie; los de totales acentúan su rótulo con la marca.
        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.Grupos)
        {
            var grupo = (GroupBox)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Surface, grupo.BackColor, $"{contexto}: tarjeta '{nombre}'");

            bool esTotal = nombre is "grpTotalCF" or "grpTotalCon";
            AssertarColor(esTotal ? paleta.Brand : paleta.Ink2, grupo.ForeColor,
                $"{contexto}: rótulo de '{nombre}'");
            AssertarContrasteEtiqueta(grupo.Font, grupo.ForeColor, paleta.Surface,
                $"{contexto}: rótulo de '{nombre}' sobre Surface");
        }

        Assert.IsFalse(escenarioForm.Form.Visible, $"{contexto}: el formulario no se muestra.");
        Assert.IsFalse(escenarioForm.Form.IsDisposed, $"{contexto}: el formulario queda vivo.");
    }

    [TestMethod]
    [DataRow("claro-azul", "sin-vinculo")]
    [DataRow("claro-azul", "vinculo-valido")]
    [DataRow("claro-azul", "vinculo-no-disponible")]
    [DataRow("grafito", "sin-vinculo")]
    [DataRow("grafito", "vinculo-valido")]
    [DataRow("grafito", "vinculo-no-disponible")]
    [DataRow("claro-verde", "sin-vinculo")]
    [DataRow("claro-verde", "vinculo-valido")]
    [DataRow("claro-verde", "vinculo-no-disponible")]
    public void EtiquetasYResultados_UsanLaJerarquiaDeTokens(string presetId, string escenarioId)
    {
        FormCalculoCostoHorarioTemaEscenario.RequerirTemaDisponible();
        (SoproTemaPreset preset, EscenarioVinculoCostoHorario escenario) = Resolver(presetId, escenarioId);
        using var escenarioForm = new FormCalculoCostoHorarioTemaEscenario(preset, escenario);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{escenarioId}";

        // Fórmulas: Muted (apoyo de lectura) sobre la superficie de su página.
        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.Formulas)
        {
            if (nombre == "lblResSep")
                continue;

            var formula = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Muted, formula.ForeColor, $"{contexto}: fórmula '{nombre}'");
            AssertarContrasteEtiqueta(formula, paleta.Surface, $"{contexto}: fórmula '{nombre}' sobre Surface");
        }

        // Separador decorativo: token de línea; no se exige contraste de texto.
        AssertarColor(paleta.GridLine, ((Label)escenarioForm.Buscar("lblResSep")).ForeColor,
            $"{contexto}: separador del resumen");

        // Rótulos de captura: Ink2, legibles sobre la tarjeta del grupo.
        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.RotulosDeCaptura)
        {
            var rotulo = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink2, rotulo.ForeColor, $"{contexto}: rótulo de captura '{nombre}'");
            AssertarContrasteEtiqueta(rotulo, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        // Intermedios menores: datos en tinta.
        foreach (string nombre in new[] { "lblVmVal", "lblVrVal", "lblVmVrMedioVal", "lblSalarioReal" })
        {
            var intermedio = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink, intermedio.ForeColor, $"{contexto}: intermedio '{nombre}'");
            AssertarContrasteEtiqueta(intermedio, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        // Resultados por partida y totales por pestaña: marca.
        foreach (string nombre in new[]
                 {
                     "lblDepreciacion", "lblInversion", "lblSeguros", "lblMantenimiento",
                     "lblCombustible", "lblLubricantes", "lblLlantas", "lblPiezasEsp",
                     "lblOperacion", "lblTotalCargosFijos", "lblTotalConsumos",
                 })
        {
            var resultado = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Brand, resultado.ForeColor, $"{contexto}: resultado '{nombre}'");
            AssertarContrasteEtiqueta(resultado, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        // Resumen: encabezados en tinta, filas en Ink2, montos de fila en Ink.
        foreach (string nombre in new[] { "lblResA", "lblResB", "lblResC", "lblResTotalTxt" })
        {
            var encabezado = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink, encabezado.ForeColor, $"{contexto}: encabezado '{nombre}'");
            AssertarContrasteEtiqueta(encabezado, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        foreach (string nombre in new[]
                 {
                     "lblResADep", "lblResAInv", "lblResASeg", "lblResAMnt",
                     "lblResBCom", "lblResBLub", "lblResBLla", "lblResBPie",
                     "lblResCOpe",
                 })
        {
            var fila = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink2, fila.ForeColor, $"{contexto}: fila '{nombre}'");
            AssertarContrasteEtiqueta(fila, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        foreach (string nombre in new[]
                 {
                     "lblResADepVal", "lblResAInvVal", "lblResASegVal",
                     "lblResAMntVal", "lblResBComVal", "lblResBLubVal",
                     "lblResBLlaVal", "lblResBPieVal", "lblResCOpeVal",
                 })
        {
            var monto = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink, monto.ForeColor, $"{contexto}: monto '{nombre}'");
            AssertarContrasteEtiqueta(monto, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        // Subtotales y total final: énfasis monetario en marca.
        foreach (string nombre in new[]
                 {
                     "lblResATot", "lblResATotVal", "lblResBTot", "lblResBTotVal",
                     "lblResTotalVal",
                 })
        {
            var subtotal = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Brand, subtotal.ForeColor, $"{contexto}: subtotal/total '{nombre}'");
            AssertarContrasteEtiqueta(subtotal, paleta.Surface, $"{contexto}: '{nombre}' sobre Surface");
        }

        // Los montos no usan acentos de estado (éxito/advertencia).
        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.ResultadosCalculados)
        {
            Color color = ((Label)escenarioForm.Buscar(nombre)).ForeColor;
            Assert.AreNotEqual(paleta.AcentoExito.ToArgb(), color.ToArgb(),
                $"{contexto}: '{nombre}' no debe usar AcentoExito para un importe.");
            Assert.AreNotEqual(paleta.AcentoAviso.ToArgb(), color.ToArgb(),
                $"{contexto}: '{nombre}' no debe usar AcentoAviso para un importe.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul", "sin-vinculo")]
    [DataRow("claro-azul", "vinculo-valido")]
    [DataRow("claro-azul", "vinculo-no-disponible")]
    [DataRow("grafito", "sin-vinculo")]
    [DataRow("grafito", "vinculo-valido")]
    [DataRow("grafito", "vinculo-no-disponible")]
    [DataRow("claro-verde", "sin-vinculo")]
    [DataRow("claro-verde", "vinculo-valido")]
    [DataRow("claro-verde", "vinculo-no-disponible")]
    public void EditoresYControlesInternos_SeTematizanSinReemplazarlos(string presetId, string escenarioId)
    {
        FormCalculoCostoHorarioTemaEscenario.RequerirTemaDisponible();
        (SoproTemaPreset preset, EscenarioVinculoCostoHorario escenario) = Resolver(presetId, escenarioId);
        using var escenarioForm = new FormCalculoCostoHorarioTemaEscenario(preset, escenario);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{escenarioId}";

        Assert.AreEqual(FormCalculoCostoHorarioTemaEscenario.TotalEditores,
            FormCalculoCostoHorarioTemaEscenario.Editores.Count,
            $"{contexto}: el contrato cubre exactamente 19 editores.");

        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.Editores)
        {
            NumericUpDown editor = escenarioForm.Editor(nombre);
            AssertarColor(paleta.Surface, editor.BackColor, $"{contexto}: fondo del editor '{nombre}'");
            AssertarColor(paleta.Ink, editor.ForeColor, $"{contexto}: tinta del editor '{nombre}'");
            AssertarContraste(editor.ForeColor, editor.BackColor, 4.5,
                $"{contexto}: texto '{nombre}' sobre su superficie");

            Assert.IsTrue(editor.Controls.Count > 0,
                $"{contexto}: '{nombre}' debe conservar sus controles internos.");
            foreach (Control hijo in editor.Controls)
            {
                AssertarColor(paleta.Surface, hijo.BackColor,
                    $"{contexto}: hijo interno '{hijo.GetType().Name}' de '{nombre}'");
            }

            // El TextBox que usa SeleccionTotalNumericUpDown es la MISMA
            // instancia y sigue registrado: el tema no lo sustituye.
            Assert.IsTrue(ReferenceEquals(
                    escenarioForm.EdicionInterna(editor),
                    escenarioForm.TextosInternos[nombre]),
                $"{contexto}: el TextBox interno de '{nombre}' no puede reemplazarse.");
            Assert.IsTrue(FormCalculoCostoHorarioTemaEscenario.SeleccionTotalRegistrada(editor),
                $"{contexto}: '{nombre}' debe seguir registrado en SeleccionTotalNumericUpDown.");
        }
    }

    [TestMethod]
    [DataRow("claro-azul", "sin-vinculo")]
    [DataRow("claro-azul", "vinculo-valido")]
    [DataRow("claro-azul", "vinculo-no-disponible")]
    [DataRow("grafito", "sin-vinculo")]
    [DataRow("grafito", "vinculo-valido")]
    [DataRow("grafito", "vinculo-no-disponible")]
    [DataRow("claro-verde", "sin-vinculo")]
    [DataRow("claro-verde", "vinculo-valido")]
    [DataRow("claro-verde", "vinculo-no-disponible")]
    public void BotonesYVinculos_GuardarEsPrimarioYElRestoEsSecundario(string presetId, string escenarioId)
    {
        FormCalculoCostoHorarioTemaEscenario.RequerirTemaDisponible();
        (SoproTemaPreset preset, EscenarioVinculoCostoHorario escenario) = Resolver(presetId, escenarioId);
        using var escenarioForm = new FormCalculoCostoHorarioTemaEscenario(preset, escenario);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        string contexto = $"{presetId}/{escenarioId}";

        // Los 10 botones del formulario (Guardar + 9 secundarios): con
        // UseVisualStyleBackColor=false el fondo de la paleta rige de verdad y
        // no lo pisa el render visual del sistema. Se comprueban todos antes
        // del detalle por rol.
        string[] botones = new[] { "btnGuardar" }
            .Concat(FormCalculoCostoHorarioTemaEscenario.BotonesSecundarios)
            .ToArray();
        Assert.AreEqual(10, botones.Length,
            $"{contexto}: el contrato cubre los 10 botones tematizados.");
        foreach (string nombre in botones)
        {
            Button boton = escenarioForm.Boton(nombre);
            Assert.IsFalse(boton.UseVisualStyleBackColor,
                $"{contexto}: '{nombre}' debe desactivar el fondo visual del sistema.");
            Color fondoEsperado = nombre == "btnGuardar" ? paleta.RibbonActive : paleta.Surface;
            AssertarColor(fondoEsperado, boton.BackColor,
                $"{contexto}: fondo de '{nombre}'");
        }

        Button guardar = escenarioForm.Boton("btnGuardar");
        AssertarColor(paleta.RibbonActive, guardar.BackColor, $"{contexto}: Guardar es la acción primaria");
        AssertarColor(paleta.OnBrand, guardar.ForeColor, $"{contexto}: texto de Guardar");
        Assert.AreEqual(0, guardar.FlatAppearance.BorderSize,
            $"{contexto}: Guardar no dibuja borde propio.");
        AssertarContraste(guardar.ForeColor, guardar.BackColor, 4.5,
            $"{contexto}: texto de Guardar sobre su relleno de marca");

        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.BotonesSecundarios)
        {
            Button boton = escenarioForm.Boton(nombre);
            AssertarColor(paleta.Surface, boton.BackColor, $"{contexto}: '{nombre}' es secundario");
            AssertarColor(paleta.Ink2, boton.ForeColor, $"{contexto}: texto de '{nombre}'");
            Assert.AreEqual(FlatStyle.Flat, boton.FlatStyle, $"{contexto}: '{nombre}' es plano");
            Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
                $"{contexto}: '{nombre}' conserva su hairline.");
            AssertarColor(paleta.SurfaceBorder, boton.FlatAppearance.BorderColor,
                $"{contexto}: borde de '{nombre}'");
            AssertarColor(paleta.HoverBg, boton.FlatAppearance.MouseOverBackColor,
                $"{contexto}: hover de '{nombre}'");
            AssertarColor(paleta.SelBg, boton.FlatAppearance.MouseDownBackColor,
                $"{contexto}: presionado de '{nombre}'");
            AssertarContraste(boton.ForeColor, boton.BackColor, 4.5,
                $"{contexto}: texto de '{nombre}' sobre Surface");
        }

        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.EtiquetasVinculo)
        {
            var etiqueta = (Label)escenarioForm.Buscar(nombre);
            AssertarColor(paleta.Ink2, etiqueta.ForeColor, $"{contexto}: etiqueta de vínculo '{nombre}'");
            AssertarContrasteEtiqueta(etiqueta, paleta.Surface,
                $"{contexto}: etiqueta de vínculo '{nombre}' sobre Surface");
        }

        // Estado funcional de los vínculos, sin ejecutar ninguna acción.
        string[] vinculares = { "btnVincularCombustible", "btnVincularAceite", "btnVincularOperador" };
        string[] quitar = { "btnQuitarCombustible", "btnQuitarAceite", "btnQuitarOperador" };
        string[] etiquetas = { "lblVinculoCombustible", "lblVinculoAceite", "lblVinculoOperador" };
        string[] editoresVinculados =
        {
            "nudPrecioCombustible", "nudPrecioAceite", "nudSalarioOperador", "nudFSR",
        };

        if (escenario == EscenarioVinculoCostoHorario.SinVinculo)
        {
            foreach (string nombre in vinculares.Concat(quitar))
                Assert.IsFalse(escenarioForm.Boton(nombre).Enabled,
                    $"{contexto}: '{nombre}' inactivo sin vínculo.");
            foreach (string nombre in etiquetas)
                Assert.AreEqual("Sin vínculo", ((Label)escenarioForm.Buscar(nombre)).Text,
                    $"{contexto}: '{nombre}' sin vínculo.");
            foreach (string nombre in editoresVinculados)
                Assert.IsTrue(escenarioForm.Editor(nombre).Enabled,
                    $"{contexto}: '{nombre}' editable sin vínculo.");
            foreach (string campo in FormCalculoCostoHorarioTemaEscenario.CamposPendientes)
                Assert.IsNull(escenarioForm.LeerCampoPrivado(campo),
                    $"{contexto}: '{campo}' debe quedar nulo sin vínculo.");
        }
        else
        {
            foreach (string nombre in vinculares.Concat(quitar))
                Assert.IsTrue(escenarioForm.Boton(nombre).Enabled,
                    $"{contexto}: '{nombre}' activo con vínculo {escenario}.");
            foreach (string nombre in editoresVinculados)
                Assert.IsFalse(escenarioForm.Editor(nombre).Enabled,
                    $"{contexto}: '{nombre}' bloqueado mientras hay vínculo {escenario}.");

            bool valido = escenario == EscenarioVinculoCostoHorario.VinculoValido;
            string[] esperadas = valido
                ? new[] { "DIE-01", "ACE-01", "OP-01" }
                : new[] { "Vínculo no disponible", "Vínculo no disponible", "Vínculo no disponible" };
            for (int i = 0; i < etiquetas.Length; i++)
                Assert.AreEqual(esperadas[i], ((Label)escenarioForm.Buscar(etiquetas[i])).Text,
                    $"{contexto}: '{etiquetas[i]}' con vínculo {(valido ? "válido" : "no disponible")}.");

            if (valido)
            {
                Assert.AreEqual((object?)escenarioForm.Maquinaria.MaterialCombustibleId,
                    escenarioForm.LeerCampoPrivado("_materialCombustibleIdPendiente"),
                    $"{contexto}: ID pendiente de combustible.");
                Assert.AreEqual((object?)escenarioForm.Maquinaria.MaterialAceiteId,
                    escenarioForm.LeerCampoPrivado("_materialAceiteIdPendiente"),
                    $"{contexto}: ID pendiente de lubricante.");
                Assert.AreEqual((object?)escenarioForm.Maquinaria.ManoDeObraOperadorId,
                    escenarioForm.LeerCampoPrivado("_operadorIdPendiente"),
                    $"{contexto}: ID pendiente de operador.");
            }
            else
            {
                Assert.AreEqual((object?)900_001, escenarioForm.LeerCampoPrivado("_materialCombustibleIdPendiente"),
                    $"{contexto}: se conserva el ID no disponible de combustible.");
                Assert.AreEqual((object?)900_002, escenarioForm.LeerCampoPrivado("_materialAceiteIdPendiente"),
                    $"{contexto}: se conserva el ID no disponible de lubricante.");
                Assert.AreEqual((object?)900_003, escenarioForm.LeerCampoPrivado("_operadorIdPendiente"),
                    $"{contexto}: se conserva el ID no disponible de operador.");
            }
        }

        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.BotonesVinculo)
            Assert.AreEqual(DialogResult.None, escenarioForm.Boton(nombre).DialogResult,
                $"{contexto}: '{nombre}' no declara DialogResult.");
    }

    [TestMethod]
    [DataRow("claro-azul", "sin-vinculo")]
    [DataRow("claro-azul", "vinculo-valido")]
    [DataRow("claro-azul", "vinculo-no-disponible")]
    [DataRow("grafito", "sin-vinculo")]
    [DataRow("grafito", "vinculo-valido")]
    [DataRow("grafito", "vinculo-no-disponible")]
    [DataRow("claro-verde", "sin-vinculo")]
    [DataRow("claro-verde", "vinculo-valido")]
    [DataRow("claro-verde", "vinculo-no-disponible")]
    public void ReaplicarTema_EsIdempotenteYNoAlteraEstadoNiPersistencia(string presetId, string escenarioId)
    {
        FormCalculoCostoHorarioTemaEscenario.RequerirTemaDisponible();
        (SoproTemaPreset preset, EscenarioVinculoCostoHorario escenario) = Resolver(presetId, escenarioId);
        using var escenarioForm = new FormCalculoCostoHorarioTemaEscenario(preset, escenario);
        string contexto = $"{presetId}/{escenarioId}";

        // Estado posterior al constructor (que ya aplica el tema una vez).
        string editoresAntes = escenarioForm.CapturarEditores();
        string etiquetasAntes = escenarioForm.CapturarEtiquetas();
        string resultadosAntes = escenarioForm.CapturarResultados();
        string vinculosAntes = escenarioForm.CapturarVinculos();
        string seleccionAntes = escenarioForm.CapturarSeleccionYFormulario();
        string contextoAntes = escenarioForm.CapturarContextoYEntidad();
        string archivosAntes = escenarioForm.CapturarArchivosBaseDatos();
        List<string> ventanasAntes = FormCalculoCostoHorarioTemaEscenario.CapturarVentanas();
        int controlesAntes = escenarioForm.ContarControles();

        escenarioForm.AplicarTemaDosVeces();

        Assert.AreEqual(editoresAntes, escenarioForm.CapturarEditores(),
            $"{contexto}: Value/Text/Enabled/límites/precisión/incremento/separador/alineación/ReadOnly/bounds/tab no cambian.");
        Assert.AreEqual(etiquetasAntes, escenarioForm.CapturarEtiquetas(),
            $"{contexto}: texto/fuente/bounds/visibilidad de TODAS las etiquetas no cambian.");
        Assert.AreEqual(resultadosAntes, escenarioForm.CapturarResultados(),
            $"{contexto}: resultados calculados y _costoHorarioTotal no cambian.");
        Assert.AreEqual(vinculosAntes, escenarioForm.CapturarVinculos(),
            $"{contexto}: IDs pendientes, etiquetas y botones de vínculo no cambian.");
        Assert.AreEqual(seleccionAntes, escenarioForm.CapturarSeleccionYFormulario(),
            $"{contexto}: TextBox interno, registro de selección y DialogResult no cambian.");
        Assert.AreEqual(contextoAntes, escenarioForm.CapturarContextoYEntidad(),
            $"{contexto}: el tema no deja cambios en el contexto ni en la entidad.");
        Assert.AreEqual(archivosAntes, escenarioForm.CapturarArchivosBaseDatos(),
            $"{contexto}: el tema no escribe en la base SQLite temporal.");
        CollectionAssert.AreEquivalent(ventanasAntes,
            FormCalculoCostoHorarioTemaEscenario.CapturarVentanas(),
            $"{contexto}: el tema no abre ni cierra ventanas.");
        Assert.AreEqual(controlesAntes, escenarioForm.ContarControles(),
            $"{contexto}: el tema no crea ni destruye controles.");

        // El tema no dispara ningún ValueChanged ni toca la selección total.
        foreach (string nombre in FormCalculoCostoHorarioTemaEscenario.Editores)
        {
            Assert.AreEqual(0, escenarioForm.ContadoresValueChanged[nombre],
                $"{contexto}: reaplicar el tema no puede disparar ValueChanged de '{nombre}'.");
            Assert.IsTrue(ReferenceEquals(
                    escenarioForm.EdicionInterna(escenarioForm.Editor(nombre)),
                    escenarioForm.TextosInternos[nombre]),
                $"{contexto}: el TextBox interno de '{nombre}' conserva su identidad.");
            Assert.IsTrue(FormCalculoCostoHorarioTemaEscenario.SeleccionTotalRegistrada(
                    escenarioForm.Editor(nombre)),
                $"{contexto}: '{nombre}' sigue registrado en SeleccionTotalNumericUpDown.");
        }

        Assert.AreEqual(DialogResult.None, escenarioForm.Form.DialogResult,
            $"{contexto}: el tema no fija DialogResult.");
        Assert.IsNull(escenarioForm.Form.AcceptButton,
            $"{contexto}: el formulario no gana AcceptButton.");
        Assert.IsNull(escenarioForm.Form.CancelButton,
            $"{contexto}: el formulario no gana CancelButton.");
        Assert.IsFalse(escenarioForm.Form.Visible,
            $"{contexto}: el formulario sigue sin mostrarse.");
        Assert.IsFalse(escenarioForm.Form.IsDisposed,
            $"{contexto}: reaplicar el tema no libera el formulario.");
    }

    // ═════════════════════════ Helpers ═════════════════════════

    private static (SoproTemaPreset Preset, EscenarioVinculoCostoHorario Escenario) Resolver(
        string presetId,
        string escenarioId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");

        EscenarioVinculoCostoHorario escenario = escenarioId switch
        {
            "sin-vinculo" => EscenarioVinculoCostoHorario.SinVinculo,
            "vinculo-valido" => EscenarioVinculoCostoHorario.VinculoValido,
            "vinculo-no-disponible" => EscenarioVinculoCostoHorario.VinculoNoDisponible,
            _ => throw new AssertFailedException($"Escenario desconocido: '{escenarioId}'."),
        };

        return (preset, escenario);
    }

    private static void AssertarColor(Color esperado, Color real, string contexto)
        => Assert.AreEqual(esperado.ToArgb(), real.ToArgb(),
            $"{contexto} (esperado {FormCalculoCostoHorarioTemaEscenario.Argb(esperado)}, " +
            $"real {FormCalculoCostoHorarioTemaEscenario.Argb(real)}).");

    /// <summary>
    /// Contraste WCAG AA: 4.5:1 para texto normal y 3.0:1 sólo cuando la
    /// negrita es genuinamente grande (≥14 pt bold).
    /// </summary>
    private static void AssertarContrasteEtiqueta(Label etiqueta, Color fondo, string contexto)
        => AssertarContrasteEtiqueta(etiqueta.Font, etiqueta.ForeColor, fondo, contexto);

    private static void AssertarContrasteEtiqueta(Font fuente, Color frente, Color fondo, string contexto)
    {
        bool grande = fuente.Bold && fuente.Size >= 14f;
        double minimo = grande ? 3.0 : 4.5;
        AssertarContraste(frente, fondo, minimo, $"{contexto} ({(grande ? "texto grande" : "texto normal")})");
    }

    private static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
        => FormCalculoCostoHorarioTemaEscenario.AssertarContraste(frente, fondo, minimo, contexto);
}
