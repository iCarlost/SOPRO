using System.Drawing;
using System.Windows.Forms;

namespace SOPRO.WinForms.Helpers
{
    /// <summary>
    /// Chrome de rejilla de las tablas de matrices (issue #271): la tabla de
    /// componentes del editor <c>FormEditarMatriz</c> y la del panel embebido
    /// <c>PanelMatricesEmbebido</c> resuelven su piel contra la paleta activa
    /// del proceso (<see cref="SoproTheme"/>) en los tres presets.
    ///
    /// Sólo color y tipografía de encabezado: la lógica, la edición, la
    /// selección por celda, el copiado, los formatos de dato del usuario
    /// (moneda, N6, alineaciones, negrita de Importe) y la geometría de cada
    /// tabla quedan intactos. Debe correr DESPUÉS de
    /// <see cref="DataGridViewStyleHelper.AplicarEstiloSOPRO"/> y de
    /// <see cref="DgvCeldaHelper.Aplicar"/>, que fijan tonos históricos.
    /// <see cref="DgvCeldaHelper"/> no se modifica: sus demás pantallas
    /// conservan el comportamiento por defecto.
    /// </summary>
    internal static class MatrizGridTema
    {
        /// <summary>
        /// Borde de la celda activa de las tablas de matrices: acento de marca
        /// (≥3:1 sobre <see cref="SoproTemaPaleta.SelBg"/> en los tres presets),
        /// mismo registro que la rejilla de recientes de FormPrincipal.
        /// </summary>
        public static Color BordeCeldaActiva => SoproTheme.Colors.BrandMd;

        /// <summary>
        /// Aplica el chrome temático a una tabla de componentes de matriz.
        /// Idempotente: reasigna siempre los mismos tokens de la paleta activa.
        /// </summary>
        public static void Aplicar(DataGridView dgv)
        {
            if (dgv == null) return;

            dgv.BackgroundColor = SoproTheme.Colors.Surface;
            dgv.GridColor = SoproTheme.Colors.GridLine;
            dgv.EnableHeadersVisualStyles = false;

            var encabezado = dgv.ColumnHeadersDefaultCellStyle;
            encabezado.BackColor = SoproTheme.Colors.HeaderBg;
            encabezado.ForeColor = SoproTheme.Colors.Ink;
            encabezado.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezado.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezado.Font = SoproTheme.Fonts.GridHeader;
            dgv.ColumnHeadersDefaultCellStyle = encabezado;

            // Patrón read-mutate-assign-back: el getter de DefaultCellStyle
            // devuelve una copia desechable, hay que reasignar el estilo al grid.
            // DgvCeldaHelper fija negro histórico como primer plano de selección:
            // se repone con OnSelection para respetar el rol semántico por preset.
            var baseStyle = dgv.DefaultCellStyle;
            baseStyle.ForeColor = SoproTheme.Colors.Ink2;
            baseStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            baseStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgv.DefaultCellStyle = baseStyle;

            var altStyle = dgv.AlternatingRowsDefaultCellStyle;
            altStyle.BackColor = SoproTheme.Colors.RowAlt;
            altStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            altStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgv.AlternatingRowsDefaultCellStyle = altStyle;
        }
    }
}
