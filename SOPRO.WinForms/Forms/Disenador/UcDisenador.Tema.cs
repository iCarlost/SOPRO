// ============================================================
// Tema del diseñador PDF — UcDisenador (issue #233).
// ============================================================
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Forms.Disenador;
using static SOPRO.WinForms.Helpers.SoproTheme;

namespace SOPRO.WinForms.Forms
{
    public partial class UcDisenador
    {
        // ── Tema (issue #233) ─────────────────────────────────────────────────
        // Seam de tema IDEMPOTENTE del diseñador PDF: viste toolbar, panel de
        // propiedades y chrome circundante con los tokens del preset activo.
        // Se llama al crearse (tras la inicialización actual) y puede reapli-
        // carse desde el formulario exterior sobre una instancia existente
        // SIN Inicializar, Guardar, ReLayout, cambios de pestaña ni eventos de
        // datos. Es CROMÁTICO a propósito: las fuentes y paddings ya los
        // establece AplicarEstilos en el constructor (reasignar Font en cada
        // reaplicación crearía instancias nuevas y puede re-medir la banda),
        // así que aquí solo se asignan colores y se lee el estado corriente.
        //
        // La banda del toolbar y las franjas conservan el chrome OSCURO del
        // diseñador, ahora con tokens del preset (HeaderDark + OnHeader /
        // SubtitleText / SidebarActive), de modo que los tres presets
        // garantizan ≥4.5:1 en cada rótulo.
        //
        // Preserva deliberadamente:
        //   - CanvasPanel completo: papel blanco, regla/cuadrícula, selección,
        //     handles, elementos y sus colores del usuario.
        //   - La muestra de color btnColor: es un color ELEGIDO por el
        //     usuario; solo se afina su borde, nunca su relleno. Por eso este
        //     método NO reutiliza AplicarEstilos.
        //   - El estado de Snap: se re-expresa leyendo el estado actual
        //     (Checked), con los mismos tokens que usa TsBtnSnap_Click; sin
        //     tocar Checked ni comportamiento.
        public void AplicarTema()
        {
            tsToolbar.BackColor = Colors.HeaderDark;
            tsToolbar.Renderer  = new DarkToolStripRenderer();

            void L(ToolStripLabel l) { l.ForeColor = Colors.SubtitleText; }
            void B(ToolStripButton b) { b.ForeColor = Colors.OnHeader; }
            void D(ToolStripDropDownButton d) { d.ForeColor = Colors.OnHeader; }

            L(tsLblSecInsertar);
            foreach (var btn in new[] { tsBtnTexto, tsBtnEtiqueta, tsBtnImagen, tsBtnSnap }) B(btn);
            D(tsDdZona); D(tsDdEditar); D(tsDdOrden);

            // Opciones de los menús desplegables: texto claro legible sobre
            // el fondo oscuro que pinta el renderer del diseñador.
            foreach (var dd in new[] { tsDdZona, tsDdEditar, tsDdOrden })
                foreach (ToolStripItem opcion in dd.DropDownItems)
                    opcion.ForeColor = Colors.OnHeader;

            // Snap comunica su estado con color propio (tinte claro de ítem
            // activo / subtítulo apagado): se restaura tras el estilo base
            // para que retematizar no borre la señal — misma regla que
            // TsBtnSnap_Click, sin tocar Checked.
            tsBtnSnap.ForeColor = tsBtnSnap.Checked ? Colors.SidebarActive : Colors.SubtitleText;

            pnlProps.BackColor       = Colors.Surface;
            pnlCampos.BackColor      = Colors.Surface;
            pnlPropsHeader.BackColor = Colors.HeaderDark;
            lblPropsTitle.ForeColor  = Colors.OnHeader;
            lblSinSeleccion.ForeColor = Colors.Muted;
            foreach (var l in new[] { lblContenido, lblFuente, lblTamano, lblColor, lblAlineacion })
                l.ForeColor = Colors.Ink2;
            chkNegrita.UseVisualStyleBackColor = false;
            chkNegrita.BackColor = Colors.Surface; chkNegrita.ForeColor = Colors.Ink2;
            chkCursiva.UseVisualStyleBackColor = false;
            chkCursiva.BackColor = Colors.Surface; chkCursiva.ForeColor = Colors.Ink2;
            txtContenido.BackColor = Colors.Surface; txtContenido.ForeColor = Colors.Ink;
            cboFuente.BackColor = Colors.Surface;     cboFuente.ForeColor = Colors.Ink;
            cboAlineacion.BackColor = Colors.Surface; cboAlineacion.ForeColor = Colors.Ink;
            numTamano.BackColor = Colors.Surface; numTamano.ForeColor = Colors.Ink;
            if (numTamano.Controls.Count > 0) numTamano.Controls[0].BackColor = Colors.Surface;
            // Nunca el relleno de btnColor (color del usuario): solo el borde.
            btnColor.FlatAppearance.BorderColor = Colors.SurfaceBorder;
            lblSeparador.BackColor = Colors.SurfaceBorder;
            lblPosicion.ForeColor = Colors.Muted;
            lblZOrder.ForeColor   = Colors.Muted;

            pnlMain.BackColor    = Colors.BgTint2;
            pnlVista.BackColor   = Colors.BgTint2;
            pnlDetalle.BackColor = Colors.BgTint2;

            foreach (var lbl in new[] { lblFranjaEnc, lblFranjaPie })
            { lbl.BackColor = Colors.HeaderDark; lbl.ForeColor = Colors.OnHeader; }
            foreach (var ind in new[] { lblIndicadorEnc, lblIndicadorPie })
            { ind.ForeColor = Colors.SubtitleText; ind.BackColor = Color.Transparent; }
        }
    }
}
