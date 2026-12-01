// ============================================================
// Tema del chrome de FormPlantillaReporte (issue #233).
// ============================================================
using System.Windows.Forms;
using static SOPRO.WinForms.Helpers.SoproTheme;

namespace SOPRO.WinForms.Forms
{
    public partial class FormPlantillaReporte
    {
        // ── Tema (issue #233) ────────────────────────────────────────────────
        // Viste el chrome del formulario y del editor clásico con los tokens
        // del preset activo (ClaroAzul / Grafito / ClaroVerde). Solo superfi-
        // cie: no crea controles, no cambia geometría, fuentes, paddings,
        // pestañas, eventos ni datos, y nunca toca las vistas previas del
        // documento (pintadas blanco/negro intactas) ni inicializa o abre el
        // diseñador PDF. Se llama tras CargarPlantilla y es reaplicable:
        // solo asigna colores. Los botones conservan su FlatStyle original
        // (Standard salvo Guardar/Cerrar, ya planos en el Designer) para no
        // alterar el estado visual de los controles.
        private void AplicarTema()
        {
            BackColor = Colors.CenterBg;

            // Cuerpos de pestaña: sin fondo visual nativo para que el tinte
            // del tema se aplique (la banda de pestañas sigue siendo nativa).
            foreach (var pagina in new[] { tabEncPie, tabDatos, tabDisenadorPdf })
            {
                pagina.UseVisualStyleBackColor = false;
                pagina.BackColor = Colors.Surface;
            }

            panelBottom.BackColor = Colors.SecondaryBg;

            foreach (var grp in new[] { grpEncabezado, grpPie, grpEditorZona, grpFormato, grpDatosProyecto })
            { grp.BackColor = Colors.Surface; grp.ForeColor = Colors.Ink; }

            foreach (var lbl in new[]
            {
                lblZonasEnc, lblAltEnc, lblZonasPie, lblAltPie,
                lblTipoZona, lblContenido, lblCamposDisp,
                lblFuente, lblTamaño, lblAlineacion,
                lblElabaro, lblReviso, lblAutorizo, lblDependencia,
                lblNumContrato, lblLicitacion, lblTextoLibre1, lblTextoLibre2
            })
                lbl.ForeColor = Colors.Ink2;
            lblCamposInfo.ForeColor = Colors.Brand;
            lblRutaImagen.ForeColor = Colors.Muted;

            panelTexto.BackColor  = Colors.Surface;
            panelImagen.BackColor = Colors.Surface;

            foreach (var txt in new[]
            {
                txtContenidoZona, txtElabaro, txtReviso, txtAutorizo,
                txtDependencia, txtNumContrato, txtLicitacion,
                txtTextoLibre1, txtTextoLibre2
            })
            { txt.BackColor = Colors.Surface; txt.ForeColor = Colors.Ink; }

            foreach (var cbo in new[] { cboTipoZona, cboFuente, cboAlineacion })
            { cbo.BackColor = Colors.Surface; cbo.ForeColor = Colors.Ink; }

            foreach (var nud in new[] { nudAltEncabezado, nudAltPie, nudTamaño })
            {
                nud.BackColor = Colors.Surface; nud.ForeColor = Colors.Ink;
                // Los botones +/- los pinta el sistema: se tiñen con el campo.
                if (nud.Controls.Count > 0) nud.Controls[0].BackColor = Colors.Surface;
            }

            lstCampos.BackColor = Colors.Surface; lstCampos.ForeColor = Colors.Ink;

            foreach (var chk in new[] { chkNegrita, chkCursiva })
            {
                // Sin UseVisualStyleBackColor en false el CheckBox ignora el
                // BackColor teñido (misma regla que CatalogoTema).
                chk.UseVisualStyleBackColor = false;
                chk.BackColor = Colors.Surface; chk.ForeColor = Colors.Ink2;
            }

            EstiloBotonNeutro(btnInsertarCampo);
            EstiloBotonNeutro(btnSeleccionarImagen);
            btnGuardar.BackColor = Colors.RibbonActive;
            btnGuardar.ForeColor = Colors.OnBrand;
            btnGuardar.FlatAppearance.BorderSize = 0;
            btnGuardar.FlatAppearance.MouseOverBackColor = Colors.BrandHover;
            btnGuardar.FlatAppearance.MouseDownBackColor = Colors.RibbonDown;
            btnCerrar.BackColor = Colors.Surface;
            btnCerrar.ForeColor = Colors.Ink2;
            btnCerrar.FlatAppearance.BorderSize = 1;
            btnCerrar.FlatAppearance.BorderColor = Colors.SurfaceBorder;
            btnCerrar.FlatAppearance.MouseOverBackColor = Colors.HoverBg;
            btnCerrar.FlatAppearance.MouseDownBackColor = Colors.SelBg;

            // Resaltado de zona activa: se recalcula contra _zonaActual, así
            // que reaplicar el tema conserva el estado seleccionado.
            PintarBotonesZona();

            // Diseñador PDF: mismo seam sobre la instancia ya creada, sin
            // inicializarla ni guardar (si aún no existe, él mismo se viste
            // en su constructor al crearse perezosamente).
            _ucDisenador?.AplicarTema();
        }

        // Botones de comando neutros (FlatStyle Standard del Designer): solo
        // colores; el hover nativo del sistema se conserva.
        private void EstiloBotonNeutro(Button btn)
        {
            btn.UseVisualStyleBackColor = false;
            btn.BackColor = Colors.Surface;
            btn.ForeColor = Colors.Ink2;
        }

        // Colores por estado de los botones de zona: inactivo en superficie,
        // activo con el acento de marca (texto OnBrand). Lo usa
        // SeleccionarZona al cambiar de zona y AplicarTema al reaplicar; es
        // idempotente y no cambia FlatStyle ni geometría.
        private void PintarBotonesZona()
        {
            foreach (var btn in new[] { btnEncIzq, btnEncCen, btnEncDer, btnPieIzq, btnPieCen, btnPieDer })
            {
                bool activo = btn == BotonZona(_zonaActual);
                btn.UseVisualStyleBackColor = false;
                btn.BackColor = activo ? Colors.RibbonActive : Colors.Surface;
                btn.ForeColor = activo ? Colors.OnBrand : Colors.Ink2;
            }
        }

        private Button BotonZona(string zona) => zona switch
        {
            "EncIzq" => btnEncIzq, "EncCen" => btnEncCen, "EncDer" => btnEncDer,
            "PieIzq" => btnPieIzq, "PieCen" => btnPieCen, "PieDer" => btnPieDer,
            _ => btnEncCen
        };
    }
}
