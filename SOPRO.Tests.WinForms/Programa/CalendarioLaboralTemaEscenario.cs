using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Programacion;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Programa;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormCalendarioLaboral"/>
/// (issue #235): proyecto SQLite temporal real, paleta activa por preset,
/// calendario con excepciones sembradas y restauración de la paleta global
/// del proceso al liberar.
///
/// El formulario se construye REAL y se ejecuta su <c>Load</c> REAL (evento
/// <see cref="Form.Load"/> vía <see cref="Form.OnLoad"/>) para poblar los
/// controles desde la base; no se usa <c>Show()</c> ni <c>ShowDialog()</c>.
/// El cierre sólo ocurre cuando un test invoca los manejadores reales de
/// Guardar/Cancelar, que llaman a <c>Close()</c>.
///
/// La costura del tema (<c>AplicarTema</c>) es parte del contrato del
/// producto: se localiza por reflexión (mismo patrón que los módulos
/// hermanos) y su ausencia hace fallar los tests, nunca se simula el tema.
/// </summary>
internal sealed class CalendarioLaboralTemaEscenario : IDisposable
{
    public const string NombreCalendarioBase = "Calendario base";
    public const string NombrePrimeraExcepcion = "Descanso obligatorio";
    public const string NombreSegundaExcepcion = "Suspensión por lluvia";

    public static readonly DateTime FechaPrimeraExcepcion = new(2026, 2, 16);
    public static readonly DateTime FechaSegundaExcepcion = new(2026, 2, 9);

    private const string CampoExcepciones = "_excepciones";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaCalendario",
        "AplicarTemaCalendarioLaboral",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "Tematizar",
    };

    private static readonly string[] NombresMetodoTemaGrid =
    {
        "AplicarTemaGrid",
        "AplicarTemaGrids",
        "AplicarTemaRejilla",
        "AplicarTemaDgv",
        "AplicarTemaExcepciones",
        "AplicarTemaGridExcepciones",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;

    public CalendarioLaboralTemaEscenario(SoproTemaPreset preset)
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_calendario_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        SOPROContext? contexto = null;
        FormCalendarioLaboral? form = null;
        try
        {
            DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
            contexto = new SOPROContext(DbPath);
            Contexto = contexto;
            Contexto.Database.EnsureDeleted();
            Contexto.Database.EnsureCreated();

            Proyecto = CrearProyecto(Contexto);
            CalendarioId = CrearCalendarioConExcepciones(Contexto, Proyecto.Id);
            Contexto.ChangeTracker.Clear();

            form = new FormCalendarioLaboral(Contexto, Proyecto, CalendarioId);
            Form = form;
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            InvocarCargaReal();
        }
        catch
        {
            form?.Dispose();
            contexto?.Dispose();
            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public int CalendarioId { get; }

    public FormCalendarioLaboral Form { get; }

    public DataGridView Grid => (DataGridView)Buscar("dgvExcepciones");

    public TextBox TxtNombre => (TextBox)Buscar("txtNombre");

    public Button BtnGuardar => (Button)Buscar("btnGuardar");

    public Button BtnCancelar => (Button)Buscar("btnCancelar");

    public DateTimePicker DtpHoraInicio => (DateTimePicker)Buscar("dtpHoraInicio");

    public DateTimePicker DtpHoraFin => (DateTimePicker)Buscar("dtpHoraFin");

    public IReadOnlyList<CheckBox> CasillasDias
        => new[]
        {
            (CheckBox)Buscar("chkLunes"),
            (CheckBox)Buscar("chkMartes"),
            (CheckBox)Buscar("chkMiercoles"),
            (CheckBox)Buscar("chkJueves"),
            (CheckBox)Buscar("chkViernes"),
            (CheckBox)Buscar("chkSabado"),
            (CheckBox)Buscar("chkDomingo"),
        };

    public Control Buscar(string nombre)
        => Form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
           ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

    // ═════════════════════════ Costuras del tema ═════════════════════════

    public static bool TemaDisponible => MetodoTema() != null;

    public static MethodInfo? MetodoTema()
        => BuscarMetodo(typeof(FormCalendarioLaboral), NombresMetodoTema);

    public static MethodInfo? MetodoTemaGrid()
        => BuscarMetodo(typeof(FormCalendarioLaboral), NombresMetodoTemaGrid);

    /// <summary>Aplica chrome y rejilla con la ruta real del producto.</summary>
    public void AplicarTema()
    {
        MethodInfo metodo = MetodoTema()
            ?? throw new AssertFailedException(
                "FormCalendarioLaboral no expone AplicarTema(); la costura del tema es obligatoria.");

        Invocar(metodo);
        Form.PerformLayout();

        MethodInfo? grid = MetodoTemaGrid();
        if (grid != null)
        {
            Invocar(grid);
            Form.PerformLayout();
        }
    }

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    /// <summary>Ejecuta el handler real de un botón por su método privado.</summary>
    public void InvocarHandler(string nombre)
    {
        MethodInfo metodo = typeof(FormCalendarioLaboral).GetMethod(
                nombre, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException($"No se encontró el handler {nombre}.");

        Invocar(metodo, null, EventArgs.Empty);

        // Guardar/Cancelar cierran el formulario: Close() sin handle lo libera.
        if (!Form.IsDisposed)
            Form.PerformLayout();
    }

    public BindingList<CalendarExceptionEditDto> LeerExcepciones()
    {
        FieldInfo campo = typeof(FormCalendarioLaboral).GetField(
                CampoExcepciones, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException($"No se encontró el campo {CampoExcepciones}.");

        return (BindingList<CalendarExceptionEditDto>)campo.GetValue(Form)!;
    }

    public EspiaEventosCalendario CrearEspia() => new(Form, LeerExcepciones());

    // ═════════════════════════ Capturas de estado ═════════════════════════

    public EstadoCalendario CapturarEstados()
        => new(
            Ventana: CapturarVentana(),
            Tiempos: CapturarTiempos(),
            Controles: CapturarControles(),
            ComboDatasource: CapturarComboDatasource(),
            Vinculacion: CapturarVinculacion(),
            CuerpoYZebra: CapturarCuerpoYZebra(),
            Base: CapturarBase());

    /// <summary>Árbol de controles (nombres/tipos/padres): hosts y estructura.</summary>
    public string CapturarArbolControles()
        => JsonSerializer.Serialize(new
        {
            Form.Controls.Count,
            ChromeFlotante = Form.Controls.OfType<ChromeFlotanteHost>()
                .Select(h => $"{h.Name}|{h.Superficie?.Name}|{h.Parent?.Name}")
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList(),
            Arbol = EnumerarControles(Form)
                .Select(c => new
                {
                    Tipo = c.GetType().Name,
                    c.Name,
                    Padre = c.Parent?.Name,
                    Indice = c.Parent?.Controls.GetChildIndex(c) ?? -1,
                })
                .ToList(),
        });

    public string CapturarVentana()
        => JsonSerializer.Serialize(new
        {
            Form.Text,
            Form.ClientSize,
            Form.MinimumSize,
            Form.MaximumSize,
            BorderStyle = Form.FormBorderStyle.ToString(),
            Form.MaximizeBox,
            Form.MinimizeBox,
            Form.ShowInTaskbar,
            AutoScale = Form.AutoScaleMode.ToString(),
            StartPosition = Form.StartPosition.ToString(),
            AcceptButton = (Form.AcceptButton as Control)?.Name,
            CancelButton = (Form.CancelButton as Control)?.Name,
            Form.Controls.Count,
            ChromeFlotante = Form.Controls.OfType<ChromeFlotanteHost>().Count(),
            Arbol = CapturarArbolControles(),
        });

    public string CapturarTiempos()
        => JsonSerializer.Serialize(new
        {
            Inicio = new
            {
                DtpHoraInicio.Value,
                DtpHoraInicio.Format,
                DtpHoraInicio.ShowUpDown,
                DtpHoraInicio.CustomFormat,
                Bounds = DtpHoraInicio.Bounds,
            },
            Fin = new
            {
                DtpHoraFin.Value,
                DtpHoraFin.Format,
                DtpHoraFin.ShowUpDown,
                DtpHoraFin.CustomFormat,
                Bounds = DtpHoraFin.Bounds,
            },
        });

    public string CapturarControles()
        => JsonSerializer.Serialize(EnumerarControles(Form)
            .Select(c => new
            {
                Ruta = Ruta(c),
                Tipo = c.GetType().Name,
                c.Name,
                c.Text,
                Bounds = c.Bounds,
                c.ClientSize,
                c.TabIndex,
                Anchor = c.Anchor.ToString(),
                Dock = c.Dock.ToString(),
                c.Visible,
                c.Enabled,
                c.AutoSize,
                Casilla = c is CheckBox chk ? $"{chk.Checked}|{chk.CheckState}|{chk.ThreeState}" : null,
                Fecha = c is DateTimePicker dtp
                    ? $"{dtp.Value:O}|{dtp.Format}|{dtp.ShowUpDown}|{dtp.CustomFormat}"
                    : null,
                Boton = c is Button btn
                    ? $"{btn.DialogResult}|{btn.UseVisualStyleBackColor}|{btn.FlatStyle}"
                    : null,
                Caja = c is TextBox txt
                    ? $"{txt.Multiline}|{txt.ReadOnly}|{txt.MaxLength}|{txt.UseSystemPasswordChar}"
                    : null,
            })
            .ToList());

    public string CapturarComboDatasource()
    {
        var columna = (DataGridViewComboBoxColumn)(Grid.Columns["colTipoExcepcion"]
            ?? throw new AssertFailedException("No se encontró la columna colTipoExcepcion."));

        return JsonSerializer.Serialize(new
        {
            columna.Name,
            DataSource = columna.DataSource?.GetType().FullName,
            Valores = columna.DataSource is System.Collections.IEnumerable items
                ? items.Cast<object?>().Select(i => i?.ToString()).ToList()
                : new List<string?>(),
            ValueType = columna.ValueType?.FullName,
            DisplayStyle = columna.DisplayStyle.ToString(),
            columna.FlatStyle,
            columna.DisplayMember,
            columna.ValueMember,
            Autorigen = Grid.AutoGenerateColumns,
        });
    }

    public string CapturarVinculacion()
    {
        BindingList<CalendarExceptionEditDto> lista = LeerExcepciones();
        object? dataSource = Grid.DataSource;

        return JsonSerializer.Serialize(new
        {
            Lista = lista.GetType().FullName,
            ListaCantidad = lista.Count,
            DataSource = dataSource?.GetType().FullName,
            DataSourceEsLaLista = ReferenceEquals(dataSource, lista),
            Conexion = (dataSource as BindingSource)?.DataSource?.GetType().FullName,
            Grid.Rows.Count,
            Filas = Grid.Rows.Cast<DataGridViewRow>()
                .Where(r => !r.IsNewRow)
                .Select(r => r.DataBoundItem is CalendarExceptionEditDto dto
                    ? $"{dto.Id}|{dto.Fecha:O}|{dto.Descripcion}|{dto.Tipo}"
                    : r.DataBoundItem?.GetType().FullName ?? "<null>")
                .ToList(),
            CurrentCell = Grid.CurrentCell == null
                ? null
                : $"{Grid.CurrentCell.RowIndex}|{Grid.CurrentCell.ColumnIndex}",
            CurrentRow = Grid.CurrentRow?.Index,
            SelectedRows = Grid.SelectedRows.Count,
            SelectedCells = Grid.SelectedCells.Count,
            FirstDisplayed = Grid.FirstDisplayedScrollingRowIndex,
            Orden = $"{Grid.SortedColumn?.Name}|{Grid.SortOrder}",
        });
    }

    public string CapturarCuerpoYZebra()
        => JsonSerializer.Serialize(new
        {
            Grid.SelectionMode,
            Grid.MultiSelect,
            Grid.EditMode,
            Grid.AllowUserToAddRows,
            Grid.AllowUserToDeleteRows,
            Grid.AllowUserToOrderColumns,
            Grid.ReadOnly,
            Grid.RowHeadersVisible,
            Grid.RowHeadersWidth,
            RowHeadersWidthSizeMode = Grid.RowHeadersWidthSizeMode.ToString(),
            Grid.RowTemplate.Height,
            CellBorderStyle = Grid.CellBorderStyle.ToString(),
            BorderStyle = Grid.BorderStyle.ToString(),
            ColumnHeadersHeightSizeMode = Grid.ColumnHeadersHeightSizeMode.ToString(),
            Grid.ColumnHeadersHeight,
            DefaultCellStyle = FirmaEstilo(Grid.DefaultCellStyle),
            Alternating = FirmaEstilo(Grid.AlternatingRowsDefaultCellStyle),
            RowTemplate = FirmaEstilo(Grid.RowTemplate.DefaultCellStyle),
            Columnas = Grid.Columns.Cast<DataGridViewColumn>()
                .Select(c => new
                {
                    c.Name,
                    c.DataPropertyName,
                    c.HeaderText,
                    c.Width,
                    c.MinimumWidth,
                    c.Visible,
                    c.DisplayIndex,
                    c.ReadOnly,
                    AutoSizeMode = c.AutoSizeMode.ToString(),
                    SortMode = c.SortMode.ToString(),
                    DefaultCellStyle = FirmaEstilo(c.DefaultCellStyle),
                })
                .ToList(),
            Filas = Grid.Rows.Cast<DataGridViewRow>()
                .Select(r => FirmaEstilo(r.DefaultCellStyle))
                .ToList(),
            Celdas = Grid.Rows.Cast<DataGridViewRow>()
                .Where(r => !r.IsNewRow)
                .Select(r => string.Join("|", r.Cells.Cast<DataGridViewCell>()
                    .Select(c => FirmaEstilo(c.Style))))
                .ToList(),
        });

    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var calendarios = lectura.CalendariosLaborales.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.ProyectoId,
                c.Nombre,
                c.Lunes,
                c.Martes,
                c.Miercoles,
                c.Jueves,
                c.Viernes,
                c.Sabado,
                c.Domingo,
                c.HoraInicio,
                c.HoraFin,
                c.Activo,
            })
            .ToList();

        var excepciones = lectura.ExcepcionesCalendario.AsNoTracking()
            .Where(e => e.CalendarioLaboralId == CalendarioId)
            .OrderBy(e => e.Id)
            .Select(e => new { e.Id, e.CalendarioLaboralId, e.Fecha, e.Descripcion, e.Tipo })
            .ToList();

        var proyecto = lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => new { p.Id, p.Nombre, p.FechaModificacion })
            .Single();

        return JsonSerializer.Serialize(new { Proyecto = proyecto, Calendarios = calendarios, Excepciones = excepciones });
    }

    public IReadOnlyList<ExcepcionCalendario> LeerExcepcionesEnBase()
    {
        using var lectura = new SOPROContext(DbPath);
        return lectura.ExcepcionesCalendario.AsNoTracking()
            .Where(e => e.CalendarioLaboralId == CalendarioId)
            .OrderBy(e => e.Fecha)
            .ToList();
    }

    public CalendarioLaboral LeerCalendarioEnBase()
    {
        using var lectura = new SOPROContext(DbPath);
        return lectura.CalendariosLaborales.AsNoTracking()
            .Single(c => c.Id == CalendarioId);
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private void InvocarCargaReal()
    {
        MethodInfo onLoad = typeof(Form).GetMethod(
                "OnLoad", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertFailedException("No se encontró Form.OnLoad.");

        try
        {
            onLoad.Invoke(Form, new object?[] { EventArgs.Empty });
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }

        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();
    }

    private static IReadOnlyList<Control> EnumerarControles(Control raiz)
    {
        var lista = new List<Control>();

        void Recorrer(Control padre)
        {
            foreach (Control hijo in padre.Controls)
            {
                lista.Add(hijo);

                // El DataGridView crea controles internos (scrollbars, etc.)
                // que no forman parte del contrato del formulario.
                if (hijo is DataGridView)
                    continue;

                Recorrer(hijo);
            }
        }

        Recorrer(raiz);
        return lista;
    }

    private static string Ruta(Control control)
    {
        var partes = new List<string>();
        Control? actual = control;
        while (actual != null && actual is not System.Windows.Forms.Form)
        {
            partes.Insert(0, string.IsNullOrEmpty(actual.Name)
                ? $"#{actual.Parent?.Controls.GetChildIndex(actual)}"
                : actual.Name);
            actual = actual.Parent;
        }

        return string.Join("/", partes);
    }

    private static MethodInfo? BuscarMetodo(Type tipo, IEnumerable<string> nombres)
    {
        foreach (string nombre in nombres)
        {
            MethodInfo? metodo = tipo.GetMethod(
                nombre,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            if (metodo != null && metodo.GetParameters().Length == 0)
                return metodo;
        }

        return null;
    }

    private void Invocar(MethodInfo metodo, params object?[]? argumentos)
    {
        try
        {
            metodo.Invoke(Form, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    /// <summary>
    /// Contrato de cuerpo/zebra de la rejilla: selección, filas, estilos de
    /// celda y encabezados de fila. Excluye los tokens de chrome (fondo,
    /// líneas, colores de encabezado) que el tema SÍ pinta.
    /// </summary>
    public static string CapturarCuerpoGrid(DataGridView grid)
        => JsonSerializer.Serialize(new
        {
            grid.SelectionMode,
            grid.MultiSelect,
            grid.EditMode,
            grid.AllowUserToAddRows,
            grid.AllowUserToDeleteRows,
            grid.RowHeadersVisible,
            grid.RowHeadersWidth,
            grid.RowTemplate.Height,
            DefaultCellStyle = FirmaEstilo(grid.DefaultCellStyle),
            AlternatingRows = FirmaEstilo(grid.AlternatingRowsDefaultCellStyle),
            RowHeaders = FirmaEstilo(grid.RowHeadersDefaultCellStyle),
            Columnas = grid.Columns.Cast<DataGridViewColumn>()
                .Select(c => new
                {
                    c.Name,
                    c.Width,
                    c.MinimumWidth,
                    c.Visible,
                    c.DisplayIndex,
                    c.ReadOnly,
                    AutoSizeMode = c.AutoSizeMode.ToString(),
                    DefaultCellStyle = FirmaEstilo(c.DefaultCellStyle),
                })
                .ToList(),
        });

    public static string FirmaEstilo(DataGridViewCellStyle estilo)        => JsonSerializer.Serialize(new
        {
            Back = Argb(estilo.BackColor),
            Fore = Argb(estilo.ForeColor),
            SeleccionFondo = Argb(estilo.SelectionBackColor),
            SeleccionTexto = Argb(estilo.SelectionForeColor),
            Fuente = estilo.Font == null
                ? null
                : $"{estilo.Font.Name}|{estilo.Font.Size}|{estilo.Font.Style}",
            estilo.Format,
            Alineacion = estilo.Alignment.ToString(),
            Wrap = estilo.WrapMode.ToString(),
            estilo.Padding,
        });

    public static int? Argb(Color color)
        => color.IsEmpty ? null : color.ToArgb();

    private static Proyecto CrearProyecto(SOPROContext ctx)
    {
        var proyecto = new Proyecto
        {
            Nombre = "Proyecto tema calendario laboral",
            Descripcion = string.Empty,
            Ubicacion = string.Empty,
            Convocante = string.Empty,
            Contratista = string.Empty,
            ApoderadoLegal = string.Empty,
            FechaInicio = new DateTime(2026, 1, 5),
            FechaTermino = new DateTime(2026, 3, 31),
            PlazoEjecucion = 60,
            PorcentajeIndirectosCentral = 0m,
            PorcentajeIndirectosCampo = 0m,
            PorcentajeFinanciamiento = 0m,
            PorcentajeUtilidad = 0m,
            PorcentajeCargosAdicionales = 0m,
            PorcentajeIVA = 0m,
            DecimalesCantidad = 2,
            DecimalesImporte = 2,
            DecimalesPorcentaje = 4,
            FechaCreacion = new DateTime(2026, 1, 5),
            FechaModificacion = new DateTime(2026, 1, 5),
        };

        ctx.Proyectos.Add(proyecto);
        ctx.SaveChanges();
        return proyecto;
    }

    private static int CrearCalendarioConExcepciones(SOPROContext ctx, int proyectoId)
    {
        var calendario = new CalendarioLaboral
        {
            ProyectoId = proyectoId,
            Nombre = NombreCalendarioBase,
            Lunes = true,
            Martes = true,
            Miercoles = false,
            Jueves = false,
            Viernes = true,
            Sabado = false,
            Domingo = false,
            HoraInicio = new TimeSpan(8, 0, 0),
            HoraFin = new TimeSpan(17, 30, 0),
            Activo = true,
        };

        // Se insertan fuera de orden a propósito: el Load debe ordenarlas por fecha.
        calendario.Excepciones.Add(new ExcepcionCalendario
        {
            Fecha = FechaPrimeraExcepcion,
            Descripcion = NombrePrimeraExcepcion,
            Tipo = TipoExcepcionCalendario.Inhabil,
        });
        calendario.Excepciones.Add(new ExcepcionCalendario
        {
            Fecha = FechaSegundaExcepcion,
            Descripcion = NombreSegundaExcepcion,
            Tipo = TipoExcepcionCalendario.Suspension,
        });

        ctx.CalendariosLaborales.Add(calendario);
        ctx.SaveChanges();
        return calendario.Id;
    }

    public void Dispose()
    {
        try
        {
            Form.Dispose();
        }
        catch
        {
        }

        Contexto.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);

        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                if (Directory.Exists(_root))
                    Directory.Delete(_root, recursive: true);
                return;
            }
            catch (IOException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException) when (intento < 4)
            {
                Thread.Sleep(200);
            }
        }
    }
}

internal sealed record EstadoCalendario(
    string Ventana,
    string Tiempos,
    string Controles,
    string ComboDatasource,
    string Vinculacion,
    string CuerpoYZebra,
    string Base)
{
    public override string ToString()
        => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
}

/// <summary>
/// Espías de los eventos que el tema NUNCA debe disparar: carga, edición,
/// marcas, horas, vinculación/selección de la rejilla y cambios de la lista.
/// Se cuentan desde cero tras el armado del escenario.
/// </summary>
internal sealed class EspiaEventosCalendario
{
    private readonly FormCalendarioLaboral _form;
    private readonly BindingList<CalendarExceptionEditDto> _excepciones;

    public EspiaEventosCalendario(
        FormCalendarioLaboral form,
        BindingList<CalendarExceptionEditDto> excepciones)
    {
        _form = form;
        _excepciones = excepciones;

        DataGridView grid = (DataGridView)form.Controls.Find("dgvExcepciones", true).Single();
        var nombre = (TextBox)form.Controls.Find("txtNombre", true).Single();

        form.Load += (_, _) => Load++;
        nombre.TextChanged += (_, _) => Texto++;
        grid.DataSourceChanged += (_, _) => GridDataSource++;
        grid.DataBindingComplete += (_, _) => GridBindingComplete++;
        grid.SelectionChanged += (_, _) => Seleccion++;
        grid.CurrentCellChanged += (_, _) => CeldaActual++;
        grid.CellValueChanged += (_, _) => ValorCelda++;
        grid.RowsAdded += (_, _) => FilasAgregadas++;
        grid.RowsRemoved += (_, _) => FilasQuitadas++;
        _excepciones.ListChanged += (_, _) => ListaExcepciones++;

        foreach (string casilla in new[]
                 {
                     "chkLunes", "chkMartes", "chkMiercoles", "chkJueves",
                     "chkViernes", "chkSabado", "chkDomingo",
                 })
        {
            ((CheckBox)form.Controls.Find(casilla, true).Single())
                .CheckedChanged += (_, _) => Marcas++;
        }

        foreach (string hora in new[] { "dtpHoraInicio", "dtpHoraFin" })
        {
            ((DateTimePicker)form.Controls.Find(hora, true).Single())
                .ValueChanged += (_, _) => Horas++;
        }
    }

    public int Load { get; private set; }

    public int Texto { get; private set; }

    public int Marcas { get; private set; }

    public int Horas { get; private set; }

    public int GridDataSource { get; private set; }

    public int GridBindingComplete { get; private set; }

    public int Seleccion { get; private set; }

    public int CeldaActual { get; private set; }

    public int ValorCelda { get; private set; }

    public int FilasAgregadas { get; private set; }

    public int FilasQuitadas { get; private set; }

    public int ListaExcepciones { get; private set; }

    public int Total
        => Load + Texto + Marcas + Horas + GridDataSource + GridBindingComplete +
           Seleccion + CeldaActual + ValorCelda + FilasAgregadas + FilasQuitadas +
           ListaExcepciones;

    public void Reiniciar()
    {
        Load = 0;
        Texto = 0;
        Marcas = 0;
        Horas = 0;
        GridDataSource = 0;
        GridBindingComplete = 0;
        Seleccion = 0;
        CeldaActual = 0;
        ValorCelda = 0;
        FilasAgregadas = 0;
        FilasQuitadas = 0;
        ListaExcepciones = 0;
    }

    public string Detalle()
        => $"load={Load}, texto={Texto}, marcas={Marcas}, horas={Horas}, " +
           $"gridDataSource={GridDataSource}, gridBindingComplete={GridBindingComplete}, " +
           $"seleccion={Seleccion}, celdaActual={CeldaActual}, valorCelda={ValorCelda}, " +
           $"filasAgregadas={FilasAgregadas}, filasQuitadas={FilasQuitadas}, " +
           $"listaExcepciones={ListaExcepciones}";

    public bool SinEventos => Total == 0;
}
