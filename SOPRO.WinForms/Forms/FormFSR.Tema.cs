using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del módulo FSR (issue #217): viste el chrome y los controles propios
    /// del formulario con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets
    /// (Azul claro, Grafito claro, Verde claro).
    ///
    /// NO toca el cálculo, la persistencia de parámetros, la aplicación al
    /// proyecto ni los formatos de exportación PDF/Excel. Tampoco modifica el
    /// título editable: fuente y color de <c>lblTitulo</c> los posee
    /// <see cref="EditableReportTitleHelper"/>, que se engancha más adelante en
    /// el constructor. El color de <c>lblDNLAVal</c> lo posee en exclusiva
    /// <c>ActualizarUI()</c> (advertencia Roja / normal de paleta): aquí nunca
    /// se asigna, ni siquiera dentro del repasado genérico de valores.
    /// </summary>
    public partial class FormFSR
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse tras <see cref="InitializeComponent"/>
        /// y ANTES de hospedar el chrome flotante, porque el host toma el
        /// <see cref="Form.BackColor"/> como fondo del aire de la tarjeta.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo de la ventana: fondo central del tema (lo usa también el
            // ChromeFlotanteHost como aire alrededor de header y barra inferior).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarCuerpo();
            TemarPie();
            TemarEntradas();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            // lblTitulo no se toca: su fuente/color los fija el helper del
            // título editable (configurado o fallback sobre HeaderDark).
            lblSubtitulo.BackColor = Color.Transparent;
            lblSubtitulo.ForeColor = SoproTheme.Colors.SubtitleText;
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

        private void TemarCuerpo()
        {
            panelMain.BackColor = SoproTheme.Colors.CenterBg;

            // Grupos de parámetros: superficie del tema; su ForeColor en Ink2
            // viste los rótulos que heredan (Designer no les fija color).
            foreach (var grupo in new[]
            {
                grpBasicos, grpDiasPagados, grpDiasNL, grpIMSS,
                grpDiasCalc, grpIMSSCalc, grpIFCalc
            })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // El grupo FSR Final mantiene su rótulo acentuado del Designer,
            // resuelto contra la marca activa de la paleta.
            grpFSRCalc.BackColor = SoproTheme.Colors.Surface;
            grpFSRCalc.ForeColor = SoproTheme.Colors.Brand;

            // Rótulos y valores de los grupos de resultados: apagado/tinta.
            // lblDNLAVal queda EXCLUIDO del repasado: su color lo fija
            // ActualizarUI() según la advertencia de días no laborados.
            foreach (var grupo in new[] { grpDiasCalc, grpIMSSCalc, grpIFCalc, grpFSRCalc })
            {
                foreach (Control control in grupo.Controls)
                {
                    if (control is not Label etiqueta) continue;
                    var nombre = etiqueta.Name;

                    if (nombre.EndsWith("Val", StringComparison.Ordinal)
                        && !ReferenceEquals(etiqueta, lblDNLAVal))
                    {
                        etiqueta.ForeColor = SoproTheme.Colors.Brand;
                    }
                    else if (nombre.EndsWith("Txt", StringComparison.Ordinal))
                    {
                        etiqueta.ForeColor = SoproTheme.Colors.Ink2;
                    }
                }
            }

            // Rótulo de fórmula final: acento de marca (así lo definía el
            // Designer), resuelto contra la paleta activa.
            lblFSRTxt.ForeColor = SoproTheme.Colors.Brand;
        }

        private void TemarPie()
        {
            panelBottom.BackColor = SoproTheme.Colors.SecondaryBg;

            // Resultado grande y su rótulo: acento de marca sobre la barra.
            lblTextoFSR.ForeColor = SoproTheme.Colors.Brand;
            lblResultadoFSR.ForeColor = SoproTheme.Colors.Brand;
            lblUnidadFSR.ForeColor = SoproTheme.Colors.Muted;

            // Aplicar: acción primaria de marca.
            btnAplicar.FlatAppearance.BorderSize = 0;
            btnAplicar.ForeColor = SoproTheme.Colors.OnBrand;
            btnAplicar.BackColor = SoproTheme.Colors.RibbonActive;
            btnAplicar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnAplicar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Restaurar: secundario neutral, superficie clara con hairline.
            btnRestaurar.FlatAppearance.BorderSize = 1;
            btnRestaurar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnRestaurar.ForeColor = SoproTheme.Colors.Ink2;
            btnRestaurar.BackColor = SoproTheme.Colors.Surface;
            btnRestaurar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnRestaurar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;

            // Cerrar: destructiva, relleno Error con primer plano OnBrand. La
            // paleta no define hover para Error; el escalón profundo de la
            // paleta queda para el presionado.
            btnCerrar.FlatAppearance.BorderSize = 0;
            btnCerrar.ForeColor = SoproTheme.Colors.OnBrand;
            btnCerrar.BackColor = SoproTheme.Colors.Error;
            btnCerrar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.Error;
            btnCerrar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;
        }

        private void TemarEntradas()
        {
            // Editores numéricos: superficie del tema (neutral clara en los
            // tres presets) con tinta; los botones +/- los tiñe el sistema,
            // se alinean con la misma superficie.
            foreach (var nud in new[]
            {
                nudDiasCalendario, nudSalarioNominal, nudSalarioMinimo, nudAnio,
                nudHorasJornada, nudDiasAguinaldo, nudDiasVacaciones, nudPrimaVacacional,
                nudDiasDominical, nudPctDominical, nudOtrosDiasPagados, nudDiasDescanso,
                nudDiasFestivos, nudDiasContrato, nudDiasSindicato, nudDiasEnfermedad,
                nudDiasClima, nudDiasArrastre, nudDiasGuardia, nudOtrosDiasNL,
                nudPctGuarderias, nudPctRetiro, nudPctRiesgos, nudPctINFONAVIT,
                nudPctNomina, nudOtrosImpuestos
            })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                if (nud.Controls.Count > 0)
                    nud.Controls[0].BackColor = SoproTheme.Colors.Surface;
            }

            // Selectores: superficie del tema con tinta, sin relieve nativo.
            foreach (var combo in new[] { cboSemestre, cboJornada })
            {
                combo.FlatStyle = FlatStyle.Flat;
                combo.BackColor = SoproTheme.Colors.Surface;
                combo.ForeColor = SoproTheme.Colors.Ink;
            }
        }
    }
}
