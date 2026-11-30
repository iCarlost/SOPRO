using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo de Porcentajes (issue #229): viste el chrome y los
    /// controles propios del formulario con los tokens de la paleta activa
    /// del proceso (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro) y con los módulos hermanos
    /// (Indirectos #205, Financiamiento #219, Utilidad #215, FSR #217).
    ///
    /// NO toca el cálculo, la persistencia (Aplicar/Cancelar), la carga desde
    /// Indirectos ni el servicio de vista previa: sólo colores (y los estados
    /// de relieve de los botones, ya planos en el Designer). Nunca toca
    /// Value/Minimum/Maximum/DecimalPlaces de los editores numéricos, Checked
    /// de casillas y radios, Enabled, TabIndex, textos, DialogResult ni el
    /// modo de cálculo. El título es estático (no existe helper de título
    /// editable en este módulo): se viste con <see cref="SoproTheme.Colors.OnHeader"/>,
    /// mismo registro que el encabezado de Indirectos.
    /// </summary>
    public partial class FormPorcentajes
    {
        /// <summary>
        /// Aplica el tema. En esta costura (#229) corre DESPUÉS de hospedar el
        /// chrome flotante: el <see cref="Form.BackColor"/> ya fue fijado a
        /// <c>CenterBg</c> en el constructor ANTES de
        /// <c>AplicarSuperficiesRedondeadas</c>, para que el host capturara el
        /// aire temático de la tarjeta. Aquí se reafirma (idempotente, mismo
        /// token) y se viste el resto. Idempotente: puede volver a llamarse.
        /// </summary>
        internal void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarGrupos();
            TemarPreview();
            TemarBotones();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // Título estático (sin helper de título editable en este módulo):
            // primer plano del encabezado de diálogo, resuelto contra la
            // paleta activa (blanco / casi blanco, ≥12:1 sobre HeaderDark).
            lblTitulo.BackColor = Color.Transparent;
            lblTitulo.ForeColor = SoproTheme.Colors.OnHeader;
        }

        /// <summary>
        /// Handler estable (método con nombre) para poder des-suscribirlo antes
        /// de suscribirlo: no acumula pintados si el tema se aplica de nuevo.
        /// </summary>
        private void PanelTop_TemaPaint(object? sender, PaintEventArgs e)
        {
            var rect = panelTop.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var pen = new Pen(SoproTheme.Colors.HeaderBottom);
            e.Graphics.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        private void TemarGrupos()
        {
            // Tarjetas de captura: superficie del tema; su ForeColor en Ink2
            // viste el rótulo del grupo y los rótulos que heredan (el Designer
            // no les fija color). ≥5:1 de rótulo sobre el blanco en los tres
            // presets.
            foreach (var grupo in new[] { grpReferencia, grpPorcentajes, grpModoCalculo })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Editores numéricos: superficie del tema con tinta; el área
            // editable interna y los botones +/- del sistema se alinean con
            // la misma superficie (los glifos nativos siguen pintados por el
            // sistema). Value/Min/Max/Decimals nunca se tocan: los editores
            // deshabilitados por casilla conservan su render apagado nativo.
            foreach (var nud in new[] { nudCDRef, nudOC, nudCampo, nudFin, nudUtil, nudCargos })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                foreach (Control hijo in nud.Controls)
                    hijo.BackColor = SoproTheme.Colors.Surface;
            }

            // Casillas de porcentaje y radios del modo de cálculo: sólo color
            // (Checked, Enabled, TabIndex y el modo los posee la carga del
            // proyecto). Glifos nativos intactos; UseVisualStyleBackColor ya
            // usa el BackColor temático sin cambio de FlatStyle.
            foreach (var casilla in new[] { chkOC, chkCampo, chkFin, chkUtil, chkCargos })
            {
                casilla.BackColor = SoproTheme.Colors.Surface;
                casilla.ForeColor = SoproTheme.Colors.Ink2;
            }

            rbSobreCD.BackColor = SoproTheme.Colors.Surface;
            rbSobreCD.ForeColor = SoproTheme.Colors.Ink2;
            rbAcumulables.BackColor = SoproTheme.Colors.Surface;
            rbAcumulables.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarPreview()
        {
            // Tarjeta de vista previa: superficie del tema; el rótulo del
            // grupo y cualquier rótulo sin color propio heredan Ink2.
            grpPreview.BackColor = SoproTheme.Colors.Surface;
            grpPreview.ForeColor = SoproTheme.Colors.Ink2;

            // Rótulos de fila: apagado pero legible (≥5:1 sobre el blanco en
            // los tres presets), jerarquía por debajo del dato.
            foreach (var rotulo in new[]
            {
                lblCDLabel, lblOCLabel, lblCampoLabel, lblFinLabel, lblUtilLabel,
                lblCALabel, lblSub1Label, lblSub2Label, lblSub3Label, lblPUTotalLabel
            })
            {
                rotulo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Montos, subtotales y costo directo: tinta de dato activa.
            foreach (var valor in new[]
            {
                lblCDValor, lblOCMonto, lblCampoMonto, lblFinMonto, lblUtilMonto,
                lblCargosMonto, lblSub1Valor, lblSub2Valor, lblSub3Valor
            })
            {
                valor.ForeColor = SoproTheme.Colors.Ink;
            }

            // Resultado final (Precio Unitario): acento de marca, mismo
            // registro que los resultados de FSR (≥7:1 sobre el blanco en los
            // tres presets). lblSeparador queda intacto: no tiene contenido
            // ni color propio en el Designer.
            lblPUValor.ForeColor = SoproTheme.Colors.Brand;
        }

        private void TemarBotones()
        {
            // Aplicar: acción primaria de marca (mismo patrón que FSR y el
            // cromo de diálogos). Texto/DialogResult/eventos intactos.
            btnAplicar.FlatAppearance.BorderSize = 0;
            btnAplicar.ForeColor = SoproTheme.Colors.OnBrand;
            btnAplicar.BackColor = SoproTheme.Colors.RibbonActive;
            btnAplicar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnAplicar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Desde Indirectos: secundario con hairline (el Designer lo deja
            // oculto; se viste igual para conservar su semántica si se
            // muestra). Visible/estado/eventos intactos.
            btnDesdeIndirectos.FlatAppearance.BorderSize = 1;
            btnDesdeIndirectos.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnDesdeIndirectos.ForeColor = SoproTheme.Colors.Ink2;
            btnDesdeIndirectos.BackColor = SoproTheme.Colors.Surface;
            btnDesdeIndirectos.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnDesdeIndirectos.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;

            // Cancelar: salida neutral, apagada sin competir con Aplicar
            // (mismo registro que las salidas de los módulos hermanos).
            btnCancelar.FlatAppearance.BorderSize = 1;
            btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            btnCancelar.BackColor = SoproTheme.Colors.Surface;
            btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
