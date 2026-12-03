using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema de la calculadora de costo horario (issue #253): viste el chrome
    /// (encabezado, franja de datos del equipo, barra inferior), las páginas,
    /// grupos, etiquetas, editores numéricos y botones con los tokens de la
    /// paleta activa del proceso (<see cref="SoproTheme"/>), coherente con los
    /// tres presets (Azul claro, Grafito claro, Verde claro).
    ///
    /// ALCANCE ESTRICTO: sólo colores y presentación de botones
    /// (FlatStyle/FlatAppearance/UseVisualStyleBackColor). No toca textos,
    /// fuentes, geometría, orden de
    /// tabulación, Visible/Enabled, valores, límites, precisión ni ReadOnly;
    /// no reconstruye ni reparenta controles; no sustituye ningún
    /// <see cref="NumericUpDown"/> ni su TextBox interno (a cada hijo de
    /// <c>nud.Controls</c> sólo se le pinta el BackColor). Los manejadores de
    /// botones, DialogResult y el cálculo (<c>Recalcular</c>) quedan intactos.
    /// La jerarquía es por rol: fórmulas apagadas (Muted), datos menores en
    /// tinta (Ink/Ink2), énfasis monetario y totales en marca (Brand); los
    /// montos nunca usan acentos de estado (AcentoExito/Aviso) y "Estimar" es
    /// un secundario neutro.
    ///
    /// Limitaciones documentadas: la franja de pestañas del
    /// <see cref="TabControl"/> se sigue dibujando por el sistema (sin owner
    /// draw) y el chrome de controles deshabilitados (NUDs y botones "Quitar"
    /// inactivos por vínculo) también lo renderiza el SO; sólo las páginas y
    /// los controles interiores quedan bajo la paleta.
    /// </summary>
    public partial class FormCalculoCostoHorario
    {
        /// <summary>
        /// Aplica el tema. Debe llamarse al final del constructor, después de
        /// <c>ConfigurarVinculos()</c>, para que los 9 controles de vínculo
        /// creados en campo y agregados a sus grupos ya estén parentados. Es
        /// idempotente: puede volver a llamarse sin acumular suscripciones.
        /// </summary>
        internal void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            TemarEncabezado();
            TemarInfo();
            TemarPie();
            TemarPaginas();
            TemarGrupos();
            TemarEtiquetas();
            TemarEditoresNumericos();
            TemarBotones();
            TemarVinculos();
        }

        private void TemarEncabezado()
        {
            // Banda de encabezado: HeaderDark con hairline inferior de cierre.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            lblTitulo.ForeColor = SoproTheme.Colors.OnHeader;

            // Handler estable (método con nombre) para des-suscribir antes de
            // suscribir: no acumula pintados si el tema se aplica de nuevo.
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;
        }

        private void PanelTop_TemaPaint(object? sender, PaintEventArgs e)
        {
            var rect = panelTop.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var pen = new Pen(SoproTheme.Colors.HeaderBottom);
            e.Graphics.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        private void TemarInfo()
        {
            // Franja de datos del equipo: superficie secundaria; rótulos en
            // tinta secundaria y valores en tinta.
            panelInfo.BackColor = SoproTheme.Colors.SecondaryBg;

            foreach (var rótulo in new[] { label1, label2, label3, label4 })
                rótulo.ForeColor = SoproTheme.Colors.Ink2;

            foreach (var valor in new[] { lblClaveVal, lblDescVal, lblPotenciaVal, lblCombVal })
                valor.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarPie()
        {
            // Barra inferior: superficie secundaria con el total en marca.
            panelBottom.BackColor = SoproTheme.Colors.SecondaryBg;
            lblTextoTotal.ForeColor = SoproTheme.Colors.Ink;
            lblCostoTotal.ForeColor = SoproTheme.Colors.Brand;
        }

        private void TemarPaginas()
        {
            // Páginas en superficie del tema (sin fondo visual del sistema);
            // la franja de pestañas sigue siendo dibujada por el SO.
            foreach (var página in new[] { tabResumen, tabCargosFijos, tabConsumos, tabOperacion })
            {
                página.UseVisualStyleBackColor = false;
                página.BackColor = SoproTheme.Colors.Surface;
            }

            panelResumen.BackColor = SoproTheme.Colors.Surface;
        }

        private void TemarGrupos()
        {
            // Grupos de parámetros generales: superficie con rótulo en tinta
            // secundaria; los rótulos de campo (label5..label23) heredan ese
            // color por no fijar ForeColor propio en el Designer.
            foreach (var grupo in new[]
            {
                grpDepreciacion, grpInversion, grpSeguros, grpMantenimiento,
                grpCombustible, grpLubricantes, grpLlantas, grpPiezasEsp, grpOperacion
            })
            {
                grupo.BackColor = SoproTheme.Colors.Surface;
                grupo.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Grupos de totales: rótulo acentuado con la marca. La cifra grande
            // la re-fija TemarEtiquetas (el Designer le fija color propio).
            foreach (var grupoTotal in new[] { grpTotalCF, grpTotalCon })
            {
                grupoTotal.BackColor = SoproTheme.Colors.Surface;
                grupoTotal.ForeColor = SoproTheme.Colors.Brand;
            }
        }

        private void TemarEtiquetas()
        {
            // Totales por tab y total de la barra inferior: énfasis monetario
            // en marca.
            lblTotalCargosFijos.ForeColor = SoproTheme.Colors.Brand;
            lblTotalConsumos.ForeColor = SoproTheme.Colors.Brand;

            // Rótulos de fórmula (los "*Txt" y el enunciado del resumen):
            // apagados, apoyo de lectura sin competir con las cifras.
            foreach (var fórmula in new[]
            {
                lblVmTxt, lblVrTxt, lblVmVrMedioTxt, lblSalarioRealTxt,
                lblDepreciacionTxt, lblInversionTxt, lblSegurosTxt, lblMantenimientoTxt,
                lblCombustibleTxt, lblLubricantesTxt, lblLlantasTxt, lblPiezasEspTxt,
                lblOperacionTxt, lblResFormula
            })
            {
                fórmula.ForeColor = SoproTheme.Colors.Muted;
            }

            // Intermedios menores (Vm, Vr, medio, salario real): datos en tinta.
            foreach (var intermedio in new[] { lblVmVal, lblVrVal, lblVmVrMedioVal, lblSalarioReal })
                intermedio.ForeColor = SoproTheme.Colors.Ink;

            // Salidas por partida (D, Im, Sm, Mn, Co, Lb, Nt, Ae, Po): marca.
            foreach (var salida in new[]
            {
                lblDepreciacion, lblInversion, lblSeguros, lblMantenimiento,
                lblCombustible, lblLubricantes, lblLlantas, lblPiezasEsp, lblOperacion
            })
            {
                salida.ForeColor = SoproTheme.Colors.Brand;
            }

            // Nota normativa: apagada, cursiva intacta del Designer.
            lblNotaOperacion.ForeColor = SoproTheme.Colors.Muted;

            // Resumen: encabezados de sección en tinta; filas en tinta
            // secundaria; montos por partida en tinta; subtotales y total
            // final en marca. Nunca acentos de estado para montos.
            foreach (var encabezado in new[] { lblResA, lblResB, lblResC, lblResTotalTxt })
                encabezado.ForeColor = SoproTheme.Colors.Ink;

            foreach (var fila in new[] { lblResADep, lblResAInv, lblResASeg, lblResAMnt,
                lblResBCom, lblResBLub, lblResBLla, lblResBPie, lblResCOpe })
            {
                fila.ForeColor = SoproTheme.Colors.Ink2;
            }

            foreach (var monto in new[] { lblResADepVal, lblResAInvVal, lblResASegVal,
                lblResAMntVal, lblResBComVal, lblResBLubVal, lblResBLlaVal, lblResBPieVal,
                lblResCOpeVal })
            {
                monto.ForeColor = SoproTheme.Colors.Ink;
            }

            foreach (var subtotal in new[] { lblResATot, lblResATotVal, lblResBTot, lblResBTotVal })
                subtotal.ForeColor = SoproTheme.Colors.Brand;

            lblResTotalVal.ForeColor = SoproTheme.Colors.Brand;
            lblResSep.ForeColor = SoproTheme.Colors.GridLine;
        }

        private void TemarEditoresNumericos()
        {
            // Los 19 editores numéricos: superficie con tinta. A cada hijo
            // interno de nud.Controls (zona de botones +/- y TextBox hospedado)
            // SÓLO se le pinta el BackColor: no se reemplaza el control ni se
            // toca su ForeColor o comportamiento. El chrome de los NUDs
            // deshabilitados por vínculo sigue siendo dibujado por el SO.
            foreach (var nud in new[]
            {
                // Tab A — Cargos Fijos
                nudValorAdquisicion, nudValorLlantas, nudValorPiezasEsp, nudFactorRescate,
                nudVidaEconomica, nudTasaInteres, nudHorasAnio, nudPrimaSeguro, nudFactorManten,
                // Tab B — Consumos
                nudCantCombustible, nudPrecioCombustible, nudCantAceite, nudPrecioAceite,
                nudNumLlantas, nudVidaLlantas, nudVidaPiezasEsp,
                // Tab C — Operación
                nudSalarioOperador, nudFSR, nudHorasTurno
            })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                foreach (Control hijo in nud.Controls)
                    hijo.BackColor = SoproTheme.Colors.Surface;
            }
        }

        private void TemarBotones()
        {
            // Guardar: única acción primaria de marca. UseVisualStyleBackColor
            // se desactiva para que WinForms no ignore el BackColor asignado.
            btnGuardar.UseVisualStyleBackColor = false;
            btnGuardar.FlatAppearance.BorderSize = 0;
            btnGuardar.ForeColor = SoproTheme.Colors.OnBrand;
            btnGuardar.BackColor = SoproTheme.Colors.RibbonActive;
            btnGuardar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnGuardar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Secundarios neutros (Cancelar, Restaurar, Estimar y los 6 de
            // vínculo): superficie con hairline y estados suaves. Estimar es
            // un comando de ayuda neutro a propósito: el acento informativo
            // carece de contraste sobre la superficie en los presets claros.
            foreach (var botón in new[]
            {
                btnCancelar, btnRestaurarDefecto, btnEstimarCombustible,
                btnVincularCombustible, btnQuitarCombustible,
                btnVincularAceite, btnQuitarAceite,
                btnVincularOperador, btnQuitarOperador
            })
            {
                botón.UseVisualStyleBackColor = false;
                botón.FlatStyle = FlatStyle.Flat;
                botón.FlatAppearance.BorderSize = 1;
                botón.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
                botón.ForeColor = SoproTheme.Colors.Ink2;
                botón.BackColor = SoproTheme.Colors.Surface;
                botón.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
                botón.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
            }
        }

        private void TemarVinculos()
        {
            // Estado del vínculo (clave o "Sin vínculo"/"no disponible"): el
            // texto lo poseen los manejadores; el color es tinta secundaria
            // siempre, sin codificar estado por color.
            lblVinculoCombustible.ForeColor = SoproTheme.Colors.Ink2;
            lblVinculoAceite.ForeColor = SoproTheme.Colors.Ink2;
            lblVinculoOperador.ForeColor = SoproTheme.Colors.Ink2;
        }
    }
}
