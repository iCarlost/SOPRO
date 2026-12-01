using SOPRO.Core.Entities;
using SOPRO.WinForms.Helpers;
using System;
using System.Windows.Forms;

namespace SOPRO.WinForms.Forms
{
    public partial class FormDatosProyecto : Form
    {
        public Proyecto Proyecto { get; private set; }

        private readonly bool _suppressGlobalFormatUpdates;
        private ToolTip? _toolTipFormatoBloqueado;

        /// <summary>
        /// Texto de ayuda para los controles de cálculo bloqueados en captura aislada.
        /// </summary>
        private const string TooltipFormatoBloqueado =
            "Heredado del proyecto original. Los cálculos copiados no se recalculan: " +
            "podrás cambiar el IVA y los decimales después de crear la copia.";

        /// <summary>
        /// Evento que se dispara cuando se actualizan los decimales del proyecto.
        /// </summary>
        public static event EventHandler DecimalesActualizados;

        public FormDatosProyecto()
        {
            InitializeComponent();
            Proyecto = new Proyecto();
            AplicarTema();
        }

        public FormDatosProyecto(Proyecto proyecto)
            : this(proyecto, suppressGlobalFormatUpdates: false)
        {
        }

        /// <summary>
        /// Variante para captura aislada (p. ej. duplicación de proyecto): al
        /// aceptar no actualiza <see cref="FormatoHelper"/> ni dispara
        /// <see cref="DecimalesActualizados"/>, porque el proyecto todavía no es
        /// el proyecto activo de la sesión.
        /// </summary>
        public FormDatosProyecto(Proyecto proyecto, bool suppressGlobalFormatUpdates)
        {
            InitializeComponent();
            Proyecto = proyecto;
            _suppressGlobalFormatUpdates = suppressGlobalFormatUpdates;
            LoadData();
            if (_suppressGlobalFormatUpdates) ConfigurarCalculoSoloLectura();
            AplicarTema();
        }

        /// <summary>
        /// Tema del diálogo de datos del proyecto (issue #231): viste el cuerpo
        /// de las pestañas, los rótulos, los editores y los botones con los
        /// tokens de la paleta activa del proceso (<see cref="SoproTheme"/>),
        /// coherente con los tres presets (Azul claro, Grafito claro, Verde
        /// claro) y con los módulos hermanos (Porcentajes #229, Indirectos
        /// #205, Financiamiento #219, Utilidad #215, FSR #217).
        ///
        /// Sólo colores: el borde FixedDialog, la barra de título nativa y la
        /// banda de pestañas quedan intactos; sin host ni reconstrucción de
        /// layout. Nunca toca Value/Minimum/Maximum/DecimalPlaces, Enabled,
        /// ReadOnly, TabIndex, textos, tamaños, fuentes, posiciones,
        /// DialogResult ni eventos. Los DateTimePicker quedan nativos: sus
        /// propiedades de color no afectan el campo de forma fiable y el
        /// calendario desplegable debe seguir siendo nativo. El aviso dinámico
        /// de duplicación (creado en
        /// <see cref="ConfigurarCalculoSoloLectura"/>) conserva su color
        /// propio y no se reviste.
        /// </summary>
        private void AplicarTema()
        {
            BackColor = SoproTheme.Colors.CenterBg;

            TemarTabs();
            TemarEtiquetas();
            TemarEditores();
            TemarBotones();
        }

        /// <summary>
        /// Sólo el CUERPO de cada página toma la superficie del tema. La banda
        /// de pestañas y su área restante quedan nativas (mismo registro que
        /// Indirectos): sin owner-draw el TabControl no expinta esa zona.
        /// </summary>
        private void TemarTabs()
        {
            foreach (var page in new[] { tabObra, tabCalculo })
            {
                page.UseVisualStyleBackColor = false;
                page.BackColor = SoproTheme.Colors.Surface;
            }
        }

        private void TemarEtiquetas()
        {
            // Encabezados de sección: tinta de dato activa, jerarquía sobre
            // los rótulos de campo.
            lblTituloImpuestos.ForeColor = SoproTheme.Colors.Ink;
            lblTituloDecimales.ForeColor = SoproTheme.Colors.Ink;

            // Rótulos de campo: apagados pero legibles (≥5:1 sobre el blanco
            // de la superficie en los tres presets).
            foreach (var rotulo in new[]
            {
                lblNombre, lblDescripcion, lblUbicacion, lblConvocante,
                lblContratista, lblApoderado, lblInicio, lblTermino, lblPlazo,
                lblIVA, lblDecCantidad, lblDecImporte, lblDecPorcentaje
            })
            {
                rotulo.ForeColor = SoproTheme.Colors.Ink2;
            }
        }

        private void TemarEditores()
        {
            // Campos de texto: superficie del tema con tinta de dato.
            foreach (var texto in new[]
            {
                txtNombre, txtDescripcion, txtUbicacion, txtConvocante,
                txtContratista, txtApoderado
            })
            {
                texto.BackColor = SoproTheme.Colors.Surface;
                texto.ForeColor = SoproTheme.Colors.Ink;
            }

            // Editores numéricos: el área editable interna y los botones +/-,
            // que son controles hijo del sistema, se alinean con la misma
            // superficie (los glifos nativos siguen pintados por el sistema).
            // Los editores deshabilitados de la captura aislada conservan su
            // render apagado nativo: aquí sólo se fija color.
            foreach (var nud in new[]
            {
                nudPlazo, nudIVA, nudDecimalesCantidad,
                nudDecimalesImporte, nudDecimalesPorcentaje
            })
            {
                nud.BackColor = SoproTheme.Colors.Surface;
                nud.ForeColor = SoproTheme.Colors.Ink;
                foreach (Control hijo in nud.Controls)
                    hijo.BackColor = SoproTheme.Colors.Surface;
            }

            // dtpInicio/dtpTermino quedan nativos: DateTimePicker no honra
            // BackColor/ForeColor de forma fiable y el calendario nativo no
            // se reviste.
        }

        private void TemarBotones()
        {
            // Guardar: acción primaria de marca (mismo patrón que Aplicar en
            // Porcentajes). Texto/eventos intactos.
            btnGuardar.FlatAppearance.BorderSize = 0;
            btnGuardar.ForeColor = SoproTheme.Colors.OnBrand;
            btnGuardar.BackColor = SoproTheme.Colors.RibbonActive;
            btnGuardar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.BrandHover;
            btnGuardar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.RibbonDown;

            // Cancelar: salida neutral, apagada sin competir con Guardar
            // (mismo registro que Cancelar en Porcentajes).
            btnCancelar.UseVisualStyleBackColor = false;
            btnCancelar.FlatAppearance.BorderSize = 1;
            btnCancelar.FlatAppearance.BorderColor = SoproTheme.Colors.SurfaceBorder;
            btnCancelar.ForeColor = SoproTheme.Colors.Muted;
            btnCancelar.BackColor = SoproTheme.Colors.Surface;
            btnCancelar.FlatAppearance.MouseOverBackColor = SoproTheme.Colors.HoverBg;
            btnCancelar.FlatAppearance.MouseDownBackColor = SoproTheme.Colors.SelBg;
        }

        /// <summary>
        /// En captura aislada (duplicación) los cálculos copiados no se recalculan:
        /// se bloquea el IVA y los decimales mostrando los valores heredados y se
        /// deja nota visible con tu-tooltip explicativo. Metadatos siguen editables.
        /// </summary>
        private void ConfigurarCalculoSoloLectura()
        {
            _toolTipFormatoBloqueado = new ToolTip
            {
                AutoPopDelay = 5000,
                InitialDelay = 200,
                ReshowDelay  = 100
            };

            Control[] controlesCalculo =
            {
                nudIVA, nudDecimalesCantidad, nudDecimalesImporte, nudDecimalesPorcentaje
            };

            foreach (Control control in controlesCalculo)
            {
                control.Enabled = false;
                _toolTipFormatoBloqueado.SetToolTip(control, TooltipFormatoBloqueado);
            }

            var aviso = new Label
            {
                AutoSize  = true,
                Location  = new System.Drawing.Point(20, 330),
                ForeColor = System.Drawing.Color.FromArgb(110, 110, 110),
                Font      = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Italic),
                Text      = "ℹ Duplicación: IVA y decimales se heredan del proyecto original, ya que " +
                            "los cálculos copiados no se recalculan.\nPuedes ajustarlos en la copia " +
                            "después de guardarla."
            };
            tabCalculo.Controls.Add(aviso);
        }

        private void LoadData()
        {
            if (Proyecto == null) return;

            // Tab Obra
            txtNombre.Text      = Proyecto.Nombre;
            txtDescripcion.Text = Proyecto.Descripcion;
            txtUbicacion.Text   = Proyecto.Ubicacion;
            txtConvocante.Text  = Proyecto.Convocante;
            txtContratista.Text = Proyecto.Contratista;
            txtApoderado.Text   = Proyecto.ApoderadoLegal;
            dtpInicio.Value     = Proyecto.FechaInicio;
            dtpTermino.Value    = Proyecto.FechaTermino;
            nudPlazo.Value      = Proyecto.PlazoEjecucion;

            // Tab Cálculo
            nudIVA.Value                 = Proyecto.PorcentajeIVA;
            nudDecimalesCantidad.Value   = Proyecto.DecimalesCantidad;
            nudDecimalesImporte.Value    = Proyecto.DecimalesImporte;
            nudDecimalesPorcentaje.Value = Proyecto.DecimalesPorcentaje;
        }

        private void BtnGuardar_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtNombre.Text))
            {
                MessageBox.Show("El nombre de la obra es obligatorio.", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tabControl.SelectedIndex = 0;
                txtNombre.Focus();
                return;
            }

            // Tab Obra
            Proyecto.Nombre        = txtNombre.Text.Trim();
            Proyecto.Descripcion   = txtDescripcion.Text.Trim();
            Proyecto.Ubicacion     = txtUbicacion.Text.Trim();
            Proyecto.Convocante    = txtConvocante.Text.Trim();
            Proyecto.Contratista   = txtContratista.Text.Trim();
            Proyecto.ApoderadoLegal= txtApoderado.Text.Trim();
            Proyecto.FechaInicio   = dtpInicio.Value;
            Proyecto.FechaTermino  = dtpTermino.Value;
            Proyecto.PlazoEjecucion= (int)nudPlazo.Value;

            // Tab Cálculo: en captura aislada se conservan los valores heredados
            // del original; los cálculos copiados no se recalculan.
            if (!_suppressGlobalFormatUpdates)
            {
                Proyecto.PorcentajeIVA       = nudIVA.Value;
                Proyecto.DecimalesCantidad   = (int)nudDecimalesCantidad.Value;
                Proyecto.DecimalesImporte    = (int)nudDecimalesImporte.Value;
                Proyecto.DecimalesPorcentaje = (int)nudDecimalesPorcentaje.Value;

                // Actualizar FormatoHelper para que todos los forms usen la nueva configuración
                FormatoHelper.EstablecerProyecto(Proyecto);

                // Disparar evento para refrescar grids abiertos
                DecimalesActualizados?.Invoke(this, EventArgs.Empty);
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private void btnCancelar_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
