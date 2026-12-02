using SOPRO.Data.Context;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Helpers;
using System;
using System.Windows.Forms;

namespace SOPRO.WinForms.Forms
{
    public partial class FormExportarReporte : Form
    {
        private readonly SOPROContext _context;
        private readonly Proyecto _proyecto;
        private readonly bool _exportarPdf;

        public FormExportarReporte(SOPROContext context, Proyecto proyecto, bool exportarPdf = false)
        {
            _context  = context;
            _proyecto = proyecto;
            _exportarPdf = exportarPdf;
            InitializeComponent();
            Text = exportarPdf ? "Exportar a PDF" : "Exportar a Excel";
            btnExportar.Text = exportarPdf ? "📄 Exportar" : "📊 Exportar";
            AplicarTema();
        }

        /// <summary>
        /// Tema del diálogo de exportación (issue #245): viste el fondo, el
        /// rótulo, el grupo, los radios y los botones con los tokens de la
        /// paleta activa (<see cref="SoproTheme"/>), coherente con los
        /// tres presets (Azul claro, Grafito claro, Verde claro) y con los
        /// módulos hermanos (Datos del Proyecto #232, Porcentajes #229).
        ///
        /// Sólo colores y estados de relieve: no toca geometría, fuentes,
        /// TabIndex, textos (ya fijados por formato en el constructor),
        /// Checked de los radios, DialogResult, eventos ni el despacho de
        /// exportación. Los glifos de selección de los radios y el diálogo de
        /// guardado de archivos siguen siendo nativos; no abre ni escribe
        /// archivos.
        /// </summary>
        private void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            // Rótulo del diálogo: tinta de dato activa.
            lblTitulo.ForeColor = SoproTheme.Colors.Ink;

            // Grupo y radios: superficie del tema con rótulo apagado (los
            // radios heredan el ForeColor del grupo; se fija igualmente para
            // ser explícitos). Checked, Enabled y glifos nativos intactos.
            grpTipo.BackColor = SoproTheme.Colors.Surface;
            grpTipo.ForeColor = SoproTheme.Colors.Ink2;
            foreach (var radio in new[] { rdoPresupuesto, rdoPU })
            {
                radio.BackColor = SoproTheme.Colors.Surface;
                radio.ForeColor = SoproTheme.Colors.Ink2;
            }

            // Exportar: acción primaria de marca (mismo patrón que Guardar en
            // Datos del Proyecto y Aplicar en Porcentajes). FlatStyle y
            // UseVisualStyleBackColor ya vienen del Designer; el BackColor
            // duro del Designer se reemplaza por el token de la paleta activa.
            btnExportar.FlatAppearance.BorderSize = 0;
            btnExportar.ForeColor = SoproTheme.Colors.OnBrand;
            btnExportar.BackColor = SoproTheme.Colors.RibbonActive;
            btnExportar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnExportar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Exportar.
            // Ya es FlatStyle.Flat; UseVisualStyleBackColor=false es requerido
            // para que el BackColor temático tome el relevo.
            btnCancelar.UseVisualStyleBackColor = false;
            btnCancelar.FlatAppearance.BorderSize = 1;
            btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            btnCancelar.BackColor = SoproTheme.Colors.Surface;
            btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        private void btnExportar_Click(object sender, EventArgs e)
        {
            // Localizar el FormPresupuesto padre para llamar sus métodos
            FormPresupuesto frmPres = null;
            foreach (Form f in System.Windows.Forms.Application.OpenForms)
                if (f is FormPresupuesto fp) { frmPres = fp; break; }

            Close();

            if (rdoPresupuesto.Checked)
            {
                if (_exportarPdf)
                    frmPres?.GenerarPdfPresupuesto();
                else
                    frmPres?.GenerarExcelPresupuesto();
            }
            else if (rdoPU.Checked)
            {
                if (_exportarPdf)
                    frmPres?.GenerarPdfAPU();
                else
                    frmPres?.GenerarExcelAPU();
            }
        }

        private void btnCancelar_Click(object sender, EventArgs e) => Close();
    }
}
