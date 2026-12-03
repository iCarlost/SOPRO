using System.Drawing;
using System.Windows.Forms;

namespace SOPRO.WinForms.Forms
{
    public partial class FormSeleccionReporteMO : Form
    {
        public enum TipoReporte { Catalogo, TabuladorFSR }
        public TipoReporte Seleccion { get; private set; } = TipoReporte.Catalogo;

        public FormSeleccionReporteMO()
        {
            InitializeComponent();
            AplicarTema();
        }

        private void panelOpcion1_Click(object sender, System.EventArgs e)
        {
            rbCatalogo.Checked = true;
        }

        private void panelOpcion2_Click(object sender, System.EventArgs e)
        {
            rbTabulador.Checked = true;
        }

        private void rbCatalogo_CheckedChanged(object sender, System.EventArgs e)
        {
            TemarEstadoOpcion(panelOpcion1, rbCatalogo, rbCatalogo.Checked);
        }

        private void rbTabulador_CheckedChanged(object sender, System.EventArgs e)
        {
            TemarEstadoOpcion(panelOpcion2, rbTabulador, rbTabulador.Checked);
        }

        private void btnGenerar_Click(object sender, System.EventArgs e)
        {
            Seleccion = rbTabulador.Checked ? TipoReporte.TabuladorFSR : TipoReporte.Catalogo;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancelar_Click(object sender, System.EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }
    }
}
