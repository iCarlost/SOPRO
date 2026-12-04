using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Validación de inconsistencias del presupuesto (diálogo, navegación al concepto).
    /// </summary>
    public partial class FormPresupuesto
    {
        /// <summary>
        /// Punto de aislamiento de las pruebas para el diálogo de inconsistencias: si es
        /// null (producción) se construye y muestra el diálogo modal normal; si está
        /// instalado, solo se invoca y no se crea ningún formulario. Permite ejercitar
        /// apertura y operaciones reales sin bloquear el hilo STA del runner.
        /// </summary>
        internal static Action<IReadOnlyList<PresupuestoValidationService.ValidationIssue>, string, bool>?
            InterceptorDialogoInconsistencias { get; set; }

        private List<PresupuestoValidationService.ValidationIssue> ObtenerInconsistenciasPresupuesto()
        {
            return PresupuestoValidationService.Validate(_context, _proyecto.Id);
        }

        private bool ValidarPresupuestoAntesDeContinuar(bool bloquear, string titulo)
        {
            var issues = ObtenerInconsistenciasPresupuesto();
            if (issues.Count == 0)
                return true;

            MostrarDialogoInconsistencias(issues, titulo, bloquear);
            return !bloquear;
        }

        private void MostrarDialogoInconsistencias(List<PresupuestoValidationService.ValidationIssue> issues, string titulo, bool bloquear)
        {
            if (InterceptorDialogoInconsistencias is not null)
            {
                InterceptorDialogoInconsistencias(issues, titulo, bloquear);
                return;
            }

            using var dialog = CrearDialogoInconsistencias(issues, titulo, bloquear, IrAConceptoConInconsistencia);
            dialog.ShowDialog(this);
        }

        /// <summary>
        /// Tamaño cliente del diálogo de inconsistencias (px lógicos a 96 DPI).
        /// El alto (480, antes 300) eleva el área útil de la lista de ~4-5 a
        /// ~10-11 filas visibles sin ampliar el cromo ni cambiar textos.
        /// Pendiente de validación visual en pantallas físicas muy pequeñas con
        /// escalado alto: NO se recorta al área de trabajo, así que en esos
        /// casos la ventana puede quedar más alta que el espacio disponible.
        /// </summary>
        internal static readonly Size TamanoClienteInconsistencias = new(760, 480);

        /// <summary>
        /// Construye el diálogo de inconsistencias con el cromo compartido de
        /// los diálogos SOPRO (issue #274): encabezado oscuro con título y
        /// mensaje, tarjeta con la lista y pie con la acción primaria de la
        /// paleta activa. Fábrica interna para poder probar composición,
        /// tokens y navegación sin ShowDialog bloqueante; producción la
        /// consume <see cref="MostrarDialogoInconsistencias"/>, que conserva
        /// la modalidad <c>ShowDialog(this)</c>. Sólo presentación: textos,
        /// truncado de línea, doble clic, botón, AcceptButton y tamaños
        /// funcionales quedan exactamente como estaban.
        /// </summary>
        internal static Form CrearDialogoInconsistencias(
            IReadOnlyList<PresupuestoValidationService.ValidationIssue> issues,
            string titulo,
            bool bloquear,
            Action<PresupuestoValidationService.ValidationIssue> irAConcepto)
        {
            string mensaje = bloquear
                ? "Se detectaron inconsistencias en el presupuesto. Corrija antes de continuar."
                : "Se detectaron inconsistencias en el presupuesto.";
            string textoBoton = bloquear ? "Corregir" : "Aceptar";
            const string hint = "Doble clic en una línea para ir al concepto.";

            var dialog = new Form { Text = titulo };

            var btnCerrar = SoproDialogTheme.CrearBotonPrimario(textoBoton);
            btnCerrar.Name = "btnCerrarInconsistencias";
            btnCerrar.DialogResult = DialogResult.OK;
            btnCerrar.AccessibleName = textoBoton;

            var listBox = new ListBox
            {
                Name = "listInconsistencias",
                Dock = DockStyle.Fill,
                HorizontalScrollbar = true,
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                BackColor = SoproTheme.Colors.Surface,
                ForeColor = SoproTheme.Colors.Ink,
                Font = SoproTheme.Fonts.DialogBody,
                AccessibleName = "Inconsistencias detectadas",
                AccessibleDescription = hint
            };

            foreach (var issue in issues)
                listBox.Items.Add(issue);

            listBox.Format += (s, e) =>
            {
                if (e.ListItem is PresupuestoValidationService.ValidationIssue issue)
                {
                    var line = issue.ToSingleLine();
                    e.Value = line.Length > 120 ? line.Substring(0, 117) + "..." : line;
                }
            };

            listBox.DoubleClick += (s, e) =>
            {
                if (listBox.SelectedItem is not PresupuestoValidationService.ValidationIssue issue)
                    return;

                irAConcepto(issue);
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            };

            var lblHint = new Label
            {
                Name = "lblHintInconsistencias",
                Dock = DockStyle.Bottom,
                Height = 30,
                Padding = new Padding(12, 0, 12, 8),
                BackColor = SoproTheme.Colors.Surface,
                ForeColor = SoproTheme.Colors.Muted,
                Font = SoproTheme.Fonts.Subtitle,
                Text = hint,
                AccessibleName = hint
            };

            SoproDialogTheme.AplicarCromoDialogo(dialog, TamanoClienteInconsistencias, centroPantalla: false);
            dialog.AccessibleDescription = "Diálogo de inconsistencias del presupuesto. " + hint;

            var encabezado = SoproDialogTheme.CrearEncabezado(titulo, mensaje);

            var pie = SoproDialogTheme.CrearPie();
            pie.Name = "pieInconsistencias";
            void AlinearAcciones() => SoproDialogTheme.AlinearBotonesPie(pie, btnCerrar);
            pie.Resize += (_, _) => AlinearAcciones();
            btnCerrar.SizeChanged += (_, _) => AlinearAcciones();
            pie.Controls.Add(btnCerrar);

            var tarjeta = SoproDialogTheme.CrearTarjeta();
            tarjeta.Name = "tarjetaInconsistencias";
            tarjeta.Controls.Add(listBox);
            tarjeta.Controls.Add(lblHint);

            var cuerpo = new Panel
            {
                Name = "cuerpoInconsistencias",
                Dock = DockStyle.Fill,
                BackColor = SoproTheme.Colors.CenterBg,
                Padding = new Padding(
                    SoproDialogTheme.MargenHorizontalContenido, 20,
                    SoproDialogTheme.MargenHorizontalContenido, 20)
            };
            cuerpo.Controls.Add(tarjeta);

            dialog.Controls.Add(cuerpo);
            dialog.Controls.Add(pie);
            dialog.Controls.Add(encabezado);
            ChromeFlotanteHost.Hospedar(encabezado, dialog, "encabezadoInconsistenciasHost", dialog.BackColor);

            // Al final: reacomodar los botones al pie los desparenta del Form
            // y WinForms limpia la asignación (mismo patrón que AplicarCromoEditor).
            dialog.AcceptButton = btnCerrar;

            return dialog;
        }

        private void IrAConceptoConInconsistencia(PresupuestoValidationService.ValidationIssue issue)
        {
            if (issue?.ConceptoId == null)
                return;

            for (int i = 0; i < dgvPresupuesto.Rows.Count; i++)
            {
                var row = dgvPresupuesto.Rows[i];
                if (row.Tag is not ConceptoPresupuesto concepto || concepto.Id != issue.ConceptoId.Value)
                    continue;

                dgvPresupuesto.ClearSelection();
                row.Selected = true;
                var targetCell = ObtenerCeldaPorNombreInterno(i, "Cantidad")
                    ?? ObtenerCeldaPorNombreInterno(i, "PrecioUnitario")
                    ?? row.Cells.Cast<DataGridViewCell>().FirstOrDefault();
                if (targetCell != null)
                    dgvPresupuesto.CurrentCell = targetCell;
                dgvPresupuesto.FirstDisplayedScrollingRowIndex = i;
                dgvPresupuesto.Focus();
                break;
            }
        }

        private void MostrarAdvertenciaValidacionEnApertura()
        {
            if (_validacionAperturaMostrada)
                return;

            _validacionAperturaMostrada = true;
            ValidarPresupuestoAntesDeContinuar(bloquear: false, titulo: "Advertencia de presupuesto");
        }
    }
}