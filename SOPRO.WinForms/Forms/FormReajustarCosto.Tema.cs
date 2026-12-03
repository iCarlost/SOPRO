using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de reajuste de costo (issue #249): viste el cuerpo y
    /// los controles propios del formulario con los tokens de la paleta
    /// activa del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos (Porcentajes #229, Columnas del presupuesto #237).
    ///
    /// Sólo color y relieve: layout, geometría, fuentes, textos,
    /// <c>ClientSize</c>, <c>FormBorderStyle</c>, <c>StartPosition</c>,
    /// <c>AcceptButton</c>/<c>CancelButton</c> y comportamiento quedan
    /// intactos. Nunca toca estado funcional: no muta <c>Value</c>,
    /// <c>DecimalPlaces</c>, <c>ThousandsSeparator</c>, <c>Checked</c>,
    /// <c>Enabled</c>, <c>DialogResult</c> de los botones ni los handlers de
    /// validación/cálculo del constructor.
    ///
    /// No crea controles ni suscribe eventos (sin hooks de esquinas ni de
    /// chrome: <c>SoproDialogTheme</c> no aplica aquí).
    /// </summary>
    internal sealed partial class FormReajustarCosto
    {
        /// <summary>
        /// Aplica el tema al final del constructor, después de fijar
        /// <c>AcceptButton</c>/<c>CancelButton</c>, para que ningún color
        /// quede pisado por el armado del diálogo.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo: fondo central del tema.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarEtiquetas();
            TemarObjetivo();
            TemarGrupo();
            TemarBotones();
        }

        private void TemarEtiquetas()
        {
            // Contexto y monto actual: tinta de dato activa sobre el aire del
            // cuerpo (el texto y la fuente del constructor quedan intactos).
            _lblContexto.BackColor = Color.Transparent;
            _lblContexto.ForeColor = SoproTheme.Colors.Ink;
            _lblActual.BackColor = Color.Transparent;
            _lblActual.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarObjetivo()
        {
            // Rótulo del campo: jerarquía de leyenda (Ink2), mismo registro
            // que los rótulos de captura de los módulos hermanos.
            _lblObjetivo.BackColor = Color.Transparent;
            _lblObjetivo.ForeColor = SoproTheme.Colors.Ink2;

            // Editor numérico: superficie del tema con tinta de dato; el área
            // editable interna y los botones del sistema se alinean con la
            // misma superficie (glifos nativos pintados por el sistema).
            // Value/Maximum/DecimalPlaces/ThousandsSeparator nunca se tocan.
            _nudObjetivo.BackColor = SoproTheme.Colors.Surface;
            _nudObjetivo.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in _nudObjetivo.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;
        }

        private void TemarGrupo()
        {
            // Tarjeta de rubros: superficie del tema; su ForeColor en Ink2
            // viste el rótulo del grupo y las casillas que heredan.
            _grpRubros.BackColor = SoproTheme.Colors.Surface;
            _grpRubros.ForeColor = SoproTheme.Colors.Ink2;

            // Casillas: sólo color (Checked lo posee el constructor).
            // Sin UseVisualStyleBackColor el CheckBox ignora el BackColor
            // teñido; con false, glifo y cara usan los colores del tema.
            foreach (var casilla in new[] { _chkMo, _chkMat, _chkMaq, _chkHer })
            {
                casilla.UseVisualStyleBackColor = false;
                casilla.BackColor = SoproTheme.Colors.Surface;
                casilla.ForeColor = SoproTheme.Colors.Ink2;
            }
        }

        private void TemarBotones()
        {
            // Aplicar: acción primaria de marca, sin borde (mismo patrón que
            // Porcentajes y Columnas). Texto/DialogResult/eventos intactos.
            // Sin UseVisualStyleBackColor=false el botón ignora el BackColor
            // teñido bajo estilos visuales; con false rige la paleta.
            _btnAceptar.UseVisualStyleBackColor = false;
            _btnAceptar.FlatStyle = FlatStyle.Flat;
            _btnAceptar.FlatAppearance.BorderSize = 0;
            _btnAceptar.ForeColor = SoproTheme.Colors.OnBrand;
            _btnAceptar.BackColor = SoproTheme.Colors.RibbonActive;
            _btnAceptar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            _btnAceptar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Aplicar,
            // con hairline del tema y estados hover/presionado de la paleta
            // (mismo registro que las salidas de los módulos hermanos).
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
