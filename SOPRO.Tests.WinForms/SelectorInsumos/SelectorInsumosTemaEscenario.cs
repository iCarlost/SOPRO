using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.SelectorInsumos;

/// <summary>
/// Escenario compartido de los tests de tema del selector de insumos
/// (issue #241): proyecto SQLite temporal, workspace aislado (carpetas sopro y
/// local temporales), fuente externa real para el modo catálogo y paleta activa
/// por preset.
///
/// El constructor del formulario carga de forma síncrona y REGISTRA el proyecto
/// en el índice JSON del workspace; por eso la línea base del workspace se toma
/// SIEMPRE después de construir el formulario (y de cargar la fuente externa,
/// que también indexa). El tema no debe escribir ni la base ni el workspace.
///
/// El tema se invoca por reflexión sobre la costura real del producto
/// (<c>AplicarTema</c> y alias). Si la costura no existe, el test que la necesita
/// falla explícitamente: nunca se simula ni se marca Inconclusive.
/// </summary>
internal sealed class SelectorInsumosTemaEscenario : IDisposable
{
    public const string PendienteDescripcion = "pendiente-aislado-sin-guardar";

    public const string MaterialClave1 = "MAT-01";
    public const string MaterialClave2 = "MAT-02";
    public const string MaterialClave3 = "MAT-03";
    public const decimal MaterialPrecio1 = 10.50m;
    public const decimal MaterialPrecio2 = 12m;
    public const decimal MaterialPrecio3 = 7.25m;

    public const string ExternalClave1 = "EXT-01";
    public const string ExternalClave2 = "EXT-02";
    public const string ExternalClave3 = "EXT-03";

    public const string ExternalProjectName = "Proyecto externo";

    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaSelector",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
    };

    private static readonly string[] ControlesConGeometria =
    {
        "panelTop", "lblTitulo", "lblBuscar", "txtBuscar", "lblProyecto",
        "cboProyecto", "panelFiltroMO", "btnNuevoInsumo", "dgvInsumos",
        "panelBottom", "btnAceptar", "btnCancelar", "lblUnidad", "nudCantidad",
        "lblCantidadLabel", "statusStrip",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;
    private int _saves;

    public SelectorInsumosTemaEscenario(
        SoproTemaPreset preset,
        TipoComponenteMatriz tipoComponente,
        bool modoCatalogo,
        bool registrarProyectoExterno = false)
    {
        TipoComponente = tipoComponente;
        ModoCatalogo = modoCatalogo;

        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_selector_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = CrearContexto(DbPath);
        Proyecto = CrearProyecto(Contexto, "Proyecto selector tema");
        SembrarInsumosLocales(Contexto, Proyecto.Id);
        Contexto.ChangeTracker.Clear();

        ExternalDbPath = Path.Combine(_root, "proyecto-externo.soproproj");
        CrearFuenteExterna(ExternalDbPath);

        Workspace = new ProjectWorkspaceService(
            Path.Combine(_root, "sopro"),
            Path.Combine(_root, "local"));

        if (registrarProyectoExterno)
        {
            var index = new ProjectIndexService(Workspace);
            index.RegisterProjectOpened(ExternalDbPath, ExternalProjectName);

            // Lectura de humo antes de construir el formulario: si la fuente no
            // se puede abrir, falla aquí (sin llegar al MessageBox del formulario).
            _ = new ExternalInsumoImportService()
                .LoadExternalInsumos(ExternalDbPath, tipoComponente, filtro: null);
        }

        Form = new FormSeleccionarInsumo(
            Contexto, Proyecto.Id, tipoComponente, modoCatalogo, Workspace);
        Form.ShowInTaskbar = false;
        Form.StartPosition = FormStartPosition.Manual;
        Form.Location = new Point(-32000, -32000);
        Form.Opacity = 0;
        Form.Show();
        System.Windows.Forms.Application.DoEvents();

        Contexto.SavedChanges += (_, __) => _saves++;
        ResetSaves();
    }

    public TipoComponenteMatriz TipoComponente { get; }

    public bool ModoCatalogo { get; }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public string ExternalDbPath { get; }

    public string Root => _root;

    public ProjectWorkspaceService Workspace { get; }

    public FormSeleccionarInsumo Form { get; }

    public int Saves => _saves;

    public void ResetSaves() => _saves = 0;

    public DataGridView Grid => Campo<DataGridView>("dgvInsumos");

    public ComboBox Combo => Campo<ComboBox>("cboProyecto");

    public TextBox Buscar => Campo<TextBox>("txtBuscar");

    public ToolStripStatusLabel Estado => Campo<ToolStripStatusLabel>("lblStatus");

    // ═════════════════════════ Costura real del tema ═════════════════════════

    public static bool TemaDisponible => BuscarMetodoTema() is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormSeleccionarInsumo debe exponer AplicarTema() (costura de tema " +
                "del producto); sin ella el tema no puede validarse.");
        }
    }

    public void AplicarTema()
    {
        MethodInfo metodo = BuscarMetodoTema()
            ?? throw new AssertFailedException(
                "FormSeleccionarInsumo debe exponer AplicarTema() (costura de tema " +
                "del producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static MethodInfo? BuscarMetodoTema()
    {
        MethodInfo[] metodos = typeof(FormSeleccionarInsumo)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(m => m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
            .ToArray();

        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(
                m => string.Equals(m.Name, nombre, StringComparison.Ordinal));
            if (metodo is not null)
                return metodo;
        }

        // Fallback conservador: sólo si existe UN único método "Temar..." de
        // instancia. Los parciales suelen exponer varios (TemarHeader, etc.).
        MethodInfo[] temar = metodos
            .Where(m => m.Name.StartsWith("Temar", StringComparison.Ordinal))
            .ToArray();
        return temar.Length == 1 ? temar[0] : null;
    }

    // ═════════════════════════ Reflejo de campos/métodos ═════════════════════════

    public T Campo<T>(string nombre) where T : class
        => Form.GetType()
               .GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)
               ?.GetValue(Form) as T
           ?? throw new AssertFailedException($"No se encontró el campo '{nombre}'.");

    public object? CampoObjeto(string nombre)
        => Form.GetType()
            .GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(Form);

    public object? Invocar(string nombre, params object?[] argumentos)
    {
        MethodInfo[] metodos = Form.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(m => string.Equals(m.Name, nombre, StringComparison.Ordinal)
                        && m.GetParameters().Length == argumentos.Length)
            .ToArray();

        Assert.AreEqual(1, metodos.Length,
            $"Se esperaba un único método '{nombre}' con {argumentos.Length} parámetro(s).");

        try
        {
            return metodos[0].Invoke(Form, argumentos);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    public T Invocar<T>(string nombre, params object?[] argumentos)
        => Invocar(nombre, argumentos) is T valor
            ? valor
            : throw new AssertFailedException(
                $"El método '{nombre}' no devolvió {typeof(T).Name}.");

    public void RecargarInsumosActuales()
    {
        Invocar("CargarInsumosActuales");
        System.Windows.Forms.Application.DoEvents();
    }

    public void CargarExternos()
    {
        Invocar("CargarInsumosExternos", ExternalDbPath);
        System.Windows.Forms.Application.DoEvents();
    }

    public string? LeerScope() => CampoObjeto("_searchScopeTag") as string;

    public bool LeerMostrandoResultados()
        => CampoObjeto("_showingSearchResults") is true;

    public string? LeerExternalProjectPath()
        => CampoObjeto("_externalProjectPath") as string;

    public object? LeerTimerBusqueda() => CampoObjeto("_searchDebounceTimer");

    public int CantidadAcumulada
        => CampoObjeto("_selectedItems") is IDictionary items ? items.Count : 0;

    // ═════════════════════════ Selección y filas ═════════════════════════

    public static string ClaveDeTag(object? tag)
        => tag switch
        {
            SOPRO.Application.DTOs.Insumos.SelectableInsumoDto dto => dto.Clave,
            SOPRO.Application.Models.ExternalProjects.ExternalProjectInsumoOption ext => ext.Clave,
            _ => string.Empty,
        };

    public DataGridViewRow FilaPorClave(string clave)
        => Grid.Rows.Cast<DataGridViewRow>()
            .Single(r => string.Equals(ClaveDeTag(r.Tag), clave, StringComparison.Ordinal));

    public void LimpiarSeleccion()
    {
        Grid.ClearSelection();
        System.Windows.Forms.Application.DoEvents();
    }

    public void SeleccionarFilas(params int[] indices)
    {
        Grid.ClearSelection();
        foreach (int indice in indices)
            Grid.Rows[indice].Selected = true;
        System.Windows.Forms.Application.DoEvents();
    }

    public IReadOnlyList<string> TextosCombo()
        => Combo.Items.Cast<object>()
            .Select(item => item?.ToString() ?? string.Empty)
            .ToList();

    public static void AssertEstiloFila(
        DataGridViewRow fila, bool acumulada, string contexto)
    {
        Color fondoEsperado = acumulada ? SystemColors.Highlight : Color.White;
        Assert.AreEqual(
            fondoEsperado.ToArgb(),
            fila.DefaultCellStyle.BackColor.ToArgb(),
            $"{contexto}: fondo de la fila {(acumulada ? "acumulada" : "no acumulada")}.");
        Assert.AreEqual(
            SystemColors.Highlight.ToArgb(),
            fila.DefaultCellStyle.SelectionBackColor.ToArgb(),
            $"{contexto}: la selección de fila debe conservar SystemColors.Highlight.");
        Assert.AreEqual(
            Color.White.ToArgb(),
            fila.DefaultCellStyle.SelectionForeColor.ToArgb(),
            $"{contexto}: el texto seleccionado de fila debe conservar blanco.");
    }

    // ═════════════════════════ Base de datos y workspace ═════════════════════════

    public EntityState EstadoPendiente
        => Contexto.ChangeTracker.Entries<Proyecto>()
               .SingleOrDefault(e => e.Entity.Id == Proyecto.Id)?.State
           ?? EntityState.Detached;

    public void PrepararPendienteAislado()
    {
        Contexto.ChangeTracker.Clear();
        Proyecto proyecto = Contexto.Proyectos.Single(p => p.Id == Proyecto.Id);
        proyecto.Descripcion = PendienteDescripcion;
        Contexto.ChangeTracker.DetectChanges();
    }

    public string LeerDescripcionDb()
    {
        using var lectura = new SOPROContext(DbPath);
        return lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => p.Descripcion)
            .Single();
    }

    /// <summary>
    /// Hash de TODO archivo contenido en las dos carpetas del workspace. La
    /// línea base se toma después del constructor/carga externa; el tema no
    /// debe escribir ni un byte del workspace.
    /// </summary>
    public string HashWorkspace()
    {
        var lineas = new List<string>();

        foreach (string raiz in new[] { Workspace.SoproFolder, Workspace.LocalDataFolder })
        {
            if (!Directory.Exists(raiz))
            {
                lineas.Add($"{Path.GetFileName(raiz)}|<ausente>");
                continue;
            }

            foreach (string archivo in Directory
                         .EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
                         .OrderBy(ruta => ruta, StringComparer.OrdinalIgnoreCase))
            {
                string relativa = Path.GetRelativePath(raiz, archivo).Replace('\\', '/');
                lineas.Add($"{Path.GetFileName(raiz)}/{relativa}|{HashArchivo(archivo)}");
            }
        }

        return string.Join("\n", lineas);
    }

    public static string HashArchivo(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    // ═════════════════════════ Contrato visual / geometría ═════════════════════════

    public string CapturarContratoVisual()
    {
        var lineas = new List<string>
        {
            $"form|back={Argb(Form.BackColor)}|fore={Argb(Form.ForeColor)}" +
            $"|font={FirmaFuente(Form.Font)}|text={Texto(Form.Text)}" +
            $"|size={SizeTexto(Form.ClientSize)}|min={SizeTexto(Form.MinimumSize)}" +
            $"|state={Form.WindowState}|border={Form.FormBorderStyle}" +
            $"|start={Form.StartPosition}|padding={Form.Padding}",
        };

        CapturarVisuales(Form, "root", lineas);
        CapturarGridVisual(lineas);
        CapturarStatusVisual(lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    public string CapturarGeometria()
    {
        var lineas = new List<string>
        {
            $"form|client={SizeTexto(Form.ClientSize)}|size={SizeTexto(Form.Size)}" +
            $"|min={SizeTexto(Form.MinimumSize)}|start={Form.StartPosition}" +
            $"|border={Form.FormBorderStyle}|padding={Form.Padding}" +
            $"|state={Form.WindowState}|autoscale={Form.AutoScaleMode}" +
            $"|autosize={SizeFTexto(Form.AutoScaleDimensions)}",
        };

        foreach (string nombre in ControlesConGeometria)
        {
            Control control = Campo<Control>(nombre);
            lineas.Add(
                $"ctrl|{nombre}|bounds={BoundsTexto(control.Bounds)}" +
                $"|client={SizeTexto(control.ClientSize)}|margin={control.Margin}" +
                $"|padding={control.Padding}|dock={control.Dock}|anchor={control.Anchor}" +
                $"|tab={control.TabIndex}|visible={control.Visible}|enabled={control.Enabled}");
        }

        DataGridView grid = Grid;
        lineas.Add(
            $"grid|rowTemplate={grid.RowTemplate.Height}|headersHeight={grid.ColumnHeadersHeight}" +
            $"|headersHeightMode={grid.ColumnHeadersHeightSizeMode}" +
            $"|rowHeaders={grid.RowHeadersVisible}|rowHeadersWidth={grid.RowHeadersWidth}" +
            $"|columns={grid.Columns.Count}|rows={grid.Rows.Count}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>()
                     .OrderBy(c => c.DisplayIndex))
        {
            lineas.Add(
                $"grid.col|{columna.Name}|index={columna.Index}|display={columna.DisplayIndex}" +
                $"|width={columna.Width}|fill={columna.FillWeight.ToString(CultureInfo.InvariantCulture)}" +
                $"|visible={columna.Visible}|readonly={columna.ReadOnly}|frozen={columna.Frozen}" +
                $"|autosize={columna.AutoSizeMode}|sort={columna.SortMode}" +
                $"|header={Texto(columna.HeaderText)}");
        }

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Cuenta los manejadores del evento <see cref="Control.Paint"/> de un
    /// control. Reaplicar el tema no debe acumular pintados (idempotencia).
    /// </summary>
    public int ContarHandlersPaint(string nombreControl)
    {
        Control control = Campo<Control>(nombreControl);
        var events = typeof(Component)
            .GetField("Events", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(control) as EventHandlerList;
        if (events is null)
            return 0;

        object? clave = typeof(Control)
            .GetField("EventPaint", BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null);
        if (clave is null)
            return 0;

        return events[clave] is Delegate manejadores
            ? manejadores.GetInvocationList().Length
            : 0;
    }

    private void CapturarVisuales(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            CapturarVisual(hijo, rutaHija, lineas);

            if (hijo is not DataGridView)
                CapturarVisuales(hijo, rutaHija, lineas);
        }
    }

    private static void CapturarVisual(Control control, string clave, ICollection<string> lineas)
    {
        lineas.Add(
            $"ctrl|{clave}|type={control.GetType().FullName}" +
            $"|back={Argb(control.BackColor)}|fore={Argb(control.ForeColor)}" +
            $"|font={FirmaFuente(control.Font)}|text={Texto(control.Text)}" +
            $"|visible={control.Visible}|enabled={control.Enabled}" +
            $"|tab={control.TabIndex}|dock={control.Dock}|bounds={BoundsTexto(control.Bounds)}" +
            $"|extra={ExtraControl(control)}");
    }

    private static string ExtraControl(Control control)
        => control switch
        {
            Button boton =>
                $"flat={boton.FlatStyle}|border={boton.FlatAppearance.BorderSize}" +
                $"|borderColor={Argb(boton.FlatAppearance.BorderColor)}" +
                $"|mouseOver={Argb(boton.FlatAppearance.MouseOverBackColor)}" +
                $"|mouseDown={Argb(boton.FlatAppearance.MouseDownBackColor)}" +
                $"|useVisual={boton.UseVisualStyleBackColor}",
            CheckBox casilla =>
                $"checked={casilla.Checked}|useVisual={casilla.UseVisualStyleBackColor}",
            RadioButton boton =>
                $"checked={boton.Checked}|useVisual={boton.UseVisualStyleBackColor}",
            NumericUpDown numerico =>
                $"decimals={numerico.DecimalPlaces}" +
                $"|min={numerico.Minimum.ToString(CultureInfo.InvariantCulture)}" +
                $"|max={numerico.Maximum.ToString(CultureInfo.InvariantCulture)}" +
                $"|value={numerico.Value.ToString(CultureInfo.InvariantCulture)}" +
                $"|align={numerico.TextAlign}",
            ComboBox combo =>
                $"flat={combo.FlatStyle}|drop={combo.DropDownStyle}" +
                $"|items={combo.Items.Count}|selected={combo.SelectedIndex}" +
                $"|text={Texto(combo.SelectedItem?.ToString())}",
            _ => string.Empty,
        };

    private void CapturarGridVisual(ICollection<string> lineas)
    {
        DataGridView grid = Grid;
        lineas.Add(
            $"grid|background={Argb(grid.BackgroundColor)}|line={Argb(grid.GridColor)}" +
            $"|headersVisuales={grid.EnableHeadersVisualStyles}" +
            $"|rowHeaders={grid.RowHeadersVisible}|rowHeadersWidth={grid.RowHeadersWidth}" +
            $"|columns={grid.Columns.Count}|rows={grid.Rows.Count}" +
            $"|selectionMode={grid.SelectionMode}|multi={grid.MultiSelect}" +
            $"|allowAdd={grid.AllowUserToAddRows}|allowDelete={grid.AllowUserToDeleteRows}");
        lineas.Add($"grid.columnHeaders|{FirmaEstilo(grid.ColumnHeadersDefaultCellStyle)}");
        lineas.Add($"grid.rowHeaders|{FirmaEstilo(grid.RowHeadersDefaultCellStyle)}");
        lineas.Add($"grid.default|{FirmaEstilo(grid.DefaultCellStyle)}");
        lineas.Add($"grid.alternating|{FirmaEstilo(grid.AlternatingRowsDefaultCellStyle)}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>()
                     .OrderBy(c => c.DisplayIndex))
        {
            lineas.Add(
                $"grid.col|{columna.Name}|index={columna.Index}|display={columna.DisplayIndex}" +
                $"|width={columna.Width}|fill={columna.FillWeight.ToString(CultureInfo.InvariantCulture)}" +
                $"|visible={columna.Visible}|readonly={columna.ReadOnly}" +
                $"|autosize={columna.AutoSizeMode}|header={Texto(columna.HeaderText)}" +
                $"|style={FirmaEstilo(columna.DefaultCellStyle)}");
        }

        foreach (DataGridViewRow fila in grid.Rows)
        {
            lineas.Add(
                $"grid.row|{fila.Index}|selected={fila.Selected}|visible={fila.Visible}" +
                $"|height={fila.Height}|tag={ClaveDeTag(fila.Tag)}" +
                $"|style={FirmaEstilo(fila.DefaultCellStyle)}" +
                $"|cells={string.Join(";", fila.Cells.Cast<DataGridViewCell>().Select(c => Texto(c.Value?.ToString())))}");
        }

        lineas.Add(
            $"grid.selection|rows={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index))}");
        lineas.Add(
            $"grid.current|row={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|col={grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|column={grid.CurrentCell?.OwningColumn?.Name ?? "<null>"}");
    }

    private void CapturarStatusVisual(ICollection<string> lineas)
    {
        var status = Campo<StatusStrip>("statusStrip");
        lineas.Add(
            $"status|back={Argb(status.BackColor)}|fore={Argb(status.ForeColor)}" +
            $"|renderer={status.Renderer?.GetType().FullName}");

        foreach (ToolStripItem item in status.Items)
        {
            lineas.Add(
                $"status.item|{item.Name}|back={Argb(item.BackColor)}" +
                $"|fore={Argb(item.ForeColor)}|text={Texto(item.Text)}" +
                $"|visible={item.Visible}|enabled={item.Enabled}");
        }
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
        => color.IsEmpty
            ? "<empty>"
            : color == Color.Transparent
                ? "<transparent>"
                : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    public static string SizeTexto(Size size) => $"{size.Width},{size.Height}";

    public static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public static void AssertContraste(Color frente, Color fondo, double minimo, string contexto)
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

    // ═════════════════════════ Siembra ═════════════════════════

    private static SOPROContext CrearContexto(string dbPath)
    {
        SqliteConnection.ClearAllPools();
        var ctx = new SOPROContext(dbPath);
        ctx.Database.EnsureDeleted();
        ctx.Database.EnsureCreated();
        SchemaManager.EnsureCurrentSchema(ctx);
        ctx.Database.ExecuteSqlRaw("PRAGMA journal_mode=DELETE;");
        return ctx;
    }

    private static Proyecto CrearProyecto(SOPROContext ctx, string nombre)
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
        ctx.Proyectos.Add(proyecto);
        ctx.SaveChanges();
        return proyecto;
    }

    private static void SembrarInsumosLocales(SOPROContext ctx, int proyectoId)
    {
        ctx.Materiales.AddRange(
            new Material
            {
                ProyectoId = proyectoId,
                Clave = MaterialClave1,
                Descripcion = "Material local uno",
                Unidad = "kg",
                PrecioUnitario = MaterialPrecio1,
                Notas = string.Empty,
            },
            new Material
            {
                ProyectoId = proyectoId,
                Clave = MaterialClave2,
                Descripcion = "Material local dos",
                Unidad = "m3",
                PrecioUnitario = MaterialPrecio2,
                Notas = string.Empty,
            },
            new Material
            {
                ProyectoId = proyectoId,
                Clave = MaterialClave3,
                Descripcion = "Material local tres",
                Unidad = "pza",
                PrecioUnitario = MaterialPrecio3,
                Notas = string.Empty,
            });

        ctx.ManoDeObra.AddRange(
            new ManoDeObra
            {
                ProyectoId = proyectoId,
                Clave = "MO-01",
                Descripcion = "Oficial albañil",
                Unidad = "jor",
                SalarioBase = 500m,
                FactorSalarioReal = 1.5m,
                SalarioReal = 750m,
                Notas = string.Empty,
            },
            new ManoDeObra
            {
                ProyectoId = proyectoId,
                Clave = "MO-02",
                Descripcion = "Ayudante",
                Unidad = "jor",
                SalarioBase = 300m,
                FactorSalarioReal = 1.5m,
                SalarioReal = 450m,
                Notas = string.Empty,
            });

        ctx.SaveChanges();
    }

    private static void CrearFuenteExterna(string dbPath)
    {
        using var ctx = CrearContexto(dbPath);
        Proyecto proyecto = CrearProyecto(ctx, ExternalProjectName);
        ctx.Materiales.AddRange(
            new Material
            {
                ProyectoId = proyecto.Id,
                Clave = ExternalClave1,
                Descripcion = "Material externo uno",
                Unidad = "kg",
                PrecioUnitario = 21m,
                Notas = string.Empty,
            },
            new Material
            {
                ProyectoId = proyecto.Id,
                Clave = ExternalClave2,
                Descripcion = "Material externo dos",
                Unidad = "m3",
                PrecioUnitario = 22m,
                Notas = string.Empty,
            },
            new Material
            {
                ProyectoId = proyecto.Id,
                Clave = ExternalClave3,
                Descripcion = "Material externo tres",
                Unidad = "pza",
                PrecioUnitario = 23m,
                Notas = string.Empty,
            });
        ctx.SaveChanges();
    }

    // ═════════════════════════ Estado global ═════════════════════════

    private static Proyecto? LeerProyectoGlobalFormato()
        => typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.GetValue(null) as Proyecto;

    private static void RestaurarProyectoGlobalFormato(Proyecto? proyecto)
        => typeof(FormatoHelper)
            .GetField(CampoProyectoGlobalFormato, BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, proyecto);

    public void Dispose()
    {
        try
        {
            if (!Form.IsDisposed)
                Form.Close();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            Form.Dispose();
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
}
