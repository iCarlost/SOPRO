using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.DatosProyecto;

/// <summary>
/// Issue #231 — acciones reales de <see cref="FormDatosProyecto"/>:
/// Cancelar no muta el modelo, la base ni dispara eventos; Guardar normal
/// actualiza el objeto y dispara cada evento global una sola vez; Guardar en
/// captura aislada (duplicación) conserva IVA/decimales heredados y no dispara
/// eventos. La persistencia pertenece al llamador: el diálogo no escribe en BD.
///
/// No se muestra el diálogo ni se invoca el guardado con nombre vacío (evita el
/// MessageBox modal bloqueante). Los manejadores reales se invocan por reflexión
/// sobre el formulario vivo.
/// </summary>
[STATestClass]
[DoNotParallelize] // Cambia la paleta global del proceso y el proyecto de FormatoHelper.
public class FormDatosProyectoAccionesTests
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState(),
            "Las acciones de Datos del Proyecto construyen controles WinForms y deben correr en STA.");
    }

    [TestMethod]
    [DataRow("claro-azul", false)]
    [DataRow("claro-azul", true)]
    [DataRow("grafito", false)]
    [DataRow("grafito", true)]
    [DataRow("claro-verde", false)]
    [DataRow("claro-verde", true)]
    public void Cancelar_NoMutaElProyectoNiLaBaseNiDisparaEventos(string presetId, bool modoDuplicacion)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        using var escenario = new FormDatosProyectoTemaEscenario(preset, modoDuplicacion);

        Proyecto proyecto = escenario.Proyecto;
        string proyectoAntes = ProyectoTexto(proyecto);
        string baseAntes = ProyectoTexto(escenario.LeerProyectoEnBase());

        (int configuraciones, int decimales) = ContarEventosGlobales(() =>
        {
            EditarCampos(
                escenario.Form,
                sufijo: " cancelado",
                iva: 8.25m,
                decimalesCantidad: 1,
                decimalesImporte: 2,
                decimalesPorcentaje: 3,
                inicio: new DateTime(2027, 1, 10),
                termino: new DateTime(2027, 3, 20),
                plazo: 45);

            Invocar(escenario.Form, "btnCancelar_Click");
        });

        Assert.AreEqual(proyectoAntes, ProyectoTexto(proyecto),
            $"{preset}: Cancelar no muta el objeto del proyecto.");
        Assert.AreEqual(baseAntes, ProyectoTexto(escenario.LeerProyectoEnBase()),
            $"{preset}: Cancelar no escribe en la base temporal.");
        Assert.AreEqual(0, configuraciones,
            $"{preset}: Cancelar no dispara ConfiguracionCambiada.");
        Assert.AreEqual(0, decimales,
            $"{preset}: Cancelar no dispara DecimalesActualizados.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GuardarNormal_ActualizaElProyectoYDisparaCadaEventoUnaVezSinEscribirLaBase(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        Proyecto? globalAntes = LeerProyectoGlobalFormato();

        const string sufijo = " guardado";

        using (var escenario = new FormDatosProyectoTemaEscenario(preset))
        {
            Proyecto proyecto = escenario.Proyecto;
            string baseAntes = ProyectoTexto(escenario.LeerProyectoEnBase());

            (int configuraciones, int decimales) = ContarEventosGlobales(() =>
            {
                EditarCampos(
                    escenario.Form,
                    sufijo,
                    iva: 8.25m,
                    decimalesCantidad: 1,
                    decimalesImporte: 2,
                    decimalesPorcentaje: 3,
                    inicio: new DateTime(2027, 1, 10),
                    termino: new DateTime(2027, 3, 20),
                    plazo: 45);

                Invocar(escenario.Form, "BtnGuardar_Click");
            });

            Assert.AreEqual($"Obra{sufijo}", proyecto.Nombre,
                $"{preset}: Guardar actualiza el nombre.");
            Assert.AreEqual($"Descripción{sufijo}", proyecto.Descripcion,
                $"{preset}: Guardar actualiza la descripción.");
            Assert.AreEqual($"Ubicación{sufijo}", proyecto.Ubicacion,
                $"{preset}: Guardar actualiza la ubicación.");
            Assert.AreEqual($"Convocante{sufijo}", proyecto.Convocante,
                $"{preset}: Guardar actualiza el convocante.");
            Assert.AreEqual($"Contratista{sufijo}", proyecto.Contratista,
                $"{preset}: Guardar actualiza el contratista.");
            Assert.AreEqual($"Apoderado{sufijo}", proyecto.ApoderadoLegal,
                $"{preset}: Guardar actualiza el apoderado legal.");
            Assert.AreEqual(new DateTime(2027, 1, 10), proyecto.FechaInicio,
                $"{preset}: Guardar actualiza la fecha de inicio.");
            Assert.AreEqual(new DateTime(2027, 3, 20), proyecto.FechaTermino,
                $"{preset}: Guardar actualiza la fecha de término.");
            Assert.AreEqual(45, proyecto.PlazoEjecucion,
                $"{preset}: Guardar actualiza el plazo.");
            Assert.AreEqual(8.25m, proyecto.PorcentajeIVA,
                $"{preset}: Guardar actualiza el IVA.");
            Assert.AreEqual(1, proyecto.DecimalesCantidad,
                $"{preset}: Guardar actualiza los decimales de cantidad.");
            Assert.AreEqual(2, proyecto.DecimalesImporte,
                $"{preset}: Guardar actualiza los decimales de importe.");
            Assert.AreEqual(3, proyecto.DecimalesPorcentaje,
                $"{preset}: Guardar actualiza los decimales de porcentaje.");

            Assert.AreEqual(1, configuraciones,
                $"{preset}: Guardar normal dispara ConfiguracionCambiada una sola vez.");
            Assert.AreEqual(1, decimales,
                $"{preset}: Guardar normal dispara DecimalesActualizados una sola vez.");
            Assert.AreSame(proyecto, LeerProyectoGlobalFormato(),
                $"{preset}: Guardar normal deja el proyecto activo en FormatoHelper.");

            Assert.AreEqual(baseAntes, ProyectoTexto(escenario.LeerProyectoEnBase()),
                $"{preset}: el diálogo no escribe en la base; la persistencia es del llamador.");
        }

        Assert.AreSame(globalAntes, LeerProyectoGlobalFormato(),
            $"{preset}: al liberar el escenario se restaura EXACTAMENTE el proyecto global previo.");
    }

    [TestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void GuardarDuplicacion_ConservaIVAyDecimalesHeredadosYSinEventosGlobales(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset));
        Proyecto? globalAntes = LeerProyectoGlobalFormato();
        const string sufijo = " duplicado";

        using var escenario = new FormDatosProyectoTemaEscenario(preset, modoDuplicacion: true);

        Proyecto proyecto = escenario.Proyecto;
        decimal ivaHeredado = proyecto.PorcentajeIVA;
        int decimalesCantidadHeredados = proyecto.DecimalesCantidad;
        int decimalesImporteHeredados = proyecto.DecimalesImporte;
        int decimalesPorcentajeHeredados = proyecto.DecimalesPorcentaje;
        string baseAntes = ProyectoTexto(escenario.LeerProyectoEnBase());

        (int configuraciones, int decimales) = ContarEventosGlobales(() =>
        {
            EditarCampos(
                escenario.Form,
                sufijo,
                iva: 8.25m,
                decimalesCantidad: 1,
                decimalesImporte: 2,
                decimalesPorcentaje: 3,
                inicio: new DateTime(2027, 2, 11),
                termino: new DateTime(2027, 4, 21),
                plazo: 69);

            Invocar(escenario.Form, "BtnGuardar_Click");
        });

        Assert.AreEqual($"Obra{sufijo}", proyecto.Nombre,
            $"{preset}: en duplicación la metadata editable sí se actualiza.");
        Assert.AreEqual($"Descripción{sufijo}", proyecto.Descripcion,
            $"{preset}: en duplicación la descripción se actualiza.");
        Assert.AreEqual(new DateTime(2027, 2, 11), proyecto.FechaInicio,
            $"{preset}: en duplicación la fecha de inicio se actualiza.");
        Assert.AreEqual(69, proyecto.PlazoEjecucion,
            $"{preset}: en duplicación el plazo se actualiza.");

        Assert.AreEqual(ivaHeredado, proyecto.PorcentajeIVA,
            $"{preset}: en duplicación el IVA conserva el valor heredado.");
        Assert.AreEqual(decimalesCantidadHeredados, proyecto.DecimalesCantidad,
            $"{preset}: en duplicación los decimales de cantidad se conservan.");
        Assert.AreEqual(decimalesImporteHeredados, proyecto.DecimalesImporte,
            $"{preset}: en duplicación los decimales de importe se conservan.");
        Assert.AreEqual(decimalesPorcentajeHeredados, proyecto.DecimalesPorcentaje,
            $"{preset}: en duplicación los decimales de porcentaje se conservan.");

        Assert.AreEqual(0, configuraciones,
            $"{preset}: la captura aislada no dispara ConfiguracionCambiada.");
        Assert.AreEqual(0, decimales,
            $"{preset}: la captura aislada no dispara DecimalesActualizados.");
        Assert.AreSame(globalAntes, LeerProyectoGlobalFormato(),
            $"{preset}: la captura aislada no cambia el proyecto activo de FormatoHelper.");

        Assert.AreEqual(baseAntes, ProyectoTexto(escenario.LeerProyectoEnBase()),
            $"{preset}: el diálogo no escribe en la base; la persistencia es del llamador.");
    }

    // ═════════════════════════════ Infraestructura ═════════════════════════════

    private static void EditarCampos(
        FormDatosProyecto form,
        string sufijo,
        decimal iva,
        int decimalesCantidad,
        int decimalesImporte,
        int decimalesPorcentaje,
        DateTime inicio,
        DateTime termino,
        int plazo)
    {
        Buscar<TextBox>(form, "txtNombre").Text = $"Obra{sufijo}";
        Buscar<TextBox>(form, "txtDescripcion").Text = $"Descripción{sufijo}";
        Buscar<TextBox>(form, "txtUbicacion").Text = $"Ubicación{sufijo}";
        Buscar<TextBox>(form, "txtConvocante").Text = $"Convocante{sufijo}";
        Buscar<TextBox>(form, "txtContratista").Text = $"Contratista{sufijo}";
        Buscar<TextBox>(form, "txtApoderado").Text = $"Apoderado{sufijo}";

        Buscar<DateTimePicker>(form, "dtpInicio").Value = inicio;
        Buscar<DateTimePicker>(form, "dtpTermino").Value = termino;
        Buscar<NumericUpDown>(form, "nudPlazo").Value = plazo;

        Buscar<NumericUpDown>(form, "nudIVA").Value = iva;
        Buscar<NumericUpDown>(form, "nudDecimalesCantidad").Value = decimalesCantidad;
        Buscar<NumericUpDown>(form, "nudDecimalesImporte").Value = decimalesImporte;
        Buscar<NumericUpDown>(form, "nudDecimalesPorcentaje").Value = decimalesPorcentaje;
    }

    private static T Buscar<T>(FormDatosProyecto form, string nombre) where T : Control
        => form.Controls.Find(nombre, searchAllChildren: true).OfType<T>().FirstOrDefault()
           ?? throw new InvalidOperationException(
               $"No se encontró el control '{nombre}' ({typeof(T).Name}).");

    /// <summary>
    /// Invoca el manejador real del botón sin pasar por Show/PerformClick, para
    /// no depender de handles ni de un bucle modal. No se invoca el guardado con
    /// nombre vacío: ese camino abre un MessageBox bloqueante.
    /// </summary>
    private static void Invocar(FormDatosProyecto form, string metodo)
    {
        MethodInfo manejador = typeof(FormDatosProyecto)
            .GetMethod(metodo, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(
                $"No se encontró el manejador privado '{metodo}' en FormDatosProyecto.");

        try
        {
            manejador.Invoke(form, new object?[] { form, EventArgs.Empty });
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw new InvalidOperationException(
                $"El manejador '{metodo}' lanzó una excepción.", ex.InnerException);
        }
    }

    private static (int Configuraciones, int Decimales) ContarEventosGlobales(Action accion)
    {
        int configuraciones = 0;
        int decimales = 0;

        EventHandler onConfiguracion = (_, _) => configuraciones++;
        EventHandler onDecimales = (_, _) => decimales++;

        // La suite completa puede traer manejadores vivos de formularios de
        // catálogo descartados sin FormClosed. Se retiran solo durante la
        // prueba y se restauran exactamente después: el contador sigue viendo
        // cualquier doble disparo real del diálogo bajo prueba.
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

    private static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
}
