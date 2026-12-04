using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.EntityFrameworkCore;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;
using SOPRO.Application.Services;
using SOPRO.WinForms.Undo;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Alta/baja de grupos y conceptos, auto costo directo y diálogos.
    /// </summary>
    public partial class FormIndirectos
    {

        private void btnAgregarGrupo_Click(object sender, EventArgs e)
        {
            bool esCampo = tabControl.SelectedTab == tabCampo;
            var tipo = esCampo ? TipoIndirecto.Campo : TipoIndirecto.OficinaCentral;

            string nombre = PedirTexto("Nombre del nuevo grupo:");
            if (string.IsNullOrWhiteSpace(nombre)) return;

            int maxOrden = _context.GruposIndirectos
                .Where(g => g.ProyectoId == _proyecto.Id && g.Tipo == tipo)
                .Select(g => (int?)g.Orden).Max() ?? 0;

            var grupo = new GrupoIndirecto
            {
                ProyectoId = _proyecto.Id,
                Nombre = nombre.Trim().ToUpper(),
                Tipo = tipo,
                Orden = maxOrden + 1
            };
            _context.GruposIndirectos.Add(grupo);
            _context.SaveChanges();
            CargarGrupos();
        }

        private void btnAgregarConcepto_Click(object sender, EventArgs e)
        {
            bool esCampo = tabControl.SelectedTab == tabCampo;
            var dgv = esCampo ? dgvCampo : dgvOficinaCentral;
            var tipo = esCampo ? TipoIndirecto.Campo : TipoIndirecto.OficinaCentral;

            if (dgv.CurrentRow == null)
            {
                MessageBox.Show("Selecciona primero una fila dentro del grupo.", "Info",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Encontrar el grupo padre de la fila seleccionada
            int grupoId = -1;
            for (int i = dgv.CurrentRow.Index; i >= 0; i--)
            {
                if (dgv.Rows[i].Cells["colTipo"].Value?.ToString() == "GRUPO")
                {
                    grupoId = Convert.ToInt32(dgv.Rows[i].Cells["colId"].Value);
                    break;
                }
            }
            if (grupoId < 0)
            {
                MessageBox.Show("No se encontró un grupo padre. Selecciona una fila dentro de un grupo.", "Info",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string nombre = PedirTexto("Nombre del concepto:");
            if (string.IsNullOrWhiteSpace(nombre)) return;

            int maxOrden = _context.ConceptosIndirectos
                .Where(c => c.GrupoIndirectoId == grupoId)
                .Select(c => (int?)c.Orden).Max() ?? 0;

            // Calcular duración en meses desde días del proyecto
            int duracionMeses = _proyecto.PlazoEjecucion > 0
                ? (int)Math.Ceiling(_proyecto.PlazoEjecucion / 30.0)
                : 1;

            var concepto = new ConceptoIndirecto
            {
                GrupoIndirectoId = grupoId,
                Concepto = nombre.Trim(),
                Tipo = tipo,
                ImporteMensual = 0,
                DuracionMeses = duracionMeses,
                Orden = maxOrden + 1
            };
            _context.ConceptosIndirectos.Add(concepto);
            _context.SaveChanges();
            CargarGrupos();
        }

        private void btnEliminarFila_Click(object sender, EventArgs e)
        {
            bool esCampo = tabControl.SelectedTab == tabCampo;
            var dgv = esCampo ? dgvCampo : dgvOficinaCentral;

            if (dgv.CurrentRow == null) return;
            var tipoFila = dgv.CurrentRow.Cells["colTipo"].Value?.ToString();
            int id = Convert.ToInt32(dgv.CurrentRow.Cells["colId"].Value);

            string msg = tipoFila == "GRUPO"
                ? "¿Eliminar este grupo y TODOS sus conceptos?"
                : "¿Eliminar este concepto?";

            if (MessageBox.Show(msg, "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            try
            {
                if (tipoFila == "GRUPO")
                {
                    var g = _context.GruposIndirectos
                        .Include(x => x.Conceptos)
                        .FirstOrDefault(x => x.Id == id);
                    if (g != null)
                    {
                        _context.ConceptosIndirectos.RemoveRange(g.Conceptos);
                        _context.GruposIndirectos.Remove(g);
                    }
                }
                else
                {
                    var c = _context.ConceptosIndirectos.Find(id);
                    if (c != null) _context.ConceptosIndirectos.Remove(c);
                }
                _context.SaveChanges();
                CargarGrupos();
                ActualizarResumen();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Toma el Costo Directo total del presupuesto activo y lo pone en el campo CD.
        /// </summary>
        private void btnAutoCD_Click(object sender, EventArgs e)
        {
            var cd = BudgetPricingService.SumDirectCost(_proyecto,
                _context.ConceptosPresupuesto
                    .Where(c => c.ProyectoId == _proyecto.Id)
                    .AsNoTracking()
                    .AsEnumerable());

            if (cd == 0)
            {
                MessageBox.Show("No hay costo directo en el presupuesto todavía.", "Sin datos",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            txtCostoDirecto.Text = cd.ToStringCantidad();
            MessageBox.Show($"Costo Directo cargado: ${cd:N2}", "OK",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Abre FormPorcentajes directamente desde el módulo de Indirectos.
        /// Útil cuando ya terminaste de calcular y quieres asignar Financiamiento/Utilidad.
        /// </summary>
        private void btnPorcentajesDirectos_Click(object sender, EventArgs e)
        {
            using var form = new FormPorcentajes(_context, _proyecto);
            form.ShowDialog(this);
        }

        /// <summary>
        /// Diálogo de entrada de texto simple (reemplaza Microsoft.VisualBasic.InputBox).
        /// Delega la composición en <see cref="DialogoPedirTexto"/> (cromo
        /// compartido, issue #274) y conserva el contrato: OK devuelve el texto
        /// recortado, Cancelar devuelve null.
        /// </summary>
        private string PedirTexto(string prompt)
        {
            using var dlg = new DialogoPedirTexto(prompt);
            return dlg.ShowDialog() == DialogResult.OK ? dlg.Valor : null;
        }
    }

    /// <summary>
    /// Diálogo de entrada de texto simple de Indirectos (issue #274): cromo
    /// del editor compartido (<see cref="SoproDialogTheme.AplicarCromoEditor"/>,
    /// mismo registro que FormApariencia y los editores de catálogo) con la
    /// paleta activa: encabezado, tarjeta con rótulo de prompt y campo, y pie
    /// con Aceptar (primario) / Cancelar (secundario). Sólo presentación: la
    /// semántica de la respuesta vive en <c>FormIndirectos.PedirTexto</c>.
    /// </summary>
    internal sealed class DialogoPedirTexto : Form
    {
        /// <summary>Tamaño cliente del diálogo (px a 96 DPI). Fijo: FixedDialog.</summary>
        internal const int AnchoCliente = 420;
        internal const int AltoCliente = 224;

        private readonly TextBox _campo;

        public DialogoPedirTexto(string prompt)
        {
            Text = "SOPRO";
            AccessibleDescription = "Captura de texto sencillo.";

            var btnAceptar = SoproDialogTheme.CrearBotonPrimario("Aceptar");
            btnAceptar.Name = "btnAceptarPedirTexto";
            btnAceptar.DialogResult = DialogResult.OK;
            btnAceptar.AccessibleName = "Aceptar";

            var btnCancelar = SoproDialogTheme.CrearBotonSecundario("Cancelar");
            btnCancelar.Name = "btnCancelarPedirTexto";
            btnCancelar.DialogResult = DialogResult.Cancel;
            btnCancelar.AccessibleName = "Cancelar";

            _campo = new TextBox { Name = "campoPedirTexto", Anchor = AnchorStyles.Left | AnchorStyles.Right };
            SoproDialogTheme.AplicarEstiloCampo(_campo);
            // El TextBox toma el fondo del sistema si no se fija: la tarjeta
            // exige la superficie del tema.
            _campo.BackColor = SoproTheme.Colors.Surface;
            _campo.AccessibleName = prompt;

            var rotulo = new Label { Text = prompt };
            SoproDialogTheme.AplicarEstiloRotulo(rotulo);

            // Rejilla de campo del editor: rótulo + campo al 100 %, medidos
            // con la fuente real en el DPI del monitor (sin posiciones fijas).
            var tabla = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = SoproTheme.Colors.Surface,
                ColumnCount = 2,
                AutoSize = true,
                Margin = new Padding(0)
            };
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tabla.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tabla.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tabla.Controls.Add(rotulo, 0, 0);
            tabla.Controls.Add(_campo, 1, 0);

            SoproDialogTheme.AplicarCromoEditor(
                this,
                new Size(AnchoCliente, AltoCliente),
                "SOPRO",
                string.Empty,
                tabla,
                btnAceptar,
                btnCancelar);
        }

        /// <summary>Texto capturado, recortado (contrato del InputBox reemplazado).</summary>
        internal string Valor => _campo.Text.Trim();

        /// <summary>Campo de texto (solo lectura externa para pruebas).</summary>
        internal TextBox Campo => _campo;
    }
}
