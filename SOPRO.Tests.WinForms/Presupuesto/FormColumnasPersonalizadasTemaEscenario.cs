using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.Presupuesto;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.Data.Factories;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Services;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Escenario compartido de los tests de tema de
/// <see cref="FormColumnasPersonalizadas"/> (issue #237): proyecto SQLite
/// temporal con las 23 columnas predeterminadas, una columna visible con
/// fondo/fuente propios, una visible en blanco/negro y una oculta (fila con
/// tratamiento semántico gris), paleta activa por preset y diálogo real.
///
/// El tema se invoca por reflexión sobre la costura real del producto. Si la
/// costura no existe, el test que la necesita falla explícitamente (nunca se
/// simula). Restaura la paleta del proceso y el proyecto global de
/// <see cref="FormatoHelper"/> al liberar.
/// </summary>
internal sealed class FormColumnasPersonalizadasTemaEscenario : IDisposable
{
    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaColumnas",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
    };

    public const string InternoClave = "Clave";
    public const string InternoTipo = "Tipo";
    public const string InternoDescripcion = "Descripcion";

    public const string ClaveFondoHex = "#1E3A5F";
    public const string ClaveTextoHex = "#FFCC00";
    public const string ClaveFuente = "Consolas";
    public const float ClaveTamano = 14f;

    public const string BlancoNegroFuente = "Verdana";
    public const float BlancoNegroTamano = 11f;
    public const string BlancoNegroFondoHex = "#FFFFFF";
    public const string BlancoNegroTextoHex = "#000000";

    public const string DescripcionFuente = "Arial";
    public const float DescripcionTamano = 10f;

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;

    public FormColumnasPersonalizadasTemaEscenario(
        SoproTemaPreset preset,
        bool sembrarColumnas = true,
        bool construirDialogo = true,
        IProjectDbContextFactory? factory = null)
    {
        _root = Path.Combine(Path.GetTempPath(), $"sopro_columnas_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();

        Proyecto = CrearProyecto(Contexto, $"Proyecto tema columnas {preset}");

        if (sembrarColumnas)
            SembrarColumnas();

        if (construirDialogo)
            AbrirDialogo(factory);
    }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public string Root => _root;

    public FormColumnasPersonalizadas Dialogo { get; private set; } = null!;

    public IProjectDbContextFactory Factory { get; private set; } = null!;

    public static bool TemaDisponible => MetodoTema() != null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormColumnasPersonalizadas debe exponer AplicarTema() " +
                "(costura de tema del producto); sin ella el tema no puede validarse.");
        }
    }

    public static MethodInfo? MetodoTema()
    {
        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = typeof(FormColumnasPersonalizadas)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => string.Equals(m.Name, nombre, StringComparison.Ordinal)
                                     && m.GetParameters().Length == 0);

            if (metodo != null)
                return metodo;
        }

        return null;
    }

    public void AbrirDialogo(IProjectDbContextFactory? factory = null)
    {
        Factory = factory ?? Factory ?? new FactoryContadoraColumnas();

        Dialogo = new FormColumnasPersonalizadas(
            Factory,
            DbPath,
            Proyecto.Id,
            ColumnasPresupuestoHelper.CrearDefinicionesPredeterminadas(),
            -1,
            _ => true);

        Dialogo.MostrarMensajeParaPrueba = _ => { };
        Dialogo.Show();
        System.Windows.Forms.Application.DoEvents();
    }

    public void ReabrirDialogo()
    {
        FormColumnasPersonalizadas anterior = Dialogo;
        anterior.Close();
        anterior.Dispose();
        AbrirDialogo();
    }

    public void AplicarTema()
        => AplicarTema(Dialogo);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    /// <summary>
    /// Invoca la ruta real del tema (privada o interna) sin simularla.
    /// </summary>
    public static void AplicarTema(FormColumnasPersonalizadas dialogo)
    {
        MethodInfo metodo = MetodoTema()
            ?? throw new AssertFailedException(
                "FormColumnasPersonalizadas debe exponer AplicarTema() " +
                "(costura de tema del producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(dialogo, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public static void AplicarTemaDosVeces(FormColumnasPersonalizadas dialogo)
    {
        AplicarTema(dialogo);
        AplicarTema(dialogo);
    }

    public ProjectWorkspaceService CrearWorkspace()
        => new(Path.Combine(_root, "sopro"), Path.Combine(_root, "local"));

    public DataGridView Grid
        => Buscar<DataGridView>(Dialogo, "dgvColumnas");

    public SplitContainer Split
        => Buscar<SplitContainer>(Dialogo, "splitMain");

    public Panel PanelFormato
        => Buscar<Panel>(Dialogo, "panelFormato");

    public Label LblPreview
        => Buscar<Label>(Dialogo, "lblPreview");

    public Button BtnColorFondo
        => Buscar<Button>(Dialogo, "btnColorFondo");

    public Button BtnColorTexto
        => Buscar<Button>(Dialogo, "btnColorTexto");

    public Proyecto? ProyectoGlobalFormato => LeerProyectoGlobalFormato();

    public static DataGridViewRow FilaPorInterno(DataGridView grid, string nombreInterno)
        => grid.Rows.Cast<DataGridViewRow>()
            .Single(r => r.Tag is BudgetColumnSnapshot c
                         && string.Equals(c.NombreInterno, nombreInterno, StringComparison.OrdinalIgnoreCase));

    public static BudgetColumnSnapshot SnapshotDeFila(DataGridViewRow fila)
        => fila.Tag as BudgetColumnSnapshot
           ?? throw new InvalidOperationException("La fila no tiene snapshot de columna.");

    public static void SeleccionarFila(DataGridView grid, string nombreInterno)
    {
        DataGridViewRow fila = FilaPorInterno(grid, nombreInterno);
        grid.ClearSelection();
        fila.Selected = true;
        System.Windows.Forms.Application.DoEvents();
    }

    public static T Buscar<T>(Form form, string nombre) where T : Control
    {
        Control? control = form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
            ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

        return control as T
            ?? throw new AssertFailedException(
                $"El control '{nombre}' es {control.GetType().FullName}, no {typeof(T).FullName}.");
    }

    public static ToolStripStatusLabel BuscarStatusLabel(Form form, string nombre)
    {
        var status = Buscar<StatusStrip>(form, "statusStrip");
        return status.Items.OfType<ToolStripStatusLabel>()
                   .FirstOrDefault(item => string.Equals(item.Name, nombre, StringComparison.Ordinal))
               ?? throw new AssertFailedException($"No se encontró el ítem de estado '{nombre}'.");
    }

    public static void InvocarHandler(Form dialogo, string nombreMetodo)
    {
        MethodInfo metodo = dialogo.GetType().GetMethod(
                nombreMetodo,
                BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"No se encontró {nombreMetodo}.");

        metodo.Invoke(dialogo, new object?[] { dialogo, EventArgs.Empty });
    }

    public static T ObtenerCampo<T>(Form form, string nombre) where T : class
    {
        FieldInfo campo = form.GetType().GetField(
                nombre,
                BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"No se encontró {nombre}.");

        return (T)(campo.GetValue(form)
            ?? throw new InvalidOperationException($"{nombre} no inicializado."));
    }

    /// <summary>
    /// Snapshot lógico de la base: columnas, proyecto y conteos de las tablas
    /// que participan del presupuesto. Se lee con un contexto NUEVO.
    /// </summary>
    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var columnas = lectura.ColumnasPersonalizadas.AsNoTracking()
            .Where(c => c.ProyectoId == Proyecto.Id)
            .OrderBy(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.ProyectoId,
                c.Nombre,
                c.NombreInterno,
                c.TipoColumna,
                c.TipoDato,
                c.Formula,
                c.Visible,
                c.Imprimible,
                c.AnchoColumna,
                c.Orden,
                c.Totalizar,
                c.CondicionTotalizacion,
                c.FormatoNumerico,
                c.FormatoFecha,
                c.Alineacion,
                c.NombreFuente,
                c.TamanoFuente,
                c.ColorFuente,
                c.ColorFondo,
                c.Negrita,
                c.Cursiva,
                c.WrapTexto,
                c.AlineacionVertical,
                c.FechaCreacion,
                c.FechaModificacion,
            })
            .ToList();

        var proyecto = lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => new
            {
                p.Id,
                p.Nombre,
                p.Descripcion,
                p.Ubicacion,
                p.Convocante,
                p.Contratista,
                p.ApoderadoLegal,
                p.FechaInicio,
                p.FechaTermino,
                p.PlazoEjecucion,
                p.PorcentajeIndirectosCentral,
                p.PorcentajeIndirectosCampo,
                p.PorcentajeFinanciamiento,
                p.PorcentajeUtilidad,
                p.PorcentajeCargosAdicionales,
                p.PorcentajeIVA,
                p.DecimalesCantidad,
                p.DecimalesImporte,
                p.DecimalesPorcentaje,
                p.FechaCreacion,
                p.FechaModificacion,
            })
            .Single();

        var conteos = new
        {
            Proyectos = lectura.Proyectos.Count(),
            Conceptos = lectura.ConceptosPresupuesto.Count(),
            Columnas = lectura.ColumnasPersonalizadas.Count(),
            FormatosCelda = lectura.FormatosCeldaReporte.Count(),
            EstilosFila = lectura.ConfiguracionesEstiloFilaReporte.Count(),
            Titulos = lectura.ConfiguracionesTituloReporte.Count(),
            Indirectos = lectura.ConfiguracionesIndirectos.Count(),
        };

        return JsonSerializer.Serialize(new
        {
            Proyecto = proyecto,
            Columnas = columnas,
            Conteos = conteos,
        });
    }

    /// <summary>
    /// Snapshot de los snapshots que el diálogo mantiene en los Tags del grid
    /// (modelo de vista): Ids, orden, formato y visibilidad.
    /// </summary>
    public string CapturarModeloColumnas()
        => CapturarModeloColumnas(Dialogo);

    public static string CapturarModeloColumnas(FormColumnasPersonalizadas dialogo)
    {
        DataGridView grid = Buscar<DataGridView>(dialogo, "dgvColumnas");

        var filas = grid.Rows.Cast<DataGridViewRow>()
            .Select(r => SnapshotDeFila(r))
            .Select(c => new
            {
                c.Id,
                c.ProyectoId,
                c.Nombre,
                c.NombreInterno,
                c.TipoColumna,
                c.TipoDato,
                c.Formula,
                c.Visible,
                c.Imprimible,
                c.AnchoColumna,
                c.Orden,
                c.Totalizar,
                c.CondicionTotalizacion,
                c.FormatoNumerico,
                c.FormatoFecha,
                c.Alineacion,
                c.NombreFuente,
                c.TamanoFuente,
                c.ColorFuente,
                c.ColorFondo,
                c.Negrita,
                c.Cursiva,
                c.WrapTexto,
                c.AlineacionVertical,
                c.FechaModificacion,
            })
            .ToList();

        return JsonSerializer.Serialize(filas);
    }

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría, splitter, selección,
    /// columnas/orden del grid, filas y estilos semánticos, formato mostrado,
    /// controles habilitados y banderas del diálogo.
    /// </summary>
    public string CapturarEstadoEstructural()
    {
        FormColumnasPersonalizadas form = Dialogo;
        var lineas = new List<string>
        {
            $"form|client={BoundsTexto(new Rectangle(Point.Empty, form.ClientSize))}" +
            $"|min={SizeTexto(form.MinimumSize)}|max={SizeTexto(form.MaximumSize)}" +
            $"|state={form.WindowState}|border={form.FormBorderStyle}|text={Texto(form.Text)}" +
            $"|start={form.StartPosition}|padding={form.Padding}",
            $"flags|cambios={form.CambiosRealizados}|recarga={form.RequiereRecargaAlCerrar}" +
            $"|bloqueoParent={form.RequiereBloqueoParent}|mutaciones={form.MutacionesBloqueadas}",
            $"global|proyecto={ProyectoGlobalFormato?.Id.ToString(CultureInfo.InvariantCulture) ?? "<null>"}",
        };

        SplitContainer split = Split;
        lineas.Add(
            $"split|dist={split.SplitterDistance}|fixed={split.FixedPanel}" +
            $"|isFixed={split.IsSplitterFixed}|orientation={split.Orientation}" +
            $"|panel1={BoundsTexto(split.Panel1.Bounds)}|panel2={BoundsTexto(split.Panel2.Bounds)}" +
            $"|collapsed1={split.Panel1Collapsed}|collapsed2={split.Panel2Collapsed}" +
            $"|min1={split.Panel1MinSize}|min2={split.Panel2MinSize}|width={split.SplitterWidth}");

        CapturarControles(form, "root", lineas);
        CapturarGrid(lineas);
        CapturarFormatoSeleccion(lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Contrato visual completo (colores, fuentes, estados y valores de
    /// presentación) para probar idempotencia. Incluye las filas semánticas y
    /// los swatches/vista previa literales.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Dialogo, "form", valores);
        CapturarVisuales(Dialogo, "root", valores);
        CapturarVisualGrid(valores);
        CapturarVisualFormatoSeleccion(valores);
        return string.Join("\n", valores.Select(p => $"{p.Key}={p.Value}"));
    }

    private void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            CapturarVisual(hijo, rutaHija, valores);

            if (hijo is not DataGridView)
                CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarVisual(
        Control control,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[$"{clave}.back"] = Argb(control.BackColor);
        valores[$"{clave}.fore"] = Argb(control.ForeColor);
        valores[$"{clave}.font"] = FirmaFuente(control.Font) ?? string.Empty;
        valores[$"{clave}.visible"] = control.Visible.ToString();
        valores[$"{clave}.enabled"] = control.Enabled.ToString();
        valores[$"{clave}.text"] = Texto(control.Text);
        valores[$"{clave}.flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{Argb(boton.FlatAppearance.BorderColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseDownBackColor)}|" +
              $"{boton.UseVisualStyleBackColor}"
            : string.Empty;
    }

    private void CapturarVisualGrid(IDictionary<string, string> valores)
    {
        DataGridView grid = Grid;
        valores["grid.background"] = Argb(grid.BackgroundColor);
        valores["grid.line"] = Argb(grid.GridColor);
        valores["grid.headersVisuales"] = grid.EnableHeadersVisualStyles.ToString();
        valores["grid.rowHeadersVisible"] = grid.RowHeadersVisible.ToString();
        valores["grid.rowHeadersWidth"] = grid.RowHeadersWidth.ToString(CultureInfo.InvariantCulture);
        valores["grid.columnHeaders"] = FirmaEstilo(grid.ColumnHeadersDefaultCellStyle);
        valores["grid.rowHeaders"] = FirmaEstilo(grid.RowHeadersDefaultCellStyle);
        valores["grid.body"] = FirmaEstilo(grid.DefaultCellStyle);
        valores["grid.zebra"] = FirmaEstilo(grid.AlternatingRowsDefaultCellStyle);

        foreach (DataGridViewRow fila in grid.Rows)
        {
            BudgetColumnSnapshot c = SnapshotDeFila(fila);
            valores[$"grid.row.{c.NombreInterno}.back"] = Argb(fila.DefaultCellStyle.BackColor);
            valores[$"grid.row.{c.NombreInterno}.fore"] = Argb(fila.DefaultCellStyle.ForeColor);
            valores[$"grid.row.{c.NombreInterno}.font"] = FirmaFuente(fila.DefaultCellStyle.Font) ?? string.Empty;
        }
    }

    private void CapturarVisualFormatoSeleccion(IDictionary<string, string> valores)
    {
        Label preview = LblPreview;
        Button fondo = BtnColorFondo;
        Button texto = BtnColorTexto;

        valores["preview.back"] = Argb(preview.BackColor);
        valores["preview.fore"] = Argb(preview.ForeColor);
        valores["preview.font"] = FirmaFuente(preview.Font) ?? string.Empty;
        valores["preview.text"] = Texto(preview.Text);
        valores["swatch.fondo"] = Argb(fondo.BackColor);
        valores["swatch.texto"] = Argb(texto.BackColor);
        valores["swatch.texto.fore"] = Argb(texto.ForeColor);
    }

    private void CapturarControles(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            lineas.Add(
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}" +
                $"|bounds={BoundsTexto(hijo.Bounds)}|tab={hijo.TabIndex}" +
                $"|dock={hijo.Dock}|visible={hijo.Visible}|enabled={hijo.Enabled}" +
                $"|text={Texto(hijo.Text)}|font={FirmaFuente(hijo.Font)}" +
                $"|value={ValorControl(hijo)}");

            if (hijo is not DataGridView)
                CapturarControles(hijo, rutaHija, lineas);
        }
    }

    private static string ValorControl(Control control)
        => control switch
        {
            CheckBox casilla => casilla.Checked.ToString(),
            RadioButton radio => radio.Checked.ToString(),
            NumericUpDown numerico => numerico.Value.ToString(CultureInfo.InvariantCulture),
            ComboBox combo => $"{combo.SelectedIndex}:{combo.SelectedItem}:{combo.Items.Count}",
            Button boton => boton.DialogResult.ToString(),
            _ => string.Empty,
        };

    private void CapturarGrid(ICollection<string> lineas)
    {
        DataGridView grid = Grid;

        lineas.Add(
            $"grid|background={Argb(grid.BackgroundColor)}|line={Argb(grid.GridColor)}" +
            $"|headersVisuales={grid.EnableHeadersVisualStyles}|rowHeaders={grid.RowHeadersVisible}" +
            $"|rowHeadersWidth={grid.RowHeadersWidth}|selection={grid.SelectionMode}" +
            $"|multi={grid.MultiSelect}|readonly={grid.ReadOnly}|enabled={grid.Enabled}" +
            $"|autosizeRows={grid.AutoSizeRowsMode}|allowAdd={grid.AllowUserToAddRows}" +
            $"|allowDelete={grid.AllowUserToDeleteRows}");

        lineas.Add($"grid.columnHeaders|{FirmaEstilo(grid.ColumnHeadersDefaultCellStyle)}");
        lineas.Add($"grid.rowHeaders|{FirmaEstilo(grid.RowHeadersDefaultCellStyle)}");
        lineas.Add($"grid.body|{FirmaEstilo(grid.DefaultCellStyle)}");
        lineas.Add($"grid.zebra|{FirmaEstilo(grid.AlternatingRowsDefaultCellStyle)}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>()
                     .OrderBy(c => c.DisplayIndex))
        {
            lineas.Add(
                $"grid.col|{columna.Name}|index={columna.Index}|display={columna.DisplayIndex}" +
                $"|width={columna.Width}|visible={columna.Visible}|readonly={columna.ReadOnly}" +
                $"|frozen={columna.Frozen}|header={Texto(columna.HeaderText)}" +
                $"|sort={columna.SortMode}|autosize={columna.AutoSizeMode}" +
                $"|type={columna.GetType().FullName}");
        }

        foreach (DataGridViewRow fila in grid.Rows)
        {
            BudgetColumnSnapshot c = SnapshotDeFila(fila);
            lineas.Add(
                $"grid.row|{fila.Index}|intern={c.NombreInterno}|id={c.Id}|selected={fila.Selected}" +
                $"|visible={fila.Visible}|height={fila.Height}" +
                $"|back={Argb(fila.DefaultCellStyle.BackColor)}" +
                $"|fore={Argb(fila.DefaultCellStyle.ForeColor)}" +
                $"|font={FirmaFuente(fila.DefaultCellStyle.Font)}" +
                $"|cells={string.Join(";", fila.Cells.Cast<DataGridViewCell>().Select(celda => Texto(celda.Value?.ToString())))}");
        }

        lineas.Add($"grid.selection|rows={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index))}");
        lineas.Add(
            $"grid.current|row={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|col={grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|column={grid.CurrentCell?.OwningColumn?.Name ?? "<null>"}");
    }

    private void CapturarFormatoSeleccion(ICollection<string> lineas)
    {
        Label preview = LblPreview;
        Button fondo = BtnColorFondo;
        Button texto = BtnColorTexto;
        var comboFuente = Buscar<ComboBox>(Dialogo, "cboFuente");
        var tamano = Buscar<NumericUpDown>(Dialogo, "nudTamaño");
        var negrita = Buscar<CheckBox>(Dialogo, "chkNegrita");
        var cursiva = Buscar<CheckBox>(Dialogo, "chkCursiva");
        var alineacion = Buscar<ComboBox>(Dialogo, "cboAlineacion");
        var seleccionada = Buscar<Label>(Dialogo, "lblColumnaSeleccionada");
        var status = FormColumnasPersonalizadasTemaEscenario.BuscarStatusLabel(Dialogo, "lblStatus");

        lineas.Add(
            $"preview|text={Texto(preview.Text)}|font={FirmaFuente(preview.Font)}" +
            $"|back={Argb(preview.BackColor)}|fore={Argb(preview.ForeColor)}");
        lineas.Add(
            $"swatch|fondo={Argb(fondo.BackColor)}|texto={Argb(texto.BackColor)}" +
            $"|textoFore={Argb(texto.ForeColor)}");
        lineas.Add(
            $"formato|fuente={comboFuente.SelectedItem}|tam={tamano.Value.ToString(CultureInfo.InvariantCulture)}" +
            $"|negrita={negrita.Checked}|cursiva={cursiva.Checked}|alineacion={alineacion.SelectedIndex}" +
            $"|columna={Texto(seleccionada.Text)}|status={Texto(status.Text)}");
    }

    private void SembrarColumnas()
    {
        var resultado = BudgetColumnConfigurationService.EnsureColumns(
            new ProjectDbContextFactory(),
            DbPath,
            Proyecto.Id,
            ColumnasPresupuestoHelper.CrearDefinicionesPredeterminadas());

        if (!resultado.IsCommitted)
        {
            throw new InvalidOperationException(
                $"No se pudieron sembrar las columnas: {resultado.Message ?? resultado.Status.ToString()}.");
        }

        using var edicion = new SOPROContext(DbPath);

        ColumnaPersonalizada clave = edicion.ColumnasPersonalizadas
            .Single(c => c.ProyectoId == Proyecto.Id && c.NombreInterno == InternoClave);
        clave.Visible = true;
        clave.NombreFuente = ClaveFuente;
        clave.TamanoFuente = (int)ClaveTamano;
        clave.Negrita = true;
        clave.Cursiva = true;
        clave.ColorFondo = ClaveFondoHex;
        clave.ColorFuente = ClaveTextoHex;
        clave.Alineacion = AlineacionColumna.Centro;
        clave.WrapTexto = true;
        clave.AlineacionVertical = 2;

        ColumnaPersonalizada tipo = edicion.ColumnasPersonalizadas
            .Single(c => c.ProyectoId == Proyecto.Id && c.NombreInterno == InternoTipo);
        tipo.Visible = false;
        tipo.NombreFuente = BlancoNegroFuente;
        tipo.TamanoFuente = (int)BlancoNegroTamano;
        tipo.Negrita = false;
        tipo.Cursiva = false;
        tipo.ColorFondo = BlancoNegroFondoHex;
        tipo.ColorFuente = BlancoNegroTextoHex;
        tipo.Alineacion = AlineacionColumna.Izquierda;
        tipo.WrapTexto = false;
        tipo.AlineacionVertical = 1;

        ColumnaPersonalizada descripcion = edicion.ColumnasPersonalizadas
            .Single(c => c.ProyectoId == Proyecto.Id && c.NombreInterno == InternoDescripcion);
        descripcion.Visible = true;
        descripcion.NombreFuente = DescripcionFuente;
        descripcion.TamanoFuente = (int)DescripcionTamano;
        descripcion.Negrita = false;
        descripcion.Cursiva = false;
        descripcion.ColorFondo = BlancoNegroFondoHex;
        descripcion.ColorFuente = BlancoNegroTextoHex;
        descripcion.Alineacion = AlineacionColumna.Izquierda;
        descripcion.WrapTexto = false;
        descripcion.AlineacionVertical = 1;

        edicion.SaveChanges();
        Contexto.ChangeTracker.Clear();
    }

    public static string FirmaEstilo(DataGridViewCellStyle estilo)
        => $"{Argb(estilo.BackColor)}|{Argb(estilo.ForeColor)}" +
           $"|{Argb(estilo.SelectionBackColor)}|{Argb(estilo.SelectionForeColor)}" +
           $"|{FirmaFuente(estilo.Font)}|{estilo.Alignment}|{estilo.WrapMode}|{estilo.Format}";

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static Color FondoEfectivo(Control control)
    {
        Control? actual = control;
        while (actual != null)
        {
            Color fondo = actual.BackColor;
            if (!fondo.IsEmpty && fondo != Color.Transparent)
                return fondo;

            actual = actual.Parent;
        }

        return SystemColors.Control;
    }

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    public static double Contraste(Color a, Color b)
    {
        double la = Luminancia(a);
        double lb = Luminancia(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }

    public void Dispose()
    {
        try
        {
            Dialogo?.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            Contexto.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        SoproTheme.InitializePalette(_presetPrevio);
        RestaurarProyectoGlobalFormato(_proyectoGlobalPrevio);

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

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static Proyecto CrearProyecto(SOPROContext contexto, string nombre)
    {
        var proyecto = new Proyecto
        {
            Nombre = nombre,
            Descripcion = string.Empty,
            Ubicacion = string.Empty,
            Convocante = string.Empty,
            Contratista = string.Empty,
            ApoderadoLegal = string.Empty,
            FechaInicio = new DateTime(2026, 1, 1),
            FechaTermino = new DateTime(2026, 1, 31),
            PlazoEjecucion = 31,
            PorcentajeIndirectosCentral = 0m,
            PorcentajeIndirectosCampo = 0m,
            PorcentajeFinanciamiento = 0m,
            PorcentajeUtilidad = 0m,
            PorcentajeCargosAdicionales = 0m,
            PorcentajeIVA = 0m,
            DecimalesCantidad = 2,
            DecimalesImporte = 2,
            DecimalesPorcentaje = 4,
            FechaCreacion = new DateTime(2026, 1, 1),
            FechaModificacion = new DateTime(2026, 1, 1),
        };

        contexto.Proyectos.Add(proyecto);
        contexto.SaveChanges();
        return proyecto;
    }

    private static Proyecto? LeerProyectoGlobalFormato()
        => (Proyecto?)CampoProyectoGlobal().GetValue(null);

    private static void RestaurarProyectoGlobalFormato(Proyecto? proyecto)
        => CampoProyectoGlobal().SetValue(null, proyecto);

    private static FieldInfo CampoProyectoGlobal()
        => typeof(FormatoHelper).GetField(
                CampoProyectoGlobalFormato,
                BindingFlags.Static | BindingFlags.NonPublic)
           ?? throw new InvalidOperationException(
               $"No se encontró el campo FormatoHelper.{CampoProyectoGlobalFormato}.");
}

/// <summary>Fábrica contadora por instancia (nunca estática).</summary>
internal sealed class FactoryContadoraColumnas : IProjectDbContextFactory
{
    public int IntentosDeCreacion { get; private set; }

    public SOPROContext Create(string databasePath)
    {
        IntentosDeCreacion++;
        return new SOPROContext(databasePath);
    }

    public Task<SOPROContext> CreateAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Create(databasePath));
}
