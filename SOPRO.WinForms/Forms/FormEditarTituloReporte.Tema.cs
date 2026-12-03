using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de edición del título del reporte (issue #259): viste
    /// el cuerpo y los controles propios del formulario con los tokens de la
    /// paleta activa del proceso (<see cref="SoproTheme"/>), coherente con los
    /// tres presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos (Reajuste de costo #249, Exportar #245, Porcentajes #229).
    ///
    /// Sólo color y relieve: layout, geometría, fuentes, textos,
    /// <c>ClientSize</c>, <c>FormBorderStyle</c>, <c>StartPosition</c>,
    /// <c>AcceptButton</c>/<c>CancelButton</c>, <c>DialogResult</c>, eventos y
    /// comportamiento quedan intactos. Nunca toca estado funcional: no muta
    /// <c>Value</c>, <c>Checked</c>, <c>Text</c> de editores, ni el estado de
    /// configuración del título (<c>_colorTexto</c> y propiedades públicas).
    ///
    /// La ficha de color (<c>btnColor</c>) y la muestra de vista previa
    /// (<c>lblPreview</c>) son ajenas al tema: representan la configuración
    /// elegida por el usuario, así que no se re-colorean aquí (el área interna
    /// de <c>nud.Controls</c> sólo recibe <c>BackColor</c>). El diálogo de
    /// color nativo no se tematiza.
    /// </summary>
    public partial class FormEditarTituloReporte
    {
        /// <summary>
        /// Aplica el tema al final del constructor, después de cargar la
        /// configuración inicial y de <c>RefreshPreview</c>, para que ningún
        /// color quede pisado por el armado del diálogo.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo: fondo central del tema.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarRotulos();
            TemarEditores();
            TemarCasillas();
            TemarVistaPrevia();
            TemarBotones();
        }

        private void TemarRotulos()
        {
            // Rótulos de captura ("Título:", "Fuente:", "Tamaño:"): jerarquía
            // de leyenda (Ink2), mismo registro que los rótulos de los módulos
            // hermanos. Sólo toca los rótulos propios del cuerpo: la muestra
            // de vista previa vive dentro del grupo y jamás se re-colorea.
            foreach (var rotulo in Controls.OfType<Label>())
            {
                if (ReferenceEquals(rotulo, lblPreview)) continue;
                rotulo.ForeColor = SoproTheme.Colors.Ink2;
            }
        }

        private void TemarEditores()
        {
            // Editores de texto y fuente: superficie del tema con tinta de
            // dato activa (Text/SelectedIndex del constructor intactos).
            txtTitulo.BackColor = SoproTheme.Colors.Surface;
            txtTitulo.ForeColor = SoproTheme.Colors.Ink;
            cboFuente.BackColor = SoproTheme.Colors.Surface;
            cboFuente.ForeColor = SoproTheme.Colors.Ink;

            // Editor numérico: superficie del tema con tinta de dato; el área
            // editable interna y los botones del sistema se alinean con la
            // misma superficie (glifos nativos pintados por el sistema).
            // Value/Minimum/Maximum/DecimalPlaces/Increment nunca se tocan.
            nudTamano.BackColor = SoproTheme.Colors.Surface;
            nudTamano.ForeColor = SoproTheme.Colors.Ink;
            foreach (Control hijo in nudTamano.Controls)
                hijo.BackColor = SoproTheme.Colors.Surface;
        }

        private void TemarCasillas()
        {
            // Casillas apoyadas sobre el cuerpo del diálogo: neutral del
            // anfitrión para que no queden parches sobre el aire central;
            // sólo color (Checked lo posee el constructor). Sin
            // UseVisualStyleBackColor el CheckBox ignora el BackColor
            // teñido; con false, glifo y cara usan los colores del tema.
            foreach (var casilla in new[] { chkNegrita, chkCursiva })
            {
                casilla.UseVisualStyleBackColor = false;
                casilla.BackColor = SoproTheme.Colors.CenterBg;
                casilla.ForeColor = SoproTheme.Colors.Ink2;
            }
        }

        private void TemarVistaPrevia()
        {
            // Tarjeta de vista previa: eco semántico del contexto real del
            // título, que en todos los hosts vive sobre la banda de
            // encabezado del reporte (<see cref="SoproTheme.Colors.HeaderDark"/>).
            // Así la muestra se lee como en el reporte aún con el color por
            // defecto de la configuración (#FFFFFF, texto blanco sobre banda
            // oscura). El rótulo del grupo usa OnHeader, como las bandas de
            // encabezado de los diálogos. La muestra (lblPreview: texto,
            // fuente y color elegidos por el usuario) nunca se re-colorea;
            // su BackColor ambiental sigue al grupo sin declararse aquí.
            foreach (var grupo in Controls.OfType<GroupBox>())
            {
                grupo.BackColor = SoproTheme.Colors.HeaderDark;
                grupo.ForeColor = SoproTheme.Colors.OnHeader;
            }
        }

        private void TemarBotones()
        {
            foreach (var boton in Controls.OfType<Button>())
            {
                // La ficha de color es la muestra de la configuración del
                // usuario: se excluye del temado por completo (su BackColor/
                // ForeColor personalizados ya rigen porque fijar BackColor
                // apaga UseVisualStyleBackColor).
                if (ReferenceEquals(boton, btnColor)) continue;

                if (boton.DialogResult == DialogResult.OK)
                {
                    // Guardar: acción primaria de marca, sin borde (mismo
                    // patrón que Aplicar en Reajuste de costo y Porcentajes).
                    // Texto/DialogResult/eventos intactos. Sin
                    // UseVisualStyleBackColor=false el botón ignora el
                    // BackColor teñido bajo estilos visuales.
                    boton.UseVisualStyleBackColor = false;
                    boton.FlatStyle = FlatStyle.Flat;
                    boton.FlatAppearance.BorderSize = 0;
                    boton.ForeColor = SoproTheme.Colors.OnBrand;
                    boton.BackColor = SoproTheme.Colors.RibbonActive;
                    boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
                    boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;
                }
                else if (boton.DialogResult == DialogResult.Cancel)
                {
                    // Cancelar: salida neutral, apagada sin competir con
                    // Guardar, con hairline del tema y estados
                    // hover/presionado de la paleta.
                    boton.UseVisualStyleBackColor = false;
                    boton.FlatStyle = FlatStyle.Flat;
                    boton.FlatAppearance.BorderSize = 1;
                    boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
                    boton.ForeColor = SoproTheme.Colors.Muted;
                    boton.BackColor = SoproTheme.Colors.Surface;
                    boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
                    boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
                }
            }
        }
    }
}
