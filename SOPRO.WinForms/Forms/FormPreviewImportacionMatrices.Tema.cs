using System;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del preview de importación de matrices (issue #261): viste el
    /// cuerpo, el resumen, el árbol de dependencias, las páginas de la
    /// vista de conflictos, los grupos, las listas y los botones del diálogo
    /// con los tokens de la paleta activa del proceso
    /// (<see cref="SoproTheme"/>), coherente con los tres presets (Azul claro,
    /// Grafito claro, Verde claro) y con los demás diálogos temados del módulo.
    ///
    /// SÓLO colores y relieve plano de los controles existentes: el resumen,
    /// el árbol (lo llena <c>Populate</c> en <c>Load</c>), las líneas de las
    /// listas y los textos contextuales de los botones ("Importar" /
    /// "Mantener ambas (TEMP)") quedan intactos, igual que la visibilidad de
    /// "Reemplazar existentes", la geometría de <c>_bodyLayout</c>/
    /// <c>_rightLayout</c> y el flujo de importación. Sin owner draw: el
    /// árbol y las listas conservan su selección nativa del sistema.
    /// <see cref="AcceptButton"/>/<see cref="CancelButton"/> (y sus
    /// referencias) no se tocan.
    /// </summary>
    public partial class FormPreviewImportacionMatrices
    {
        /// <summary>
        /// Aplica el tema. Se invoca al final del constructor, con todos los
        /// controles creados y parentados (el árbol se llena después, en el
        /// <c>Load</c>). Sólo asignaciones de estilo: idempotente, puede
        /// volver a llamarse sin acumular pintados ni suscripciones.
        /// </summary>
        internal void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            TemarCuerpo();
            TemarResumen();
            TemarGrupos();
            TemarArbol();
            TemarPaginas();
            TemarListas();
            TemarBotones();
        }

        private void TemarCuerpo()
        {
            // Contenedores del cuerpo: aire del tema bajo el resumen, el árbol
            // y la columna derecha (raíz, _bodyLayout, _rightLayout y pie).
            RecorrerControles(this, control =>
            {
                if (control is TableLayoutPanel or FlowLayoutPanel)
                    control.BackColor = SoproTheme.Colors.CenterBg;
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
            // Grupos "Árbol de dependencias" / "Impacto de reemplazo":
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

        private void TemarArbol()
        {
            // Árbol de dependencias: superficie con tinta y líneas de
            // jerarquía en el token de rejilla. HideSelection/FullRowSelect y
            // los nodos (los crea Populate) no se tocan: la selección del
            // nodo sigue siendo la nativa del sistema.
            _tree.BackColor = SoproTheme.Colors.Surface;
            _tree.ForeColor = SoproTheme.Colors.Ink;
            _tree.LineColor = SoproTheme.Colors.GridLine;
        }

        private void TemarPaginas()
        {
            // Páginas "Conflictos" / "Plan de importación" en superficie del
            // tema (sin fondo visual del sistema); la franja de pestañas
            // sigue dibujada por el SO, sin owner draw.
            RecorrerControles(this, control =>
            {
                if (control is TabPage página)
                {
                    página.UseVisualStyleBackColor = false;
                    página.BackColor = SoproTheme.Colors.Surface;
                }
            });
        }

        private void TemarListas()
        {
            // Listas de conflictos, plan e impacto: superficie con tinta. Sin
            // owner draw ni estilos por ítem: la selección queda nativa.
            foreach (var lista in new[] { _lstConflictos, _lstAcciones, _lstImpacto })
            {
                lista.BackColor = SoproTheme.Colors.Surface;
                lista.ForeColor = SoproTheme.Colors.Ink;
            }
        }

        private void TemarBotones()
        {
            // Acción primaria: relleno de marca. Su texto es contextual
            // ("Importar" sin conflictos, "Mantener ambas (TEMP)" con ellos)
            // y no se toca; DialogResult, AcceptButton y eventos intactos.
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
