using System;
using System.Drawing;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del diálogo de importación de presupuesto desde Excel (issue #251):
    /// viste el chrome y los controles del diálogo con los tokens de la paleta
    /// activa del proceso (<see cref="SoproTheme"/>), coherente con los tres
    /// presets (Azul claro, Grafito, Verde claro) y con los demás diálogos
    /// temados del módulo.
    ///
    /// Sólo colores: layout, geometría, fuentes, textos, visibilidad,
    /// habilitación, mapeo de columnas y comportamiento quedan intactos. No se
    /// enganchan eventos de lógica; el único pintado propio es el hairline del
    /// encabezado, con des-suscripción previa para ser idempotente. Los
    /// estilos de rejilla se fijan a nivel de grid con el patrón
    /// leer-mutar-reasignar (mutar el getter directo se pierde en este
    /// runtime), de modo que las columnas autogeneradas de la vista previa
    /// hereden el tema sin ganchos por columna.
    /// </summary>
    public partial class FormImportarPresupuestoExcel
    {
        internal void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;
            splitContainer.BackColor = SoproTheme.Colors.CenterBg;
            splitContainer.Panel1.BackColor = SoproTheme.Colors.CenterBg;
            splitContainer.Panel2.BackColor = SoproTheme.Colors.CenterBg;

            TemarHeader();
            TemarPanelArchivo();
            TemarPanelMapeo();
            TemarPanelAgrupadores();
            TemarGridPreview();
            TemarGridAgrupadores();
            TemarBotones();
            TemarStatus();
        }

        private void TemarHeader()
        {
            // Banda de encabezado de diálogo: HeaderDark con hairline inferior.
            panelTop.BackColor = SoproTheme.Colors.HeaderDark;
            panelTop.Paint -= PanelTop_TemaPaint;
            panelTop.Paint += PanelTop_TemaPaint;

            lblTitulo.BackColor = Color.Transparent;
            lblTitulo.ForeColor = SoproTheme.Colors.OnHeader;
        }

        /// <summary>
        /// Handler estable (método con nombre) para poder des-suscribirlo antes
        /// de suscribirlo: no acumula pintados si el tema se aplica de nuevo.
        /// Sólo dibuja el hairline: ninguna geometría.
        /// </summary>
        private void PanelTop_TemaPaint(object? sender, PaintEventArgs e)
        {
            var rect = panelTop.ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;

            using var pen = new Pen(SoproTheme.Colors.HeaderBottom);
            e.Graphics.DrawLine(pen, rect.Left, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        private void TemarPanelArchivo()
        {
            // Banda del archivo: superficie del tema con tinta de dato en sus
            // controles. Items/SelectedIndex/Text no se tocan.
            panelArchivo.BackColor = SoproTheme.Colors.Surface;

            lblArchivo.BackColor = Color.Transparent;
            lblArchivo.ForeColor = SoproTheme.Colors.Ink2;
            lblHoja.BackColor = Color.Transparent;
            lblHoja.ForeColor = SoproTheme.Colors.Ink2;

            chkPrimeraFilaEncabezados.UseVisualStyleBackColor = false;
            chkPrimeraFilaEncabezados.BackColor = SoproTheme.Colors.Surface;
            chkPrimeraFilaEncabezados.ForeColor = SoproTheme.Colors.Ink2;

            txtRutaArchivo.BackColor = SoproTheme.Colors.Surface;
            txtRutaArchivo.ForeColor = SoproTheme.Colors.Ink2;

            cmbHojas.BackColor = SoproTheme.Colors.Surface;
            cmbHojas.ForeColor = SoproTheme.Colors.Ink;

            TemarBotonSecundario(btnExaminar);
            TemarBotonSecundario(btnRecargar);
        }

        private void TemarPanelMapeo()
        {
            // Carril de mapeo: aire del cuerpo con rótulos apagados y combos
            // en superficie. Los Items y el SelectedIndex los posee
            // CargarCombosMapeos/SugerirMapeos; aquí sólo color.
            panelMapeo.BackColor = SoproTheme.Colors.CenterBg;

            lblAyuda.ForeColor = SoproTheme.Colors.Muted;

            foreach (var rotulo in new[] { lblClave, lblDescripcion, lblUnidad, lblCantidad, lblTipo })
            {
                rotulo.BackColor = Color.Transparent;
                rotulo.ForeColor = SoproTheme.Colors.Ink2;
            }

            foreach (var combo in new[] { cmbClave, cmbDescripcion, cmbUnidad, cmbCantidad, cmbTipo })
            {
                combo.BackColor = SoproTheme.Colors.Surface;
                combo.ForeColor = SoproTheme.Colors.Ink;
            }
        }

        private void TemarPanelAgrupadores()
        {
            // Panel oculto al arranque: se viste igual para cuando se muestre.
            // Sólo color: Visible lo maneja el flujo de importación.
            panelAgrupadores.BackColor = SoproTheme.Colors.Surface;
            lblAgrupadores.ForeColor = SoproTheme.Colors.Muted;
        }

        /// <summary>
        /// Chrome A NIVEL DE REJILLA compartido: fondo, líneas y estilos de
        /// encabezado de columna y de fila. Se aplica al control completo para
        /// que las columnas autogeneradas (vista previa) hereden el tema.
        /// Anchuras, orden y datos intactos.
        /// </summary>
        private void TemarGridBase(DataGridView dgv)
        {
            dgv.BackgroundColor = SoproTheme.Colors.Surface;
            dgv.GridColor = SoproTheme.Colors.GridLine;
            dgv.EnableHeadersVisualStyles = false;

            var encabezado = dgv.ColumnHeadersDefaultCellStyle;
            encabezado.BackColor = SoproTheme.Colors.HeaderBg;
            encabezado.ForeColor = SoproTheme.Colors.Ink;
            encabezado.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezado.SelectionForeColor = SoproTheme.Colors.Ink;
            dgv.ColumnHeadersDefaultCellStyle = encabezado;

            var encabezadoFilas = dgv.RowHeadersDefaultCellStyle;
            encabezadoFilas.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadoFilas.ForeColor = SoproTheme.Colors.Ink2;
            encabezadoFilas.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            dgv.RowHeadersDefaultCellStyle = encabezadoFilas;
        }

        private void TemarGridPreview()
        {
            TemarGridBase(dgvPreview);

            // Defaults a nivel de grid con leer-mutar-reasignar: las columnas
            // autogeneradas de la vista previa se crean sin estilo propio y
            // heredan éstos (sin ganchos por columna).
            var baseStyle = dgvPreview.DefaultCellStyle;
            baseStyle.BackColor = SoproTheme.Colors.Surface;
            baseStyle.ForeColor = SoproTheme.Colors.Ink2;
            baseStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            baseStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvPreview.DefaultCellStyle = baseStyle;

            var altStyle = dgvPreview.AlternatingRowsDefaultCellStyle;
            altStyle.BackColor = SoproTheme.Colors.RowAlt;
            altStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            altStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvPreview.AlternatingRowsDefaultCellStyle = altStyle;
        }

        private void TemarGridAgrupadores()
        {
            TemarGridBase(dgvAgrupadores);

            var baseStyle = dgvAgrupadores.DefaultCellStyle;
            baseStyle.BackColor = SoproTheme.Colors.Surface;
            baseStyle.ForeColor = SoproTheme.Colors.Ink2;
            baseStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            baseStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvAgrupadores.DefaultCellStyle = baseStyle;

            var altStyle = dgvAgrupadores.AlternatingRowsDefaultCellStyle;
            altStyle.BackColor = SoproTheme.Colors.RowAlt;
            altStyle.SelectionBackColor = SoproTheme.Colors.SelBg;
            altStyle.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvAgrupadores.AlternatingRowsDefaultCellStyle = altStyle;

            // Columnas ya existentes (creadas por InicializarGridAgrupadores
            // antes del tema): leer-mutar-reasignar para no perder el objeto
            // estilo. El fondo NO se fija por columna: tiene precedencia sobre
            // el zebra y lo apagaría; el tinta/selección sí, por columna.
            foreach (DataGridViewColumn columna in dgvAgrupadores.Columns)
            {
                var estilo = columna.DefaultCellStyle;
                estilo.ForeColor = SoproTheme.Colors.Ink2;
                estilo.SelectionBackColor = SoproTheme.Colors.SelBg;
                estilo.SelectionForeColor = SoproTheme.Colors.OnSelection;
                columna.DefaultCellStyle = estilo;
            }
        }

        private void TemarBotones()
        {
            // Importar: acción primaria de marca (único acento de acción del
            // diálogo). DialogResult y texto los posee el formulario.
            btnImportar.FlatAppearance.BorderSize = 0;
            btnImportar.ForeColor = SoproTheme.Colors.OnBrand;
            btnImportar.BackColor = SoproTheme.Colors.RibbonActive;
            btnImportar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnImportar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            TemarBotonSecundario(btnCancelar);
            TemarBotonSecundario(btnExaminar);
            TemarBotonSecundario(btnRecargar);
        }

        /// <summary>
        /// Botón secundario: plano con superficie y hairline del tema, estados
        /// hover/presionado de la paleta. FlatStyle se fija en Flat porque las
        /// propiedades de <c>FlatAppearance</c> (borde y estados) sólo son
        /// efectivas con ese relieve. Sólo colores: Text, Size, eventos y
        /// Enabled intactos.
        /// </summary>
        private void TemarBotonSecundario(Button boton)
        {
            boton.FlatStyle = FlatStyle.Flat;
            boton.UseVisualStyleBackColor = false;
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.ForeColor = SoproTheme.Colors.Ink2;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        private void TemarStatus()
        {
            statusStrip.BackColor = SoproTheme.Colors.HeaderBg;
            statusStrip.ForeColor = SoproTheme.Colors.Muted;
            lblStatus.ForeColor = SoproTheme.Colors.Muted;
        }
    }
}
