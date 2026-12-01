using System.ComponentModel;
using SOPRO.Application.DTOs.Programacion;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Helpers;

namespace SOPRO.WinForms.Forms
{
    public partial class FormCalendarioLaboral : Form
    {
        private readonly SOPROContext _context;
        private readonly Proyecto _proyecto;
        private readonly int? _calendarioId;
        private readonly ProgramacionLoadService _loadService = new();
        private readonly ProgramacionPersistenceService _persistenceService = new();
        private BindingList<CalendarExceptionEditDto> _excepciones = new();

        public bool CalendarioActualizado { get; private set; }

        public FormCalendarioLaboral(SOPROContext context, Proyecto proyecto, int? calendarioId)
        {
            _context = context;
            _proyecto = proyecto;
            _calendarioId = calendarioId;
            InitializeComponent();
            ConfigurarFormulario();
            AplicarTema();
        }

        private void ConfigurarFormulario()
        {
            FormRenderHelper.OptimizarRender(this);
            dgvExcepciones.AutoGenerateColumns = false;
            dgvExcepciones.AplicarEstiloSOPRO();
            DgvCeldaHelper.Aplicar(dgvExcepciones);

            colTipoExcepcion.DataSource = Enum.GetValues(typeof(TipoExcepcionCalendario));
        }

        /// <summary>
        /// Tema del diálogo de calendario laboral (issue #235): viste el cuerpo
        /// del formulario, el grupo de días, los rótulos, los cuadros de
        /// texto, los checkboxes y los botones con los tokens de la paleta
        /// activa del proceso (<see cref="SoproTheme"/>), coherente con los
        /// tres presets (Azul claro, Grafito claro, Verde claro) y con los
        /// diálogos hermanos (Datos del proyecto #231, Porcentajes #229,
        /// Indirectos #205).
        ///
        /// Sólo colores: el borde redimensionable, la barra de título nativa,
        /// el layout, tamaños, fuentes, padding y anclas quedan intactos; sin
        /// host ni reconstrucción de controles. Nunca toca textos, TabIndex,
        /// Enabled, ReadOnly, DialogResult, eventos, DataSource ni selección.
        /// Los DateTimePicker quedan nativos (show-updown de hora): sus
        /// propiedades de color no afectan el campo de forma fiable.
        /// Idempotente: sólo fija propiedades de color, sin pintados ni
        /// suscripciones acumulables. Se llama DESPUÉS de
        /// <see cref="ConfigurarFormulario"/> para que el chrome de rejilla
        /// corra tras <see cref="DataGridViewStyleHelper.AplicarEstiloSOPRO"/>
        /// y <see cref="DgvCeldaHelper.Aplicar"/>.
        /// </summary>
        private void AplicarTema()
        {
            // Aire de la ventana que rodea a los controles (mismo registro
            // que Datos del proyecto y Programa de Obra).
            BackColor = SoproTheme.Colors.CenterBg;

            TemarEtiquetas();
            TemarGrupoDias();
            TemarEditores();
            TemarBotones();
            TemarGridExcepciones();
        }

        private void TemarEtiquetas()
        {
            // Rótulos de campo: apagados pero legibles sobre la superficie
            // (≥5:1 en los tres presets), mismo registro que #231.
            lblNombre.ForeColor = SoproTheme.Colors.Ink2;
            lblHoraInicio.ForeColor = SoproTheme.Colors.Ink2;
            lblHoraFin.ForeColor = SoproTheme.Colors.Ink2;

            // Rótulo de sección "Excepciones": tinta de dato activa. El control
            // permanece oculto (Visible intacto); sólo color por coherencia.
            lblExcepciones.ForeColor = SoproTheme.Colors.Ink;
        }

        private void TemarGrupoDias()
        {
            // Título del grupo en tinta plena (jerarquía sobre el contenido).
            grpDias.ForeColor = SoproTheme.Colors.Ink;

            // Texto de cada checkbox: tinta de dato, un escalón bajo el
            // título. Sin tocar Checked ni UseVisualStyleBackColor.
            chkLunes.ForeColor = SoproTheme.Colors.Ink2;
            chkMartes.ForeColor = SoproTheme.Colors.Ink2;
            chkMiercoles.ForeColor = SoproTheme.Colors.Ink2;
            chkJueves.ForeColor = SoproTheme.Colors.Ink2;
            chkViernes.ForeColor = SoproTheme.Colors.Ink2;
            chkSabado.ForeColor = SoproTheme.Colors.Ink2;
            chkDomingo.ForeColor = SoproTheme.Colors.Ink2;
        }

        private void TemarEditores()
        {
            // Campo de texto: superficie del tema con tinta de dato.
            txtNombre.BackColor = SoproTheme.Colors.Surface;
            txtNombre.ForeColor = SoproTheme.Colors.Ink;

            // dtpHoraInicio/dtpHoraFin quedan nativos: DateTimePicker no honra
            // BackColor/ForeColor de forma fiable y el campo de hora
            // show-updown no se reviste.
        }

        private void TemarBotones()
        {
            // Guardar: acción primaria de marca (mismo patrón que Guardar en
            // #231). Texto/eventos intactos. FlatStyle explícito: el Designer
            // no lo declara, y con FlatStyle.Standard el nativo ignora
            // FlatAppearance (hover/presionado de la paleta quedaban muertos);
            // Flat + UseVisualStyleBackColor=false es el patrón compartido de
            // SoproDialogTheme y de los botones primarios de los hermanos.
            btnGuardar.FlatStyle = FlatStyle.Flat;
            btnGuardar.UseVisualStyleBackColor = false;
            btnGuardar.FlatAppearance.BorderSize = 0;
            btnGuardar.ForeColor = SoproTheme.Colors.OnBrand;
            btnGuardar.BackColor = SoproTheme.Colors.RibbonActive;
            btnGuardar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnGuardar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Guardar
            // (mismo registro que Cancelar en #231, que también es Flat).
            btnCancelar.FlatStyle = FlatStyle.Flat;
            btnCancelar.UseVisualStyleBackColor = false;
            btnCancelar.FlatAppearance.BorderSize = 1;
            btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            btnCancelar.BackColor = SoproTheme.Colors.Surface;
            btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;

            // Agregar/Eliminar día: comandos secundarios sobre la misma
            // superficie, tinta de dato y hairline (registro del chrome claro
            // de #227). Sin tocar los textos "+ Agregar día"/"- Eliminar día".
            TemarBotonSecundario(btnAgregarExcepcion);
            TemarBotonSecundario(btnEliminarExcepcion);
        }

        private static void TemarBotonSecundario(System.Windows.Forms.Button boton)
        {
            // FlatStyle explícito: el Designer no lo declara y sin Flat el
            // nativo ignora el hairline y los estados hover/presionado
            // (mismo argumento que la primaria). Sólo render: sin cambios de
            // geometría ni eventos.
            boton.FlatStyle = FlatStyle.Flat;
            boton.UseVisualStyleBackColor = false;
            boton.UseVisualStyleBackColor = false;
            boton.FlatAppearance.BorderSize = 1;
            boton.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            boton.ForeColor = SoproTheme.Colors.Ink2;
            boton.BackColor = SoproTheme.Colors.Surface;
            boton.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            boton.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        /// <summary>
        /// Chrome de rejilla de las excepciones. Corre DESPUÉS de
        /// <see cref="DataGridViewStyleHelper.AplicarEstiloSOPRO"/> y de
        /// <see cref="DgvCeldaHelper.Aplicar"/> en el ctor (ambos re-fijan
        /// tonos duros: fondo blanco, grises de encabezado y selección azulada
        /// de fila). Sólo fondo, líneas y encabezados de columna/fila: ni
        /// zebra (<c>AlternatingRowsDefaultCellStyle</c>), ni
        /// <c>DefaultCellStyle</c>, ni modos de selección, ni visibilidad de
        /// encabezados de fila (el helper los hace visibles y ese
        /// comportamiento se conserva tal cual), ni DataSource, columnas,
        /// valores del combo ni formato por fila. Patrón
        /// read-mutate-assign-back: el getter del estilo puede devolver copias
        /// desechables, así que el objeto style se reasigna SIEMPRE al grid.
        /// </summary>
        private void TemarGridExcepciones()
        {
            // Surface es blanco en los tres presets: el cuerpo de la hoja
            // permanece blanco y el zebra del helper se respeta tal cual.
            dgvExcepciones.BackgroundColor = SoproTheme.Colors.Surface;
            dgvExcepciones.GridColor = SoproTheme.Colors.GridLine;
            dgvExcepciones.EnableHeadersVisualStyles = false;

            // Encabezados de columna: banda HeaderBg con tinta plena.
            var encabezados = dgvExcepciones.ColumnHeadersDefaultCellStyle;
            encabezados.BackColor = SoproTheme.Colors.HeaderBg;
            encabezados.ForeColor = SoproTheme.Colors.Ink;
            encabezados.SelectionBackColor = SoproTheme.Colors.HeaderBg;
            encabezados.SelectionForeColor = SoproTheme.Colors.Ink;
            encabezados.Font = SoproTheme.Fonts.GridHeader;
            dgvExcepciones.ColumnHeadersDefaultCellStyle = encabezados;

            // Encabezados de fila: DgvCeldaHelper fija grises y azules duros
            // tras su llamada; aquí sólo se re-mapean al preset, sin editar
            // el helper compartido ni tocar la visibilidad.
            var encabezadosFila = dgvExcepciones.RowHeadersDefaultCellStyle;
            encabezadosFila.BackColor = SoproTheme.Colors.HeaderBg;
            encabezadosFila.ForeColor = SoproTheme.Colors.Ink2;
            encabezadosFila.SelectionBackColor = SoproTheme.Colors.SelBg;
            encabezadosFila.SelectionForeColor = SoproTheme.Colors.OnSelection;
            dgvExcepciones.RowHeadersDefaultCellStyle = encabezadosFila;
        }

        private void FormCalendarioLaboral_Load(object sender, EventArgs e)
        {
            var dto = _loadService.LoadCalendar(_context, _proyecto.Id, _calendarioId);

            txtNombre.Text = dto.Nombre;
            chkLunes.Checked = dto.Lunes;
            chkMartes.Checked = dto.Martes;
            chkMiercoles.Checked = dto.Miercoles;
            chkJueves.Checked = dto.Jueves;
            chkViernes.Checked = dto.Viernes;
            chkSabado.Checked = dto.Sabado;
            chkDomingo.Checked = dto.Domingo;
            dtpHoraInicio.Value = DateTime.Today.Add(dto.HoraInicio);
            dtpHoraFin.Value = DateTime.Today.Add(dto.HoraFin);

            _excepciones = new BindingList<CalendarExceptionEditDto>(dto.Excepciones.OrderBy(x => x.Fecha).ToList());
            dgvExcepciones.DataSource = _excepciones;
        }

        private void btnAgregarExcepcion_Click(object sender, EventArgs e)
        {
            _excepciones.Add(new CalendarExceptionEditDto
            {
                Fecha = DateTime.Today,
                Tipo = TipoExcepcionCalendario.Inhabil
            });
        }

        private void btnEliminarExcepcion_Click(object sender, EventArgs e)
        {
            if (dgvExcepciones.CurrentRow?.DataBoundItem is CalendarExceptionEditDto dto)
            {
                _excepciones.Remove(dto);
            }
        }

        private void btnGuardar_Click(object sender, EventArgs e)
        {
            try
            {
                var dto = new CalendarEditDto
                {
                    Id = _calendarioId,
                    ProyectoId = _proyecto.Id,
                    Nombre = string.IsNullOrWhiteSpace(txtNombre.Text) ? "Calendario General" : txtNombre.Text.Trim(),
                    Lunes = chkLunes.Checked,
                    Martes = chkMartes.Checked,
                    Miercoles = chkMiercoles.Checked,
                    Jueves = chkJueves.Checked,
                    Viernes = chkViernes.Checked,
                    Sabado = chkSabado.Checked,
                    Domingo = chkDomingo.Checked,
                    HoraInicio = dtpHoraInicio.Value.TimeOfDay,
                    HoraFin = dtpHoraFin.Value.TimeOfDay,
                    Excepciones = _excepciones
                        .Where(x => x.Fecha != default)
                        .OrderBy(x => x.Fecha)
                        .ToList()
                };

                if (dto.HoraFin <= dto.HoraInicio)
                {
                    MessageBox.Show("La hora fin debe ser mayor a la hora inicio.", "Calendario", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var result = _persistenceService.SaveCalendar(_context, dto);
                if (!result.Ok)
                {
                    MessageBox.Show(result.Error, "Calendario", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                CalendarioActualizado = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo guardar el calendario: {ex.Message}", "Calendario", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnCancelar_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
