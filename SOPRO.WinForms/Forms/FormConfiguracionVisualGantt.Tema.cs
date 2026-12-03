using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de apariencia del Gantt (issue #257): viste el chrome
    /// del diálogo y sus botones con los tokens de la paleta activa del
    /// proceso (<see cref="SoproTheme"/>), coherente con los módulos hermanos
    /// de temas (#237, #239, #252).
    ///
    /// Sólo colores y presentación de botones (FlatStyle + estados de la
    /// paleta): layout, geometría, orden, tamaños, márgenes, fuentes, textos,
    /// handlers, <c>AcceptButton</c>/<c>CancelButton</c> y comportamiento
    /// quedan intactos. No usa <see cref="SoproDialogTheme"/> para no alterar
    /// fuentes ni ancho del diálogo.
    ///
    /// Exclusiones deliberadas:
    /// - <c>_previewPanel</c>: la vista previa del Gantt permanece BLANCA
    ///   (<c>PreviewPanel_Paint</c> pinta sobre blanco); aquí no se toca.
    /// - <c>_btnTexto</c>/<c>_btnContorno</c>/<c>_btnBarraNormal</c>/
    ///   <c>_btnBarraCritica</c>/<c>_btnBarraResumen</c>: son controles de
    ///   ELECCIÓN DE MUESTRA; su <c>ForeColor</c> muestra el color custom
    ///   seleccionado y lo posee <c>ActualizarVista()</c>. Sólo se viste su
    ///   superficie y sus estados.
    ///
    /// Es idempotente: puede volver a llamarse (p. ej. tras Restablecer)
    /// sin acumular pintados ni suscripciones.
    /// </summary>
    internal sealed partial class FormConfiguracionVisualGantt
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse al final del constructor, DESPUÉS de
        /// <c>ActualizarVista()</c>, para no pisar los <c>ForeColor</c> de
        /// muestra que éste fija.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo y contenedor del contenido: fondo central.
            // La banda inferior de comandos: superficie secundaria.
            BackColor = SoproTheme.Colors.CenterBg;
            _layout.BackColor = SoproTheme.Colors.CenterBg;
            _panelBotones.BackColor = SoproTheme.Colors.SecondaryBg;

            TemarEtiquetas();
            TemarBotonesMuestra();
            TemarPie();
        }

        private void TemarEtiquetas()
        {
            // Rótulo y valor de fuente: tinta del tema; fondo = cuerpo del
            // diálogo. Texto, TextAlign, AutoEllipsis y fuente intactos.
            _lblFuenteCaption.BackColor = SoproTheme.Colors.CenterBg;
            _lblFuenteCaption.ForeColor = SoproTheme.Colors.Ink2;
            _lblFuenteValor.BackColor = SoproTheme.Colors.CenterBg;
            _lblFuenteValor.ForeColor = SoproTheme.Colors.Ink;
        }

        /// <summary>
        /// Botones de selección (fuente y muestras de color): superficie con
        /// hairline del tema y estados hover/presionado de la paleta. El
        /// <c>ForeColor</c> de las muestras NO se toca: es el color custom
        /// que el usuario edita y lo fija <c>ActualizarVista()</c>.
        /// </summary>
        private void TemarBotonesMuestra()
        {
            // Cambiar fuente: botón neutro con tinta del tema.
            TemarBotonSecundario(_btnFuente);
            _btnFuente.ForeColor = SoproTheme.Colors.Ink2;

            // Muestras de color: superficie y estados sí, ForeColor NO
            // (lo fija ActualizarVista() con el color seleccionado).
            foreach (var muestra in new[] { _btnTexto, _btnContorno, _btnBarraNormal, _btnBarraCritica, _btnBarraResumen })
            {
                TemarBotonSecundario(muestra);
            }
        }

        private void TemarPie()
        {
            // Aceptar: salida primaria de marca (registro de los módulos
            // hermanos). Cancelar y Restablecer: secundarios neutros.
            _btnAceptar.FlatStyle = FlatStyle.Flat;
            _btnAceptar.UseVisualStyleBackColor = false;
            _btnAceptar.FlatAppearance.BorderSize = 0;
            _btnAceptar.ForeColor = SoproTheme.Colors.OnBrand;
            _btnAceptar.BackColor = SoproTheme.Colors.RibbonActive;
            _btnAceptar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            _btnAceptar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            TemarBotonSecundario(_btnCancelar);
            _btnCancelar.ForeColor = SoproTheme.Colors.Ink2;
            TemarBotonSecundario(_btnRestablecer);
            _btnRestablecer.ForeColor = SoproTheme.Colors.Ink2;
        }

        /// <summary>
        /// Botón secundario: superficie con hairline del tema y estados
        /// hover/presionado de la paleta. Sólo colores y presentación
        /// (FlatStyle/UseVisualStyleBackColor): Text, AutoSize, Margin,
        /// Dock, Enabled y eventos intactos. NO fija <c>ForeColor</c>: el
        /// llamador decide, porque en las muestras de color el primer plano
        /// es el color custom que el usuario edita (lo fija
        /// <c>ActualizarVista()</c>).
        /// </summary>
        private void TemarBotonSecundario(Button boton)
        {
            boton.FlatStyle = FlatStyle.Flat;
            boton.UseVisualStyleBackColor = false;
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
