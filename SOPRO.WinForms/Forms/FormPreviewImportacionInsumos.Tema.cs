using System;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del preview de importación de insumos (issue #261): viste el
    /// cuerpo, el resumen, los grupos, las listas y los botones del diálogo
    /// con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets (Azul claro,
    /// Grafito claro, Verde claro) y con los demás diálogos temados del módulo.
    ///
    /// SÓLO colores y relieve plano de los controles existentes: el resumen,
    /// los items y las líneas de conflicto (datos de
    /// <c>ExternalInsumoImportPreview</c>), los textos contextuales de los
    /// botones ("Importar" / "Mantener ambas (TEMP)"), la visibilidad de
    /// "Reemplazar existentes", la geometría y el <c>SplitterDistance</c> del
    /// split (los posee el <c>Load</c>) y todo el flujo de importación quedan
    /// intactos. Sin owner draw: las listas y su selección nativa no se
    /// tocan; el diálogo no define AcceptButton/CancelButton y aquí tampoco
    /// se agregan.
    /// </summary>
    public partial class FormPreviewImportacionInsumos
    {
        /// <summary>
        /// Aplica el tema. Se invoca al final del constructor, con todos los
        /// controles creados y parentados. Sólo asignaciones de estilo:
        /// idempotente, puede volver a llamarse sin acumular pintados ni
        /// suscripciones (no se engancha ningún evento).
        /// </summary>
        internal void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            TemarCuerpo();
            TemarResumen();
            TemarGrupos();
            TemarListas();
            TemarBotones();
        }

        private void TemarCuerpo()
        {
            // Contenedores del cuerpo: aire del tema alrededor de los grupos.
            // El split y sus paneles tiñen también el separador, sin tocar
            // SplitterDistance ni tamaños mínimos.
            RecorrerControles(this, control =>
            {
                switch (control)
                {
                    case SplitContainer split:
                        split.BackColor = SoproTheme.Colors.CenterBg;
                        split.Panel1.BackColor = SoproTheme.Colors.CenterBg;
                        split.Panel2.BackColor = SoproTheme.Colors.CenterBg;
                        break;
                    case TableLayoutPanel:
                    case FlowLayoutPanel:
                        control.BackColor = SoproTheme.Colors.CenterBg;
                        break;
                }
            });
        }

        private void TemarResumen()
        {
            // Resumen del preview: texto de lectura sobre el cuerpo. Texto y
            // fuente intactos (los datos los escribe BuildSummary).
            _lblResumen.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarGrupos()
        {
            // Grupos "Elementos seleccionados" / "Conflictos detectados":
            // superficie del tema; el rótulo hereda tinta secundaria.
            RecorrerControles(this, control =>
            {
                if (control is GroupBox grupo)
                {
                    grupo.BackColor = SoproTheme.Colors.Surface;
                    grupo.ForeColor = SoproTheme.Colors.Ink2;
                }
            });
        }

        private void TemarListas()
        {
            // Listas de items y conflictos: superficie con tinta. Sin owner
            // draw ni estilos por ítem: la selección queda nativa del sistema.
            RecorrerControles(this, control =>
            {
                if (control is ListBox lista)
                {
                    lista.BackColor = SoproTheme.Colors.Surface;
                    lista.ForeColor = SoproTheme.Colors.Ink;
                }
            });
        }

        private void TemarBotones()
        {
            // Acción primaria: relleno de marca. Su texto es contextual
            // ("Importar" sin conflictos, "Mantener ambas (TEMP)" con ellos)
            // y no se toca; el DialogResult y el evento tampoco.
            TemarBotonPrimario(_btnMantener);

            // "Reemplazar existentes": secundario destructivo sobre
            // superficie, con el tinte semántico de error del tema en el
            // texto (legible sobre Surface en los tres presets) para
            // conservar la distinción destructiva que antes daba el naranja.
            // Su Visible lo posee el constructor.
            TemarBotonSecundario(_btnReemplazar, tonoError: true);

            // Cancelar: salida neutral apagada, sin competir con la primaria.
            TemarBotonSecundario(_btnCancelar, textoApagado: true);
        }

        private static void TemarBotonPrimario(Button boton)
        {
            boton.FlatStyle = FlatStyle.Flat;
            boton.UseVisualStyleBackColor = false;
            boton.FlatAppearance.BorderSize = 0;
            boton.ForeColor = SoproTheme.Colors.OnBrand;
            boton.BackColor = SoproTheme.Colors.RibbonActive;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;
        }

        private static void TemarBotonSecundario(Button boton, bool tonoError = false, bool textoApagado = false)
        {
            boton.FlatStyle = FlatStyle.Flat;
            boton.UseVisualStyleBackColor = false;
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.ForeColor = tonoError ? SoproTheme.Colors.Error
                : textoApagado ? SoproTheme.Colors.Muted
                : SoproTheme.Colors.Ink2;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        private static void RecorrerControles(Control raiz, Action<Control> accion)
        {
            foreach (Control hijo in raiz.Controls)
            {
                accion(hijo);
                RecorrerControles(hijo, accion);
            }
        }
    }
}
