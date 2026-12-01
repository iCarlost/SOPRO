using System;
using System.Reflection;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.DatosProyecto;

/// <summary>
/// Aísla los eventos estáticos que la suite completa comparte entre clases.
///
/// En la suite completa hay formularios de catálogo que se descartan con
/// <c>Dispose</c> sin pasar por <c>Show</c>/<c>Close</c>. Su desuscripción de
/// <see cref="FormDatosProyecto.DecimalesActualizados"/> vive en
/// <c>FormClosed</c>, así que sus manejadores quedan vivos durante el resto del
/// proceso. Esos manejadores llaman a <see cref="FormatoHelper.EstablecerProyecto"/>
/// al recibir el evento y producen un segundo <see cref="FormatoHelper.ConfiguracionCambiada"/>
/// atribuible a la fuga, no al diálogo.
///
/// Esta sesión guarda la lista exacta de suscriptores, la retira mientras dura
/// la prueba y la restaura tal cual al salir. Así el test cuenta SOLO los
/// eventos que emite el formulario bajo prueba —un segundo disparo real del
/// propio diálogo seguiría viéndose— sin borrar ni dejar dañados los
/// suscriptores de otras pruebas.
/// </summary>
internal static class AislamientoEventosGlobales
{
    private const BindingFlags Flags =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static IDisposable Aislar()
    {
        FieldInfo campoConfiguracion = typeof(FormatoHelper).GetField(
            nameof(FormatoHelper.ConfiguracionCambiada), Flags)
            ?? throw new InvalidOperationException(
                "No se encontró el backing field de FormatoHelper.ConfiguracionCambiada.");

        FieldInfo campoDecimales = typeof(FormDatosProyecto).GetField(
            nameof(FormDatosProyecto.DecimalesActualizados), Flags)
            ?? throw new InvalidOperationException(
                "No se encontró el backing field de FormDatosProyecto.DecimalesActualizados.");

        var configuracion = (EventHandler?)campoConfiguracion.GetValue(null);
        var decimales = (EventHandler?)campoDecimales.GetValue(null);

        campoConfiguracion.SetValue(null, null);
        campoDecimales.SetValue(null, null);

        return new Sesion(campoConfiguracion, campoDecimales, configuracion, decimales);
    }

    private sealed class Sesion : IDisposable
    {
        private readonly FieldInfo _campoConfiguracion;
        private readonly FieldInfo _campoDecimales;
        private readonly EventHandler? _configuracion;
        private readonly EventHandler? _decimales;
        private bool _restaurada;

        public Sesion(
            FieldInfo campoConfiguracion,
            FieldInfo campoDecimales,
            EventHandler? configuracion,
            EventHandler? decimales)
        {
            _campoConfiguracion = campoConfiguracion;
            _campoDecimales = campoDecimales;
            _configuracion = configuracion;
            _decimales = decimales;
        }

        public void Dispose()
        {
            if (_restaurada)
                return;

            // Restaura EXACTAMENTE la lista previa, sin disparar los eventos.
            _campoConfiguracion.SetValue(null, _configuracion);
            _campoDecimales.SetValue(null, _decimales);
            _restaurada = true;
        }
    }
}
