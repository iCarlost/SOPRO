using System;
using System.Windows.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    /// <summary>
    /// Tema del selector de vínculos de la calculadora de costo horario
    /// (issue #255): viste el diálogo modal de <c>SeleccionarVinculo&lt;T&gt;</c>
    /// con los tokens de la paleta activa del proceso (<see cref="SoproTheme"/>),
    /// coherente con el resto del formulario y del cromo de diálogos SOPRO.
    ///
    /// ALCANCE ESTRICTO: sólo colores y presentación de botones
    /// (FlatStyle/FlatAppearance/UseVisualStyleBackColor). No toca Text ni
    /// título, geometría (Width/Height/StartPosition/FormBorderStyle), Dock/
    /// Height/FlowDirection, parenting ni orden de controles, DisplayMember/
    /// items/selección/Enabled, DialogResult, AcceptButton/CancelButton,
    /// fuentes ni owner draw: el resaltado de selección de la lista sigue
    /// siendo renderizado por el SO. No muestra, cierra ni dispone controles,
    /// y no altera ninguna referencia ni estado del formulario.
    /// </summary>
    public partial class FormCalculoCostoHorario
    {
        /// <summary>
        /// Aplica el tema al selector de vínculos. Debe llamarse una sola vez,
        /// con el árbol de controles ya compuesto y las referencias
        /// <c>CancelButton</c>/<c>AcceptButton</c> ya asignadas, justo antes de
        /// <c>ShowDialog</c>. Es estático e idempotente: sólo fija colores y
        /// presentación de botones, sin suscripciones ni estado.
        /// </summary>
        internal static void AplicarTemaSelectorVinculo(
            Form dialog,
            ListBox lista,
            Label vacio,
            FlowLayoutPanel pie,
            Button cancelar,
            Button vincular)
        {
            ArgumentNullException.ThrowIfNull(dialog);
            ArgumentNullException.ThrowIfNull(lista);
            ArgumentNullException.ThrowIfNull(vacio);
            ArgumentNullException.ThrowIfNull(pie);
            ArgumentNullException.ThrowIfNull(cancelar);
            ArgumentNullException.ThrowIfNull(vincular);

            // Fondo del cuerpo del diálogo.
            dialog.BackColor = SoproTheme.Colors.CenterBg;

            // Lista de opciones: superficie con tinta; el resaltado de
            // selección lo sigue dibujando el sistema (sin owner draw).
            lista.BackColor = SoproTheme.Colors.Surface;
            lista.ForeColor = SoproTheme.Colors.Ink;

            // Banda vacía ("No hay elementos disponibles..."): fondo del
            // diálogo y rótulo apagado.
            vacio.BackColor = SoproTheme.Colors.CenterBg;
            vacio.ForeColor = SoproTheme.Colors.Muted;

            // Pie de acciones: superficie secundaria.
            pie.BackColor = SoproTheme.Colors.SecondaryBg;

            // "Vincular": única acción primaria de marca. UseVisualStyleBackColor
            // se desactiva para que WinForms no ignore el BackColor asignado.
            vincular.FlatStyle = FlatStyle.Flat;
            vincular.UseVisualStyleBackColor = false;
            vincular.FlatAppearance.BorderSize = 0;
            vincular.ForeColor = SoproTheme.Colors.OnBrand;
            vincular.BackColor = SoproTheme.Colors.RibbonActive;
            vincular.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            vincular.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // "Cancelar": secundario neutro con hairline y estados suaves.
            cancelar.FlatStyle = FlatStyle.Flat;
            cancelar.UseVisualStyleBackColor = false;
            cancelar.FlatAppearance.BorderSize = 1;
            cancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            cancelar.ForeColor = SoproTheme.Colors.Ink2;
            cancelar.BackColor = SoproTheme.Colors.Surface;
            cancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            cancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }
    }
}
