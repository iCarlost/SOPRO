using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de selección del tipo de reporte de mano de obra
    /// (issue #263): viste el cuerpo y los controles propios del formulario
    /// con los tokens de la paleta activa del proceso (<see cref="SoproTheme"/>),
    /// coherente con los tres presets (Azul claro, Grafito claro, Verde claro)
    /// y con los módulos hermanos (Reajuste de costo #249, Edición del título
    /// #259, Porcentajes #229).
    ///
    /// Sólo color y relieve: layout, geometría, fuentes, textos,
    /// <c>ClientSize</c>, <c>FormBorderStyle</c>, <c>StartPosition</c>,
    /// <c>AcceptButton</c>/<c>CancelButton</c>, <c>Seleccion</c>,
    /// <c>DialogResult</c>, eventos y comportamiento quedan intactos. Nunca
    /// toca estado funcional: no muta <c>Checked</c>, el radio elegido ni el
    /// resultado del diálogo. No crea controles ni suscribe eventos: el
    /// recoloreado por cambio de opción corre por los handlers
    /// <c>CheckedChanged</c> ya existentes vía <see cref="TemarEstadoOpcion"/>.
    /// </summary>
    public partial class FormSeleccionReporteMO
    {
        /// <summary>
        /// Aplica el tema al final del constructor, después de
        /// <c>InitializeComponent</c>, para que ningún color quede pisado por
        /// el armado del diálogo. Idempotente: sólo asigna colores.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo: fondo central del tema.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarRotulos();
            TemarOpciones();
            TemarBotones();
        }

        private void TemarRotulos()
        {
            // Pregunta del diálogo: tinta de dato activa sobre el aire del
            // cuerpo (texto y fuente del constructor intactos).
            lblTitulo.BackColor = Color.Transparent;
            lblTitulo.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarOpciones()
        {
            // Rótulos de opción (glifo nativo del radio pintado por el
            // sistema): tinta activa; sin UseVisualStyleBackColor el radio
            // ignora el BackColor teñido bajo estilos visuales. Sólo color:
            // Checked lo poseen el diseñador y los handlers de opciones.
            rbCatalogo.UseVisualStyleBackColor = false;
            rbCatalogo.ForeColor = SoproTheme.Colors.Ink;
            rbTabulador.UseVisualStyleBackColor = false;
            rbTabulador.ForeColor = SoproTheme.Colors.Ink;

            // Descripciones dentro de cada tarjeta: tono apagado del tema
            // (mismo registro que los rótulos secundarios de los hermanos);
            // el BackColor ambiente sigue al color de su tarjeta.
            lblDescCatalogo.ForeColor = SoproTheme.Colors.Muted;
            lblDescTabulador.ForeColor = SoproTheme.Colors.Muted;

            // Estado inicial de las tarjetas según la opción ya marcada por
            // el diseñador: misma vía que en cada cambio de opción, de modo
            // que ningún color codificado del Designer sobreviva al tema.
            TemarEstadoOpcion(panelOpcion1, rbCatalogo, rbCatalogo.Checked);
            TemarEstadoOpcion(panelOpcion2, rbTabulador, rbTabulador.Checked);
        }

        /// <summary>
        /// Viste una tarjeta de opción y su radio según el estado de
        /// selección: tarjeta marcada con el tinte de selección del tema
        /// (<see cref="SoproTemaPaleta.SelBg"/>) y sin marcar en superficie
        /// blanca. El radio acompaña a su tarjeta (vive en el grupo, no en la
        /// tarjeta, así que sin esto quedaría un parche del fondo del cuerpo
        /// sobre el tinte). Llamado desde los handlers
        /// <c>CheckedChanged</c> existentes: recoloreado puro, idempotente.
        /// </summary>
        private void TemarEstadoOpcion(Panel tarjeta, RadioButton opcion, bool seleccionada)
        {
            Color fondo = seleccionada ? SoproTheme.Colors.SelBg : SoproTheme.Colors.Surface;
            tarjeta.BackColor = fondo;
            opcion.BackColor = fondo;
        }

        private void TemarBotones()
        {
            // Generar: acción primaria de marca, sin borde (mismo patrón que
            // Aplicar en Reajuste de costo y Guardar en Edición del título).
            // Texto/DialogResult/eventos intactos.
            btnGenerar.UseVisualStyleBackColor = false;
            btnGenerar.FlatStyle = FlatStyle.Flat;
            btnGenerar.FlatAppearance.BorderSize = 0;
            btnGenerar.ForeColor = SoproTheme.Colors.OnBrand;
            btnGenerar.BackColor = SoproTheme.Colors.RibbonActive;
            btnGenerar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnGenerar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Generar,
            // con hairline del tema y estados hover/presionado de la paleta
            // (mismo registro que las salidas de los módulos hermanos).
            btnCancelar.UseVisualStyleBackColor = false;
            btnCancelar.FlatStyle = FlatStyle.Flat;
            btnCancelar.FlatAppearance.BorderSize = 1;
            btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            btnCancelar.BackColor = SoproTheme.Colors.Surface;
            btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
