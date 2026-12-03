using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de rendimiento (issue #265): viste el cuerpo y los
    /// controles propios del formulario con los tokens de la paleta activa
    /// del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos (Reajuste de costo #249, Porcentajes #229).
    ///
    /// Sólo color y relieve: layout, geometría, fuentes, textos,
    /// <c>ClientSize</c>, <c>FormBorderStyle</c>, <c>StartPosition</c>,
    /// <c>AcceptButton</c>/<c>CancelButton</c> y comportamiento quedan
    /// intactos. Nunca toca estado funcional: no muta los textos dinámicos
    /// (el nombre del insumo lo fija el constructor), ni los valores de los
    /// editores (los poseen el constructor y los handlers TextChanged),
    /// ni <c>Cantidad</c>, ni la validación del Aceptar, ni
    /// <see cref="ActualizarRendimiento"/>/<see cref="ActualizarInverso"/> ni
    /// los handlers de click.
    ///
    /// No crea controles ni suscribe eventos. Idempotente: puede volver a
    /// llamarse sin acumular nada.
    /// </summary>
    public partial class FormRendimiento
    {
        /// <summary>
        /// Aplica el tema tras <see cref="InitializeComponent"/> y antes de
        /// fijar el texto y los valores iniciales del constructor, para que
        /// ningún color quede pisado por el armado del diálogo.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo: fondo central del tema.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarContexto();
            TemarCampos();
            TemarBotones();
        }

        private void TemarContexto()
        {
            // Nombre del insumo: tinta de dato activa sobre el aire del
            // cuerpo (el texto dinámico y la fuente del Designer quedan
            // intactos). AutoEllipsis sigue recortando con puntos cuando el
            // nombre no cabe.
            lblNombre.BackColor = Color.Transparent;
            lblNombre.ForeColor = SoproTheme.Colors.Ink;

            // Rótulos de campo: jerarquía de leyenda (Ink2), apagados pero
            // legibles sobre el fondo central en los tres presets, mismo
            // registro que los rótulos de captura de los módulos hermanos.
            // La negrita que les dio el Designer no se toca.
            lblRendH.BackColor = Color.Transparent;
            lblRendH.ForeColor = SoproTheme.Colors.Ink2;
            lbl1RH.BackColor = Color.Transparent;
            lbl1RH.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarCampos()
        {
            // Editores: superficie del tema con tinta de dato. El valor
            // inicial y la sincronización recíproca (TextChanged) los posee
            // el formulario: aquí sólo color.
            txtRendMedio.BackColor = SoproTheme.Colors.Surface;
            txtRendMedio.ForeColor = SoproTheme.Colors.Ink;
            txt1RMedio.BackColor = SoproTheme.Colors.Surface;
            txt1RMedio.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarBotones()
        {
            // Aceptar: acción primaria de marca, sin borde (mismo patrón que
            // ReajustarCosto y Porcentajes). Texto/DialogResult/eventos
            // intactos. Sin UseVisualStyleBackColor=false el botón ignora el
            // BackColor teñido bajo estilos visuales; con false rige la
            // paleta.
            btnAceptar.UseVisualStyleBackColor = false;
            btnAceptar.FlatStyle = FlatStyle.Flat;
            btnAceptar.FlatAppearance.BorderSize = 0;
            btnAceptar.ForeColor = SoproTheme.Colors.OnBrand;
            btnAceptar.BackColor = SoproTheme.Colors.RibbonActive;
            btnAceptar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnAceptar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Aceptar,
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
