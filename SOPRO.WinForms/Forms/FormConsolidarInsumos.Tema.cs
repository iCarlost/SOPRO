using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de consolidación de insumos (issue #247): viste el
    /// chrome y los controles propios del diálogo con los tokens de la paleta
    /// activa del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos de la familia de insumos (#241 selector, #243 selector APU,
    /// #245 exportación).
    ///
    /// Sólo colores y estados de relieve: layout absoluto, geometrías,
    /// fuentes, textos, tamaño de ventana, <c>Text</c>,
    /// <c>FormBorderStyle</c> y comportamiento quedan intactos. Nunca toca
    /// estado funcional: no llama a <c>ActualizarResumen</c>/
    /// <c>ActualizarImpacto</c> ni a la fábrica de preview, no muta
    /// <c>DataSource</c>/<c>DisplayMember</c>/<c>Items</c>/
    /// <c>SelectedIndex</c> del combo ni de la lista, <c>DialogResult</c>,
    /// <c>AcceptButton</c>/<c>CancelButton</c>, la validación ni el servicio.
    /// Es idempotente: puede volver a llamarse sin acumular pintados ni
    /// suscripciones.
    ///
    /// Exclusiones deliberadas:
    /// - La lista y el combo conservan su resaltado de selección y
    ///   desplazamiento NATIVOS: sin <c>DrawMode</c> propietario ni colores de
    ///   selección propios (aquí sólo fondo/tinta de reposo y relieve plano).
    /// - El resumen y el panel de impacto son DATOS neutros: tinta sobre
    ///   superficie, sin semántica de éxito/error (el conteo de impactos no
    ///   es una advertencia).
    /// </summary>
    public partial class FormConsolidarInsumos
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse al final del constructor, DESPUÉS de
        /// <c>ActualizarResumen</c> y de la selección inicial del combo (que
        /// dispara el primer preview): aquí sólo se asignan estilos, así que
        /// el primer render ya sale vestido y el tema no pisa el estado
        /// inicial.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (aire alrededor del
            // pozo de lista y del panel de impacto).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarTextos();
            TemarLista();
            TemarCombo();
            TemarImpacto();
            TemarBotones();
        }

        private void TemarTextos()
        {
            // Título del diálogo: tinta activa sobre el cuerpo. Fuente y
            // texto (incluido el nombre del tipo) intactos.
            _lblTitulo.BackColor = Color.Transparent;
            _lblTitulo.ForeColor = SoproTheme.Colors.Ink;

            // Resumen: rótulo apagado pero legible (≥5:1 en los tres
            // presets). Su texto lo escribe ActualizarResumen: aquí sólo
            // color.
            _lblResumen.ForeColor = SoproTheme.Colors.Muted;

            // Rótulos de sección: tinta secundaria, mismo registro que los
            // rótulos de los módulos hermanos. Texto y negrita intactos.
            _lblLista.ForeColor = SoproTheme.Colors.Ink2;
            _lblBase.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarLista()
        {
            // Pozo de elementos seleccionados: superficie del tema con
            // tinta. El resaltado de selección, el desplazamiento, el
            // scrollbar y el borde nativo quedan tal cual (sin DrawMode
            // propietario); DataSource/DisplayMember/HorizontalScrollbar
            // intactos.
            _lstSeleccionados.BackColor = SoproTheme.Colors.Surface;
            _lstSeleccionados.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarCombo()
        {
            // Selector del elemento base: sólo color y relieve plano; nunca
            // Items, DisplayMember ni SelectedIndex (el índice 0 lo fijó el
            // constructor y el cambio lo posee ActualizarImpacto). El
            // desplegable queda nativo.
            _cboBase.FlatStyle = FlatStyle.Flat;
            _cboBase.BackColor = SoproTheme.Colors.Surface;
            _cboBase.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarImpacto()
        {
            // Panel de impacto: superficie del tema con tinta de dato. El
            // borde FixedSingle nativo se conserva (su color lo pinta el
            // sistema). Texto neutro: el conteo es dato, no advertencia; el
            // texto lo escribe ActualizarImpacto y aquí nunca se toca.
            _lblImpacto.BackColor = SoproTheme.Colors.Surface;
            _lblImpacto.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarBotones()
        {
            // Consolidar: acción primaria de marca. Texto, DialogResult,
            // AcceptButton y la validación de su Click intactos.
            _btnAceptar.UseVisualStyleBackColor = false;
            _btnAceptar.FlatStyle = FlatStyle.Flat;
            _btnAceptar.FlatAppearance.BorderSize = 0;
            _btnAceptar.ForeColor = SoproTheme.Colors.OnBrand;
            _btnAceptar.BackColor = SoproTheme.Colors.RibbonActive;
            _btnAceptar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            _btnAceptar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con la primaria
            // (mismo registro que las salidas de los módulos hermanos).
            // DialogResult y CancelButton intactos.
            _btnCancelar.UseVisualStyleBackColor = false;
            _btnCancelar.FlatStyle = FlatStyle.Flat;
            _btnCancelar.FlatAppearance.BorderSize = 1;
            _btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            _btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            _btnCancelar.BackColor = SoproTheme.Colors.Surface;
            _btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            _btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
