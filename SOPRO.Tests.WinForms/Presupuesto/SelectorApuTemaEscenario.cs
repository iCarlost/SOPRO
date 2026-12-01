using System;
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
using SOPRO.WinForms.Controls;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Escenario compartido de los tests de tema del selector APU (issue #243):
/// presupuesto real (<see cref="FormPresupuesto"/>) mostrado fuera de pantalla
/// con SQLite y workspace temporales, selector embebido abierto por la ruta de
/// producto (<c>MostrarSelectorApuEmbebido</c>) y su formulario interno real
/// (<see cref="FormSeleccionarAPU"/>). También construye el mismo formulario en
/// modo diálogo independiente (el que usa <c>ApuSelectorDialogService</c>).
///
/// El tema se invoca por reflexión sobre la costura real del producto
/// (<c>AplicarTema</c> y alias) en el host (<see cref="SelectorApuEmbebidoControl"/>)
/// y en el formulario. Si la costura no existe, el test que la necesita falla
/// explícitamente con <see cref="AssertFailedException"/>: nunca se simula ni se
/// marca Inconclusive.
///
/// La paleta es GLOBAL al proceso: cada escenario guarda el preset vigente (y el
/// proyecto de <see cref="FormatoHelper"/>) al construirse y los restaura al
/// liberarse. Cada instancia usa un directorio temporal propio; nunca toca
/// archivos del usuario.
/// </summary>
internal sealed class SelectorApuTemaEscenario : IDisposable
{
    public const string DescripcionConcepto = "Concreto predosificado";
    public const string ClaveConcepto = "1.1";
    public const decimal CantidadConcepto = 10m;

    public const decimal CostoMatrizA = 100m;
    public const decimal CostoMatrizB = 50m;
    public const decimal CostoMatrizC = 25m;

    public const decimal CantidadInicial = 2m;

    private const string CampoProyectoGlobalFormato = "_proyectoActual";

    private static readonly string[] NombresTemaHost =
    {
        "AplicarTema",
        "AplicarTemaHost",
        "AplicarTemaSelector",
        "AplicarTemaControl",
    };

    private static readonly string[] NombresTemaFormulario =
    {
        "AplicarTema",
        "AplicarTemaFormulario",
        "AplicarTemaInterno",
        "AplicarTemaDialogo",
        "AplicarTemaSelector",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly Proyecto? _proyectoGlobalPrevio;
    private readonly List<FormSeleccionarAPU> _dialogos = new();
    private int _saves;

    public SelectorApuTemaEscenario(SoproTemaPreset preset)
    {
        Preset = preset;

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _proyectoGlobalPrevio = LeerProyectoGlobalFormato();
        SoproTheme.InitializePalette(preset);

        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_selector_apu_tema_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = CrearContexto(DbPath);
        Proyecto = CrearProyecto(Contexto, $"Proyecto tema selector APU {preset}");

        MatrizA = AgregarMatriz(Contexto, Proyecto.Id, "APU-A", "Matriz A", "m3", CostoMatrizA);
        MatrizB = AgregarMatriz(Contexto, Proyecto.Id, "APU-B", "Matriz B", "kg", CostoMatrizB);
        MatrizC = AgregarMatriz(Contexto, Proyecto.Id, "APU-C", "Matriz C", "m2", CostoMatrizC);
        Concepto = AgregarConcepto(Contexto, Proyecto.Id);
        Contexto.ChangeTracker.Clear();

        Workspace = new ProjectWorkspaceService(
            Path.Combine(_root, "sopro"),
            Path.Combine(_root, "local"));

        Contexto.SavedChanges += (_, __) => _saves++;

        AbrirPresupuesto();
        AbrirSelector();
        ResetSaves();
    }

    public SoproTemaPreset Preset { get; }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public Matriz MatrizA { get; }

    public Matriz MatrizB { get; }

    public Matriz MatrizC { get; }

    public ConceptoPresupuesto Concepto { get; }

    public string DbPath { get; }

    public string Root => _root;

    public ProjectWorkspaceService Workspace { get; }

    public FormPresupuesto Form { get; private set; } = null!;

    public int FilaConcepto { get; private set; }

    public int Saves => _saves;

    public void ResetSaves() => _saves = 0;

    // ═════════════════════════ Costuras reales del tema ═════════════════════════

    public static MethodInfo? MetodoTemaHost
        => BuscarMetodoTema(typeof(SelectorApuEmbebidoControl), NombresTemaHost);

    public static MethodInfo? MetodoTemaFormulario
        => BuscarMetodoTema(typeof(FormSeleccionarAPU), NombresTemaFormulario);

    public static bool CosturasDisponibles
        => MetodoTemaHost is not null && MetodoTemaFormulario is not null;

    /// <summary>
    /// Exige las dos costuras obligatorias del issue #243. Si falta alguna, el
    /// test falla (nunca Inconclusive): el tema no puede validarse por otra vía.
    /// </summary>
    public static void RequerirCosturas()
    {
        var faltantes = new List<string>();
        if (MetodoTemaHost is null)
            faltantes.Add("SelectorApuEmbebidoControl.AplicarTema()");
        if (MetodoTemaFormulario is null)
            faltantes.Add("FormSeleccionarAPU.AplicarTema()");

        if (faltantes.Count == 0)
            return;

        throw new AssertFailedException(
            "Falta la costura de tema del producto: " + string.Join(" y ", faltantes) +
            ". El tema del selector APU (issue #243) no se puede validar sin ella; " +
            "el test falla en vez de quedar Inconclusive.");
    }

    private static MethodInfo? BuscarMetodoTema(Type tipo, string[] nombres)
    {
        MethodInfo[] metodos = tipo
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(m => m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
            .ToArray();

        foreach (string nombre in nombres)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(
                m => string.Equals(m.Name, nombre, StringComparison.Ordinal));
            if (metodo is not null)
                return metodo;
        }

        // Fallback conservador: sólo si existe un único método "AplicarTema...".
        MethodInfo[] aplicar = metodos
            .Where(m => m.Name.StartsWith("AplicarTema", StringComparison.Ordinal))
            .ToArray();
        return aplicar.Length == 1 ? aplicar[0] : null;
    }

    public void AplicarTemaHost()
        => InvocarTema(MetodoTemaHost, Selector, "SelectorApuEmbebidoControl.AplicarTema()");

    /// <summary>Invoca la costura del host sobre una instancia cualquiera.</summary>
    public static void InvocarTemaPublico(SelectorApuEmbebidoControl selector)
        => InvocarTema(MetodoTemaHost, selector, "SelectorApuEmbebidoControl.AplicarTema()");

    public void AplicarTemaFormulario() => AplicarTemaFormulario(Inner);

    public static void AplicarTemaFormulario(FormSeleccionarAPU form)
        => InvocarTema(MetodoTemaFormulario, form, "FormSeleccionarAPU.AplicarTema()");

    /// <summary>
    /// Reaplica ambas costuras (host e interno) dos veces. Sirve para probar la
    /// idempotencia sin asumir que el host delega en el formulario ni al revés.
    /// </summary>
    public void AplicarTemaDosVeces()
    {
        AplicarTemaHost();
        AplicarTemaFormulario();
        AplicarTemaHost();
        AplicarTemaFormulario();
    }

    private static void InvocarTema(MethodInfo? metodo, object destino, string firma)
    {
        if (metodo is null)
            throw new AssertFailedException(
                "Falta la costura de tema del producto: " + firma +
                ". El tema del selector APU (issue #243) no se puede validar sin ella.");

        try
        {
            metodo.Invoke(destino, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ═════════════════════════ Ciclo de vida del host ═════════════════════════

    public void AbrirPresupuesto()
    {
        Form = new FormPresupuesto(Contexto, Proyecto, Workspace)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Opacity = 0,
        };
        Form.Show();
        Form.ExpandirWorkspaceParaPrueba();
        System.Windows.Forms.Application.DoEvents();

        FilaConcepto = BuscarFilaPorConcepto(Form.GridPrincipal, Concepto.Id);
        Assert.IsTrue(FilaConcepto >= 0,
            "El concepto sembrado debe aparecer como fila del presupuesto.");
    }

    public void AbrirSelector(int? matrizIdActual = null)
    {
        InvocarMostrarSelector(
            Form, FilaConcepto, CantidadInicial, matrizIdActual ?? MatrizA.Id, filtroInicial: null);
        System.Windows.Forms.Application.DoEvents();
        _ = Selector;
        _ = Inner;
    }

    public void ReabrirSelector(int? matrizIdActual = null)
    {
        AbrirSelector(matrizIdActual ?? MatrizA.Id);
    }

    /// <summary>Redimensiona la ventana del presupuesto (dispara el layout embebido).</summary>
    public void RedimensionarHost(int deltaAncho = 120, int deltaAlto = 80)
    {
        Size tamanio = Form.Size;
        Form.Size = new Size(tamanio.Width + deltaAncho, tamanio.Height + deltaAlto);
        System.Windows.Forms.Application.DoEvents();
        Form.PerformLayout();
        System.Windows.Forms.Application.DoEvents();
    }

    /// <summary>Cierra y reconstruye el presupuesto desde cero (mismo proyecto).</summary>
    public void RecrearPresupuesto()
    {
        try
        {
            Form.Close();
            Form.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        System.Windows.Forms.Application.DoEvents();
        AbrirPresupuesto();
        AbrirSelector();
    }

    public FormSeleccionarAPU CrearDialogoIndependiente(decimal cantidad = CantidadInicial)
    {
        var dialogo = new FormSeleccionarAPU(
            Contexto,
            Proyecto.Id,
            cantidad,
            includeAuxiliaries: true,
            MatrizA.Id,
            filtroInicial: null,
            Workspace)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            Opacity = 0,
        };

        _dialogos.Add(dialogo);
        dialogo.Show();
        System.Windows.Forms.Application.DoEvents();
        return dialogo;
    }

    public void CerrarDialogo(FormSeleccionarAPU dialogo)
    {
        _dialogos.Remove(dialogo);
        try
        {
            if (!dialogo.IsDisposed)
                dialogo.Close();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            dialogo.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        System.Windows.Forms.Application.DoEvents();
    }

    // ═════════════════════════ Accesos de producto ═════════════════════════

    public SelectorApuEmbebidoControl Selector
        => LeerSelectorEmbebido()
           ?? throw new AssertFailedException(
               "El presupuesto no tiene un SelectorApuEmbebidoControl activo en el área de trabajo.");

    public FormSeleccionarAPU Inner
        => LeerInnerForm(Selector)
           ?? throw new AssertFailedException(
               "El selector embebido no tiene formulario interno (composición no inicializada).");

    public Panel PanelMatricesHost
        => CampoForm<Panel>("panelMatricesHost");

    public int SelectoresEnElAreaDeTrabajo
        => PanelMatricesHost.Controls.OfType<SelectorApuEmbebidoControl>().Count();

    public int PanelEstableDelHost
        => HostCampo<Panel>("pnlHost").Controls.Count;

    public DataGridView Grid => CampoFormulario<DataGridView>(Inner, "dgvMatrices");

    public NumericUpDown CantidadEditor => CampoFormulario<NumericUpDown>(Inner, "nudCantidad");

    public TextBox Buscar => CampoFormulario<TextBox>(Inner, "txtBuscar");

    public ComboBox ComboProyecto => CampoFormulario<ComboBox>(Inner, "_cboProyecto");

    public ComboBox ComboTipo => CampoFormulario<ComboBox>(Inner, "_cboTipo");

    public Label LblImporte => CampoFormulario<Label>(Inner, "lblImporte");

    public Label LblCostoUnitario => CampoFormulario<Label>(Inner, "lblCostoUnitario");

    public Label LblUnidad => CampoFormulario<Label>(Inner, "lblUnidad");

    public StatusStrip Status => CampoFormulario<StatusStrip>(Inner, "statusStrip");

    public ToolStripItem HostItem(string nombre)
        => HostCampo<ToolStripItem>(nombre);

    public T HostCampo<T>(string nombre) where T : class
        => Selector.GetType()
               .GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)
               ?.GetValue(Selector) as T
           ?? throw new AssertFailedException(
               $"No se encontró el campo '{nombre}' en SelectorApuEmbebidoControl.");

    public T CampoFormulario<T>(string nombre) where T : class
        => CampoFormulario<T>(Inner, nombre);

    public static T CampoFormulario<T>(FormSeleccionarAPU form, string nombre) where T : class
        => form.GetType()
               .GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)
               ?.GetValue(form) as T
           ?? throw new AssertFailedException(
               $"No se encontró el campo '{nombre}' en FormSeleccionarAPU.");

    public T CampoForm<T>(string nombre) where T : class
        => Form.GetType()
               .GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)
               ?.GetValue(Form) as T
           ?? throw new AssertFailedException(
               $"No se encontró el campo '{nombre}' en FormPresupuesto.");

    public static SelectorApuEmbebidoControl? LeerSelectorEmbebido(FormPresupuesto form)
        => (SelectorApuEmbebidoControl?)typeof(FormPresupuesto)
            .GetField("_selectorApuEmbebido", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(form);

    public static FormSeleccionarAPU? LeerInnerForm(SelectorApuEmbebidoControl selector)
        => (FormSeleccionarAPU?)typeof(SelectorApuEmbebidoControl)
            .GetField("_innerForm", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(selector);

    private SelectorApuEmbebidoControl? LeerSelectorEmbebido() => LeerSelectorEmbebido(Form);

    private static void InvocarMostrarSelector(
        FormPresupuesto form, int fila, decimal cantidad, int? matrizId, string? filtroInicial)
    {
        MethodInfo? metodo = typeof(FormPresupuesto).GetMethod(
            "MostrarSelectorApuEmbebido", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(metodo, "Debe existir MostrarSelectorApuEmbebido en el host del presupuesto.");

        try
        {
            metodo!.Invoke(form, new object?[] { fila, cantidad, matrizId, filtroInicial });
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public static int BuscarFilaPorConcepto(DataGridView grid, int conceptoId)
    {
        for (int i = 0; i < grid.Rows.Count; i++)
        {
            if (grid.Rows[i].Tag is ConceptoPresupuesto concepto && concepto.Id == conceptoId)
                return i;
        }

        return -1;
    }

    // ═════════════════════════ Selección y estado ═════════════════════════

    public void SeleccionarMatriz(int matrizId) => SeleccionarMatriz(Inner, matrizId);

    public static void SeleccionarMatriz(FormSeleccionarAPU form, int matrizId)
    {
        DataGridView grid = CampoFormulario<DataGridView>(form, "dgvMatrices");
        foreach (DataGridViewRow fila in grid.Rows)
        {
            if (Convert.ToInt32(fila.Cells["colId"].Value, CultureInfo.InvariantCulture) != matrizId)
                continue;

            grid.ClearSelection();
            fila.Selected = true;
            DataGridViewCell celda = fila.Cells.Cast<DataGridViewCell>()
                                         .FirstOrDefault(c => c.Visible && c.OwningColumn!.Visible)
                                     ?? fila.Cells[0];
            grid.CurrentCell = celda;
            System.Windows.Forms.Application.DoEvents();
            return;
        }

        Assert.Fail($"No se encontró la fila de la matriz {matrizId} en el selector.");
    }

    public void LimpiarSeleccion()
    {
        Grid.ClearSelection();
        System.Windows.Forms.Application.DoEvents();
    }

    public IReadOnlyList<int> FilasSeleccionadas()
        => Grid.SelectedRows.Cast<DataGridViewRow>()
               .Select(r => r.Index)
               .OrderBy(i => i)
               .ToList();

    // ═════════════════════════ Base de datos y workspace ═════════════════════════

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

    public string HashDb() => File.Exists(DbPath) ? HashArchivo(DbPath) : "<ausente>";

    public string ContenidoIndiceProyectos()
    {
        string ruta = Path.Combine(Workspace.LocalDataFolder, "selector-project-index.json");
        return File.Exists(ruta) ? File.ReadAllText(ruta) : string.Empty;
    }

    /// <summary>
    /// Rutas relativas de los archivos del workspace (sin contenido). Sirve para
    /// probar que abrir/cerrar no crea archivos nuevos, aunque el índice
    /// preexistente actualice su marca de tiempo al abrir (efecto del
    /// constructor, fuera del tema).
    /// </summary>
    public IReadOnlyList<string> RutasDelWorkspace()
    {
        var rutas = new List<string>();
        foreach (string raiz in new[] { Workspace.SoproFolder, Workspace.LocalDataFolder })
        {
            if (!Directory.Exists(raiz))
                continue;

            rutas.AddRange(Directory
                .EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
                .Select(archivo => $"{Path.GetFileName(raiz)}/" +
                                   Path.GetRelativePath(raiz, archivo).Replace('\\', '/')));
        }

        return rutas.OrderBy(r => r, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string HashArchivo(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }

    public string LeerDescripcionDb()
    {
        using var lectura = new SOPROContext(DbPath);
        return lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => p.Descripcion)
            .Single();
    }

    public EntityState EstadoConcepto
    {
        get
        {
            var entrada = Contexto.ChangeTracker.Entries<ConceptoPresupuesto>()
                .SingleOrDefault(e => e.Entity.Id == Concepto.Id);
            return entrada?.State ?? EntityState.Detached;
        }
    }

    // ═════════════════════════ Contrato visual ═════════════════════════

    /// <summary>
    /// Contrato visual del host embebido completo: toolbar del host (panel,
    /// ToolStrip e ítems, incluidos fuente/negrita/padding/overflow) y el árbol
    /// visual del formulario interno con su grid. Se usa para probar
    /// idempotencia: reaplicar el tema no debe cambiar ni un valor.
    /// </summary>
    public string CapturarContratoHost()
    {
        var lineas = new List<string>();
        Panel toolbar = HostCampo<Panel>("pnlToolbar");
        ToolStrip strip = Selector.StripAcciones;

        lineas.Add(
            $"host|back={Argb(Selector.BackColor)}|fore={Argb(Selector.ForeColor)}" +
            $"|size={SizeTexto(Selector.Size)}|dock={Selector.Dock}|tab={Selector.TabIndex}");
        lineas.Add(
            $"toolbar|height={toolbar.Height}|padding={PaddingTexto(toolbar.Padding)}" +
            $"|back={Argb(toolbar.BackColor)}|dock={toolbar.Dock}");
        lineas.Add(
            $"toolstrip|padding={PaddingTexto(strip.Padding)}|font={FirmaFuente(strip.Font)}" +
            $"|back={Argb(strip.BackColor)}|canOverflow={strip.CanOverflow}" +
            $"|grip={strip.GripStyle}|items={strip.Items.Count}" +
            $"|renderer={strip.Renderer?.GetType().FullName ?? "<null>"}");

        foreach (ToolStripItem item in strip.Items)
            CapturarVisualItem(item, "host.item", lineas);

        CapturarVisualArbol(Selector, "host.tree", lineas);
        CapturarVisualArbol(Inner, "inner", lineas);
        CapturarVisualGrid(Inner, lineas);
        CapturarVisualStatus(Inner, lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Contrato visual del formulario compartido (modo diálogo o embebido):
    /// árbol completo, grid y barra de estado. No depende del host.
    /// </summary>
    public string CapturarContratoFormulario(FormSeleccionarAPU form)
    {
        var lineas = new List<string>
        {
            $"form|back={Argb(form.BackColor)}|fore={Argb(form.ForeColor)}" +
            $"|text={Texto(form.Text)}|client={SizeTexto(form.ClientSize)}" +
            $"|min={SizeTexto(form.MinimumSize)}|max={SizeTexto(form.MaximumSize)}" +
            $"|state={form.WindowState}|border={form.FormBorderStyle}|start={form.StartPosition}" +
            $"|padding={PaddingTexto(form.Padding)}|topLevel={form.TopLevel}" +
            $"|embedded={form.EmbeddedMode}|chromeHidden={form.WorkspaceChromeHidden}",
        };

        CapturarVisualArbol(form, "form.tree", lineas);
        CapturarVisualGrid(form, lineas);
        CapturarVisualStatus(form, lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estructura del host: árbol de controles con bounds/visibilidad y los
    /// comandos de la barra con su geometría y overflow. Detecta duplicados,
    /// reparentados y relayouts.
    /// </summary>
    public string CapturarEstructuraHost()
    {
        var lineas = new List<string>();
        Panel toolbar = HostCampo<Panel>("pnlToolbar");
        ToolStrip strip = Selector.StripAcciones;

        lineas.Add(
            $"host|size={SizeTexto(Selector.Size)}|dock={Selector.Dock}|visible={Selector.Visible}" +
            $"|enabled={Selector.Enabled}|hijos={Selector.Controls.Count}");

        foreach (Control hijo in Selector.Controls)
        {
            lineas.Add(
                $"host.child|{hijo.Name}|type={hijo.GetType().Name}|bounds={BoundsTexto(hijo.Bounds)}" +
                $"|dock={hijo.Dock}|visible={hijo.Visible}|z={Selector.Controls.GetChildIndex(hijo)}");
        }

        lineas.Add(
            $"toolbar|bounds={BoundsTexto(toolbar.Bounds)}|dock={toolbar.Dock}" +
            $"|visible={toolbar.Visible}|padding={PaddingTexto(toolbar.Padding)}");
        lineas.Add(
            $"toolstrip|bounds={BoundsTexto(strip.Bounds)}|dock={strip.Dock}" +
            $"|canOverflow={strip.CanOverflow}|grip={strip.GripStyle}|items={strip.Items.Count}");

        foreach (ToolStripItem item in strip.Items)
        {
            lineas.Add(
                $"host.item|{item.Name}|text={Texto(item.Text)}|enabled={item.Enabled}" +
                $"|visible={item.Visible}|overflow={item.Overflow}|display={item.DisplayStyle}" +
                $"|padding={PaddingTexto(item.Padding)}|margin={PaddingTexto(item.Margin)}" +
                $"|font={FirmaFuente(item.Font)}|size={SizeTexto(item.Size)}" +
                $"|alignment={item.Alignment}|textImage={item.TextImageRelation}" +
                $"|imageAlign={item.ImageAlign}|textAlign={item.TextAlign}" +
                $"|hasImage={item.Image is not null}");
        }

        CapturarEstructuraArbol(Selector, "host.tree", lineas);
        CapturarEstructuraArbol(Inner, "inner", lineas);
        CapturarEstructuraGrid(Inner, lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estructura del formulario compartido: geometría de ventana, árbol de
    /// controles y columnas del grid (orden, ancho, visibilidad, sólo lectura,
    /// alineaciones).
    /// </summary>
    public string CapturarEstructuraFormulario(FormSeleccionarAPU form)
    {
        var lineas = new List<string>
        {
            $"form|client={SizeTexto(form.ClientSize)}|size={SizeTexto(form.Size)}" +
            $"|min={SizeTexto(form.MinimumSize)}|max={SizeTexto(form.MaximumSize)}" +
            $"|start={form.StartPosition}|border={form.FormBorderStyle}" +
            $"|state={form.WindowState}|padding={PaddingTexto(form.Padding)}" +
            $"|autoscale={form.AutoScaleMode}|autosize={SizeFTexto(form.AutoScaleDimensions)}",
        };

        CapturarEstructuraArbol(form, "form.tree", lineas);
        CapturarEstructuraGrid(form, lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    // ═════════════════════════ Estado funcional ═════════════════════════

    /// <summary>
    /// Estado funcional que el tema NO puede tocar: selección, fila/columna
    /// actual, comandos habilitados, contenido del grid, textos del resumen,
    /// cantidad y su precisión, búsqueda y origen.
    /// </summary>
    public string CapturarEstadoFuncional() => CapturarEstadoFuncional(Inner);

    public string CapturarEstadoFuncional(FormSeleccionarAPU form)
    {
        var lineas = new List<string>();
        DataGridView grid = CampoFormulario<DataGridView>(form, "dgvMatrices");
        NumericUpDown nud = CampoFormulario<NumericUpDown>(form, "nudCantidad");
        ComboBox proyecto = CampoFormulario<ComboBox>(form, "_cboProyecto");
        ComboBox tipo = CampoFormulario<ComboBox>(form, "_cboTipo");

        lineas.Add(
            $"formulario|sel={form.HasMatrixSelection}|editable={form.CanEditSelectedMatrix}" +
            $"|matrix={form.WorkspaceSelectedMatrixId?.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|tipo={form.WorkspaceSelectedTipo}" +
            $"|cantidadVisible={form.CantidadActualVisible.ToString(CultureInfo.InvariantCulture)}");

        lineas.Add(
            $"nud|value={nud.Value.ToString(CultureInfo.InvariantCulture)}|decimals={nud.DecimalPlaces}" +
            $"|min={nud.Minimum.ToString(CultureInfo.InvariantCulture)}" +
            $"|max={nud.Maximum.ToString(CultureInfo.InvariantCulture)}" +
            $"|align={nud.TextAlign}|text={Texto(nud.Text)}");
        lineas.Add(
            $"buscar|text={Texto(CampoFormulario<TextBox>(form, "txtBuscar").Text)}");
        lineas.Add(
            $"combo.proyecto|items={proyecto.Items.Count}|selected={proyecto.SelectedIndex}" +
            $"|text={Texto(proyecto.SelectedItem?.ToString())}");
        lineas.Add(
            $"combo.tipo|items={tipo.Items.Count}|selected={tipo.SelectedIndex}" +
            $"|visible={tipo.Visible}");
        lineas.Add(
            $"labels|unidad={Texto(CampoFormulario<Label>(form, "lblUnidad").Text)}" +
            $"|costo={Texto(CampoFormulario<Label>(form, "lblCostoUnitario").Text)}" +
            $"|importe={Texto(CampoFormulario<Label>(form, "lblImporte").Text)}" +
            $"|status={Texto(CampoFormulario<StatusStrip>(form, "statusStrip").Items
                .OfType<ToolStripStatusLabel>().FirstOrDefault()?.Text)}");
        lineas.Add(
            $"grid|rows={grid.Rows.Count}|selected={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).OrderBy(i => i))}" +
            $"|current={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"/{grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}");

        foreach (DataGridViewRow fila in grid.Rows)
        {
            lineas.Add(
                $"row|{fila.Index}|selected={fila.Selected}|visible={fila.Visible}" +
                $"|height={fila.Height}" +
                $"|cells={string.Join(";", fila.Cells.Cast<DataGridViewCell>().Select(c => Texto(c.Value?.ToString())))}");
        }

        if (form == Inner)
        {
            lineas.Add(
                $"host|editar={Selector.BtnEditarItem.Enabled}|nueva={Selector.BtnNuevaMatrizItem.Enabled}" +
                $"|volver={Selector.BtnVolverItem.Enabled}|asignar={HostItem("btnAsignar").Enabled}" +
                $"|cantidad={Selector.Cantidad.ToString(CultureInfo.InvariantCulture)}" +
                $"|tipo={Selector.SelectedTipo}" +
                $"|matriz={Selector.SelectedMatrixId?.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
                $"|sel={Selector.SelectedMatrixId.HasValue}");
        }

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    // ═════════════════════════ Captura visual / estructura ═════════════════════════

    private void CapturarVisualArbol(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            if (hijo is ToolStrip strip)
            {
                foreach (ToolStripItem item in strip.Items)
                    CapturarVisualItem(item, $"{ruta}/{strip.Name}", lineas);
            }

            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            lineas.Add(
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}" +
                $"|back={Argb(hijo.BackColor)}|fore={Argb(hijo.ForeColor)}" +
                $"|font={FirmaFuente(hijo.Font)}|text={Texto(hijo.Text)}" +
                $"|visible={hijo.Visible}|enabled={hijo.Enabled}|tab={hijo.TabIndex}" +
                $"|dock={hijo.Dock}|bounds={BoundsTexto(hijo.Bounds)}" +
                $"|padding={PaddingTexto(hijo.Padding)}|margin={PaddingTexto(hijo.Margin)}" +
                $"|extra={ExtraControl(hijo)}");

            if (hijo is not DataGridView)
                CapturarVisualArbol(hijo, rutaHija, lineas);
        }
    }

    private static void CapturarVisualItem(
        ToolStripItem item, string ruta, ICollection<string> lineas)
    {
        lineas.Add(
            $"item|{ruta}|{item.Name}|text={Texto(item.Text)}|back={Argb(item.BackColor)}" +
            $"|fore={Argb(item.ForeColor)}|font={FirmaFuente(item.Font)}" +
            $"|padding={PaddingTexto(item.Padding)}|margin={PaddingTexto(item.Margin)}" +
            $"|enabled={item.Enabled}|visible={item.Visible}|overflow={item.Overflow}" +
            $"|display={item.DisplayStyle}|alignment={item.Alignment}" +
            $"|textImage={item.TextImageRelation}|imageAlign={item.ImageAlign}" +
            $"|textAlign={item.TextAlign}|hasImage={item.Image is not null}");
    }

    private static void CapturarVisualGrid(FormSeleccionarAPU form, ICollection<string> lineas)
    {
        DataGridView grid = CampoFormulario<DataGridView>(form, "dgvMatrices");

        lineas.Add(
            $"grid.chrome|background={Argb(grid.BackgroundColor)}|line={Argb(grid.GridColor)}" +
            $"|headersVisuales={grid.EnableHeadersVisualStyles}" +
            $"|rowHeaders={grid.RowHeadersVisible}|rowHeadersWidth={grid.RowHeadersWidth}" +
            $"|border={grid.BorderStyle}|cellBorder={grid.CellBorderStyle}" +
            $"|selectionMode={grid.SelectionMode}|multi={grid.MultiSelect}" +
            $"|readonly={grid.ReadOnly}|allowAdd={grid.AllowUserToAddRows}" +
            $"|allowDelete={grid.AllowUserToDeleteRows}" +
            $"|rowTemplate={grid.RowTemplate.Height}|headersHeight={grid.ColumnHeadersHeight}" +
            $"|headersHeightMode={grid.ColumnHeadersHeightSizeMode}");
        lineas.Add($"grid.header|{FirmaEstilo(grid.ColumnHeadersDefaultCellStyle)}");
        lineas.Add($"grid.rowheader|{FirmaEstilo(grid.RowHeadersDefaultCellStyle)}");
        lineas.Add($"grid.default|{FirmaEstilo(grid.DefaultCellStyle)}");
        lineas.Add($"grid.alt|{FirmaEstilo(grid.AlternatingRowsDefaultCellStyle)}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>()
                     .OrderBy(c => c.DisplayIndex))
        {
            lineas.Add(
                $"grid.col|{columna.Name}|index={columna.Index}|display={columna.DisplayIndex}" +
                $"|width={columna.Width}|fill={columna.FillWeight.ToString(CultureInfo.InvariantCulture)}" +
                $"|min={columna.MinimumWidth}|visible={columna.Visible}|readonly={columna.ReadOnly}" +
                $"|frozen={columna.Frozen}|autosize={columna.AutoSizeMode}|sort={columna.SortMode}" +
                $"|header={Texto(columna.HeaderText)}|style={FirmaEstilo(columna.DefaultCellStyle)}");
        }
    }

    private static void CapturarVisualStatus(FormSeleccionarAPU form, ICollection<string> lineas)
    {
        var status = CampoFormulario<StatusStrip>(form, "statusStrip");
        lineas.Add(
            $"status|back={Argb(status.BackColor)}|fore={Argb(status.ForeColor)}" +
            $"|renderer={status.Renderer?.GetType().FullName ?? "<null>"}|items={status.Items.Count}");

        foreach (ToolStripItem item in status.Items)
        {
            lineas.Add(
                $"status.item|{item.Name}|back={Argb(item.BackColor)}|fore={Argb(item.ForeColor)}" +
                $"|text={Texto(item.Text)}|visible={item.Visible}|enabled={item.Enabled}" +
                $"|font={FirmaFuente(item.Font)}");
        }
    }

    private void CapturarEstructuraArbol(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            lineas.Add(
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}" +
                $"|bounds={BoundsTexto(hijo.Bounds)}|client={SizeTexto(hijo.ClientSize)}" +
                $"|dock={hijo.Dock}|anchor={hijo.Anchor}|visible={hijo.Visible}" +
                $"|enabled={hijo.Enabled}|tab={hijo.TabIndex}" +
                $"|padding={PaddingTexto(hijo.Padding)}|margin={PaddingTexto(hijo.Margin)}" +
                $"|autosize={hijo.AutoSize}|text={Texto(hijo.Text)}" +
                $"|hijos={hijo.Controls.Count}|z={padre.Controls.GetChildIndex(hijo)}");

            if (hijo is not DataGridView)
                CapturarEstructuraArbol(hijo, rutaHija, lineas);
        }
    }

    private static void CapturarEstructuraGrid(FormSeleccionarAPU form, ICollection<string> lineas)
    {
        DataGridView grid = CampoFormulario<DataGridView>(form, "dgvMatrices");

        lineas.Add(
            $"grid|selection={grid.SelectionMode}|multi={grid.MultiSelect}" +
            $"|readonly={grid.ReadOnly}|enabled={grid.Enabled}" +
            $"|allowAdd={grid.AllowUserToAddRows}|allowDelete={grid.AllowUserToDeleteRows}" +
            $"|rowHeaders={grid.RowHeadersVisible}|rowHeadersWidth={grid.RowHeadersWidth}" +
            $"|columns={grid.Columns.Count}|rows={grid.Rows.Count}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>()
                     .OrderBy(c => c.DisplayIndex))
        {
            lineas.Add(
                $"grid.col|{columna.Name}|index={columna.Index}|display={columna.DisplayIndex}" +
                $"|width={columna.Width}|visible={columna.Visible}|readonly={columna.ReadOnly}" +
                $"|frozen={columna.Frozen}|header={Texto(columna.HeaderText)}" +
                $"|sort={columna.SortMode}|autosize={columna.AutoSizeMode}" +
                $"|align={columna.DefaultCellStyle.Alignment}");
        }

        lineas.Add(
            $"grid.selection|rows={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).OrderBy(i => i))}" +
            $"|current={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"/{grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}");
    }

    // ═════════════════════════ Contrato de tema (issue #243) ═════════════════════════

    /// <summary>
    /// Contrato de color del host embebido: banda secundaria, título y comando
    /// primario en acento de marca, comandos secundarios en tinta y salida
    /// apagada. Ninguno de estos valores cambia geometría.
    /// </summary>
    public static void AssertarTemaHost(
        SoproTemaPaleta paleta, SelectorApuEmbebidoControl selector, string contexto)
    {
        var toolbar = (Panel)selector.GetType()
            .GetField("pnlToolbar", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(selector)!;
        var titulo = (ToolStripLabel)selector.GetType()
            .GetField("lblTitulo", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(selector)!;
        var asignar = (ToolStripItem)selector.GetType()
            .GetField("btnAsignar", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(selector)!;

        AssertColor(paleta.SecondaryBg, toolbar.BackColor, $"{contexto}: banda de la toolbar del host");
        AssertColor(paleta.SecondaryBg, selector.StripAcciones.BackColor, $"{contexto}: ToolStrip de acciones");
        foreach (ToolStripItem item in selector.StripAcciones.Items)
        {
            AssertColor(paleta.SecondaryBg, item.BackColor,
                $"{contexto}: fondo del ítem '{item.Name}' sobre la banda");
        }

        AssertColor(paleta.Brand, titulo.ForeColor, $"{contexto}: título del selector");
        AssertColor(paleta.Brand, selector.BtnNuevaMatrizItem.ForeColor,
            $"{contexto}: comando primario Nueva Matriz");
        AssertColor(paleta.Ink2, selector.BtnEditarItem.ForeColor, $"{contexto}: comando Editar");
        AssertColor(paleta.Ink2, asignar.ForeColor, $"{contexto}: comando Asignar");
        AssertColor(paleta.Muted, selector.BtnVolverItem.ForeColor, $"{contexto}: salida Volver");

        AssertContraste(titulo.ForeColor, toolbar.BackColor, 4.5, $"{contexto}: título sobre la banda");
        AssertContraste(selector.BtnNuevaMatrizItem.ForeColor, toolbar.BackColor, 4.5,
            $"{contexto}: Nueva Matriz sobre la banda");
        AssertContraste(selector.BtnEditarItem.ForeColor, toolbar.BackColor, 4.5,
            $"{contexto}: Editar sobre la banda");
        AssertContraste(asignar.ForeColor, toolbar.BackColor, 4.5,
            $"{contexto}: Asignar sobre la banda");
        AssertContraste(selector.BtnVolverItem.ForeColor, toolbar.BackColor, 4.5,
            $"{contexto}: Volver sobre la banda");
    }

    /// <summary>
    /// Contrato de color del formulario compartido. El cuerpo usa la superficie
    /// del tema (blanca en los tres presets), que además coincide con el blanco
    /// que el layout embebido reaplica en cada resize: el tema persiste sin
    /// conflicto de paleta.
    /// </summary>
    public static void AssertarTemaFormulario(
        SoproTemaPaleta paleta, FormSeleccionarAPU form, bool embebido, string contexto)
    {
        AssertColor(paleta.Surface, form.BackColor, $"{contexto}: cuerpo del formulario");

        var panelTop = CampoFormulario<Panel>(form, "panelTop");
        var lblTitulo = CampoFormulario<Label>(form, "lblTitulo");
        var lblBuscar = CampoFormulario<Label>(form, "lblBuscar");
        var txtBuscar = CampoFormulario<TextBox>(form, "txtBuscar");
        var cboTipo = CampoFormulario<ComboBox>(form, "_cboTipo");
        var cboProyecto = CampoFormulario<ComboBox>(form, "_cboProyecto");
        var panelInfo = CampoFormulario<Panel>(form, "panelInfo");
        var nud = CampoFormulario<NumericUpDown>(form, "nudCantidad");
        var lblUnidad = CampoFormulario<Label>(form, "lblUnidad");
        var lblCosto = CampoFormulario<Label>(form, "lblCostoUnitario");
        var lblImporte = CampoFormulario<Label>(form, "lblImporte");
        var status = CampoFormulario<StatusStrip>(form, "statusStrip");
        var lblStatus = status.Items.OfType<ToolStripStatusLabel>().FirstOrDefault()
                        ?? throw new AssertFailedException($"{contexto}: falta lblStatus.");
        var grid = CampoFormulario<DataGridView>(form, "dgvMatrices");
        var btnAceptar = CampoFormulario<Button>(form, "btnAceptar");
        var btnNueva = CampoFormulario<Button>(form, "btnNuevaMatriz");
        var btnEditar = CampoFormulario<Button>(form, "btnEditarMatriz");
        var btnCancelar = CampoFormulario<Button>(form, "btnCancelar");

        // Encabezado de diálogo.
        AssertColor(paleta.HeaderDark, panelTop.BackColor, $"{contexto}: banda del encabezado");
        AssertColor(paleta.OnHeader, lblTitulo.ForeColor, $"{contexto}: título del encabezado");
        AssertContraste(lblTitulo.ForeColor, panelTop.BackColor, 4.5,
            $"{contexto}: título sobre la banda del encabezado");

        // Búsqueda, filtros y editores.
        AssertColor(paleta.Ink2, lblBuscar.ForeColor, $"{contexto}: rótulo Buscar");
        AssertColor(paleta.Surface, txtBuscar.BackColor, $"{contexto}: fondo de búsqueda");
        AssertColor(paleta.Ink, txtBuscar.ForeColor, $"{contexto}: texto de búsqueda");

        foreach (var (combo, nombre) in new[] { (cboTipo, "_cboTipo"), (cboProyecto, "_cboProyecto") })
        {
            Assert.AreEqual(FlatStyle.Flat, combo.FlatStyle, $"{contexto}: {nombre} debe ser plano.");
            AssertColor(paleta.Surface, combo.BackColor, $"{contexto}: fondo de {nombre}");
            AssertColor(paleta.Ink, combo.ForeColor, $"{contexto}: texto de {nombre}");
        }

        // Rejilla: sólo chrome; la selección base/alterna es semántica y no se toca.
        AssertColor(paleta.Surface, grid.BackgroundColor, $"{contexto}: fondo de la rejilla");
        AssertColor(paleta.GridLine, grid.GridColor, $"{contexto}: líneas de la rejilla");
        Assert.IsFalse(grid.EnableHeadersVisualStyles,
            $"{contexto}: los encabezados deben usar los colores del tema.");

        DataGridViewCellStyle encabezado = grid.ColumnHeadersDefaultCellStyle;
        AssertColor(paleta.HeaderBg, encabezado.BackColor, $"{contexto}: fondo del encabezado de columnas");
        AssertColor(paleta.Ink, encabezado.ForeColor, $"{contexto}: texto del encabezado de columnas");
        AssertColor(paleta.HeaderBg, encabezado.SelectionBackColor, $"{contexto}: selección del encabezado");
        AssertColor(paleta.Ink, encabezado.SelectionForeColor,
            $"{contexto}: texto seleccionado del encabezado");
        Assert.AreEqual(FirmaFuente(SoproTheme.Fonts.GridHeader), FirmaFuente(encabezado.Font),
            $"{contexto}: fuente del encabezado de columnas");
        AssertContraste(encabezado.ForeColor, encabezado.BackColor, 4.5,
            $"{contexto}: texto del encabezado de columnas");

        DataGridViewCellStyle baseStyle = grid.DefaultCellStyle;
        AssertColor(paleta.SelBg, baseStyle.SelectionBackColor,
            $"{contexto}: la selección base debe conservar el token SelBg del selector");
        AssertColor(Color.Black, baseStyle.SelectionForeColor,
            $"{contexto}: la selección base debe conservar texto negro");
        AssertColor(paleta.SelBg, grid.AlternatingRowsDefaultCellStyle.SelectionBackColor,
            $"{contexto}: la selección alterna debe conservar SelBg");
        AssertColor(Color.Black, grid.AlternatingRowsDefaultCellStyle.SelectionForeColor,
            $"{contexto}: la selección alterna debe conservar texto negro");

        // Resumen y editores.
        AssertColor(paleta.Surface, panelInfo.BackColor, $"{contexto}: tarjeta de resumen");
        Assert.AreEqual(
            embebido ? BorderStyle.None : BorderStyle.FixedSingle,
            panelInfo.BorderStyle,
            $"{contexto}: el tema no debe cambiar el borde del resumen de su modo.");
        AssertColor(paleta.Surface, nud.BackColor, $"{contexto}: fondo del editor de cantidad");
        AssertColor(paleta.Ink, nud.ForeColor, $"{contexto}: texto del editor de cantidad");
        AssertColor(paleta.Brand, lblCosto.ForeColor, $"{contexto}: costo unitario (dato)");
        AssertColor(paleta.Brand, lblImporte.ForeColor, $"{contexto}: importe total (dato)");
        Assert.IsTrue(
            MismoColor(paleta.Ink, lblUnidad.ForeColor) || MismoColor(paleta.Ink2, lblUnidad.ForeColor),
            $"{contexto}: la unidad debe usar una tinta de dato del tema; actual {Argb(lblUnidad.ForeColor)}.");

        foreach (string nombre in new[]
                 {
                     "lblCantidadLabel", "lblUnidadLabel", "lblCostoLabel", "lblImporteLabel",
                 })
        {
            var etiqueta = CampoFormulario<Label>(form, nombre);
            AssertColor(paleta.Ink2, etiqueta.ForeColor, $"{contexto}: rótulo de campo {nombre}");
        }

        // Barra de estado.
        AssertColor(paleta.HeaderBg, status.BackColor, $"{contexto}: fondo del status");
        AssertColor(paleta.Muted, lblStatus.ForeColor, $"{contexto}: texto del status");

        // Comandos del pie: primarios con marca, secundarios con hairline.
        foreach (var (boton, nombre) in new[] { (btnAceptar, "btnAceptar"), (btnNueva, "btnNuevaMatriz") })
        {
            Assert.AreEqual(0, boton.FlatAppearance.BorderSize,
                $"{contexto}: {nombre} es acción primaria sin borde.");
            AssertColor(paleta.RibbonActive, boton.BackColor, $"{contexto}: fondo de {nombre}");
            AssertColor(paleta.OnBrand, boton.ForeColor, $"{contexto}: texto de {nombre}");
            AssertContraste(boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: {nombre}");
        }

        foreach (var (boton, nombre) in new[] { (btnEditar, "btnEditarMatriz") })
        {
            Assert.AreEqual(1, boton.FlatAppearance.BorderSize,
                $"{contexto}: {nombre} es acción secundaria con hairline.");
            AssertColor(paleta.SurfaceBorder, boton.FlatAppearance.BorderColor,
                $"{contexto}: borde de {nombre}");
            AssertColor(paleta.Surface, boton.BackColor, $"{contexto}: fondo de {nombre}");
            AssertColor(paleta.Ink2, boton.ForeColor, $"{contexto}: texto de {nombre}");
            AssertContraste(boton.ForeColor, boton.BackColor, 4.5, $"{contexto}: {nombre}");
        }

        // Cancelar es la salida neutral: mismo relieve, texto apagado.
        Assert.AreEqual(1, btnCancelar.FlatAppearance.BorderSize,
            $"{contexto}: btnCancelar es acción secundaria con hairline.");
        AssertColor(paleta.SurfaceBorder, btnCancelar.FlatAppearance.BorderColor,
            $"{contexto}: borde de btnCancelar");
        AssertColor(paleta.Surface, btnCancelar.BackColor, $"{contexto}: fondo de btnCancelar");
        AssertColor(paleta.Muted, btnCancelar.ForeColor, $"{contexto}: texto de btnCancelar");
        AssertContraste(btnCancelar.ForeColor, btnCancelar.BackColor, 4.5, $"{contexto}: btnCancelar");

        // Texto de las filas sobre la hoja blanca.
        if (grid.Rows.Count > 0)
        {
            AssertContraste(grid.Rows[0].InheritedStyle.ForeColor, Color.White, 4.5,
                $"{contexto}: texto de fila sobre la hoja blanca");
        }
    }

    private static bool MismoColor(Color a, Color b) => a.ToArgb() == b.ToArgb();

    // ═════════════════════════ Firmas y utilidades ═════════════════════════

    public static string FirmaEstilo(DataGridViewCellStyle estilo)
        => $"{Argb(estilo.BackColor)}|{Argb(estilo.ForeColor)}" +
           $"|{Argb(estilo.SelectionBackColor)}|{Argb(estilo.SelectionForeColor)}" +
           $"|{FirmaFuente(estilo.Font)}|{estilo.Alignment}|{estilo.WrapMode}|{estilo.Format}";

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    private static string ExtraControl(Control control)
        => control switch
        {
            Button boton =>
                $"flat={boton.FlatStyle}|border={boton.FlatAppearance.BorderSize}" +
                $"|borderColor={Argb(boton.FlatAppearance.BorderColor)}" +
                $"|mouseOver={Argb(boton.FlatAppearance.MouseOverBackColor)}" +
                $"|mouseDown={Argb(boton.FlatAppearance.MouseDownBackColor)}" +
                $"|useVisual={boton.UseVisualStyleBackColor}",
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
            TextBox texto =>
                $"border={texto.BorderStyle}|readonly={texto.ReadOnly}",
            Panel panel =>
                $"border={panel.BorderStyle}",
            _ => string.Empty,
        };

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

    public static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public static void AssertColor(Color esperado, Color actual, string contexto)
        => Assert.AreEqual(
            esperado.ToArgb(),
            actual.ToArgb(),
            $"{contexto}: esperado {Nombre(esperado)} (ARGB {Argb(esperado)}), " +
            $"actual {Nombre(actual)} (ARGB {Argb(actual)}).");

    private static string Nombre(Color color) => color.IsNamedColor ? color.Name : color.ToString();

    public static void AssertContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1). " +
            $"Frente {Argb(frente)} sobre fondo {Argb(fondo)}.");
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

    /// <summary>Cuenta los manejadores del evento <see cref="Control.Paint"/> (idempotencia).</summary>
    public static int ContarHandlersPaint(Control control)
    {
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

    private static Matriz AgregarMatriz(
        SOPROContext ctx, int proyectoId, string clave, string descripcion, string unidad, decimal costo)
    {
        var matriz = new Matriz
        {
            ProyectoId = proyectoId,
            Clave = clave,
            Descripcion = descripcion,
            Unidad = unidad,
            Tipo = TipoMatriz.APU,
            CostoDirecto = costo,
            Notas = string.Empty,
        };
        ctx.Matrices.Add(matriz);
        ctx.SaveChanges();
        return matriz;
    }

    private static ConceptoPresupuesto AgregarConcepto(SOPROContext ctx, int proyectoId)
    {
        var concepto = new ConceptoPresupuesto
        {
            ProyectoId = proyectoId,
            Clave = ClaveConcepto,
            Descripcion = DescripcionConcepto,
            EsAgrupador = false,
            Nivel = 1,
            Orden = 1,
            Unidad = "m3",
            ColumnasPersonalizadasJSON = string.Empty,
            Notas = string.Empty,
            Cantidad = CantidadConcepto,
            CostoDirectoUnitario = CostoMatrizA,
            CostoDirectoTotal = CantidadConcepto * CostoMatrizA,
            PrecioUnitario = CostoMatrizA,
            ImporteTotal = CantidadConcepto * CostoMatrizA,
            FechaModificacion = new DateTime(2026, 1, 1),
        };
        ctx.ConceptosPresupuesto.Add(concepto);
        ctx.SaveChanges();
        return concepto;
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
        foreach (FormSeleccionarAPU dialogo in _dialogos.ToList())
        {
            try
            {
                if (!dialogo.IsDisposed)
                    dialogo.Close();
            }
            catch (ObjectDisposedException)
            {
            }

            try
            {
                dialogo.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }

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
