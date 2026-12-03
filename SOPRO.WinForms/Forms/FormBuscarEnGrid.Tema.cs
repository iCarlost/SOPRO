using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de búsqueda en la rejilla (issue #267): viste el fondo
    /// y los controles propios del formulario con los tokens de la paleta
    /// activa del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito claro, Verde claro) y con los módulos
    /// hermanos (Reajuste de costo #249, Título del reporte #259,
    /// Consolidar insumos #257).
    ///
    /// Sólo color y relieve: layout, geometría, fuentes, textos,
    /// <c>ClientSize</c>, <c>FormBorderStyle</c>, <c>StartPosition</c>,
    /// <c>TopMost</c>, <c>ShowInTaskbar</c>, <c>KeyPreview</c>,
    /// <c>AcceptButton</c> y eventos quedan intactos. Nunca toca estado
    /// funcional: no muta <c>Text</c> del editor ni los mensajes dinámicos de
    /// <c>lblEstado</c> (los escribe la lógica de búsqueda).
    ///
    /// La rejilla (<c>_grid</c>) es AJENA al tema: se recibe como anfitriona de
    /// la búsqueda y jamás se lee, se toca ni se re-colorea aquí.
    /// </summary>
    public partial class FormBuscarEnGrid
    {
        /// <summary>
        /// Aplica el tema al final del constructor, justo después de
        /// <c>InitializeComponent</c>, para que ningún color quede pisado por
        /// el armado del diseñador. Método puro e idempotente: sólo asigna
        /// valores fijos de la paleta activa, sin suscripciones ni estado.
        /// </summary>
        internal void AplicarTema()
        {
            // Cuerpo del diálogo: fondo central del tema.
            BackColor = SoproTheme.Colors.CenterBg;

            TemarCampo();
            TemarEstado();
            TemarBotones();
        }

        private void TemarCampo()
        {
            // Campo de búsqueda: superficie del tema con tinta de dato.
            // Sólo color: el Text lo posee el usuario y la lógica de búsqueda.
            txtBuscar.BackColor = SoproTheme.Colors.Surface;
            txtBuscar.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarEstado()
        {
            // Estado dinámico ("Coincidencia en fila...", "No se encontraron
            // coincidencias..."): rótulo en jerarquía de leyenda (Ink2),
            // legible en los tres presets. El Text lo escribe BuscarSiguiente
            // y nunca se toca aquí.
            lblEstado.BackColor = SoproTheme.Colors.CenterBg;
            lblEstado.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarBotones()
        {
            // Siguiente: acción primaria de marca, sin borde (mismo patrón
            // que Guardar/Aplicar en los módulos hermanos). Es el
            // AcceptButton del diálogo: se distingue como acción por
            // omisión. Text/eventos intactos. Sin UseVisualStyleBackColor
            // =false el botón ignora el BackColor teñido bajo estilos
            // visuales.
            btnSiguiente.UseVisualStyleBackColor = false;
            btnSiguiente.FlatStyle = FlatStyle.Flat;
            btnSiguiente.FlatAppearance.BorderSize = 0;
            btnSiguiente.ForeColor = SoproTheme.Colors.OnBrand;
            btnSiguiente.BackColor = SoproTheme.Colors.RibbonActive;
            btnSiguiente.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnSiguiente.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cerrar: salida neutral, apagada sin competir con Siguiente,
            // con hairline del tema y estados hover/presionado de la
            // paleta (Ink2 sobre Surface ≥4.5:1 en los tres presets).
            btnCerrar.UseVisualStyleBackColor = false;
            btnCerrar.FlatStyle = FlatStyle.Flat;
            btnCerrar.FlatAppearance.BorderSize = 1;
            btnCerrar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCerrar.ForeColor = SoproTheme.Colors.Ink2;
            btnCerrar.BackColor = SoproTheme.Colors.Surface;
            btnCerrar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCerrar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
