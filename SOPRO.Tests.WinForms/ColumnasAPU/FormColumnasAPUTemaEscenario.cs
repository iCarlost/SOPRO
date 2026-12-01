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
using System.Windows.Forms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.ColumnasAPU;

/// <summary>
/// Escenario compartido de los tests de tema de <see cref="FormColumnasAPU"/>
/// (issue #239): proyecto SQLite temporal con las ocho tablas de columnas
/// sembradas (<c>OrigenDetalle</c> incluido en Matrices y Herramientas), una
/// fila visible con fondo/fuente propios, una visible en blanco/negro, una
/// oculta con color propio (fila semántica gris) y una columna sobre la que se
/// ejecuta una edición real.
///
/// El tema se invoca por reflexión sobre la costura real del producto
/// (<c>AplicarTema</c> y alias). Si la costura no existe el test que la necesita
/// falla explícitamente, nunca se simula ni se marca Inconclusive.
///
/// Cada instancia se construye con todas las tablas sembradas, de modo que el
/// constructor del formulario no escriba: el espía de <see cref="DbContext.SavedChanges"/>
/// mide exclusivamente lo que hacen el constructor, el tema, la selección y la
/// recarga. Restaura la paleta global del proceso al liberar.
/// </summary>
internal sealed class FormColumnasAPUTemaEscenario : IDisposable
{
    public const string CustomFondoHex = "#1E3A5F";
    public const string CustomTextoHex = "#FFCC00";
    public const string CustomFuente = "Consolas";
    public const float CustomTamano = 14f;

    public const string OcultaFondoHex = "#EEDDCC";
    public const string OcultaTextoHex = "#123456";
    public const string OcultaFuente = "Verdana";
    public const float OcultaTamano = 11f;

    public const string BlancaFondoHex = "#FFFFFF";
    public const string BlancaTextoHex = "#000000";
    public const string BlancaFuente = "Arial";
    public const float BlancaTamano = 10f;

    public const string PendienteDescripcion = "pendiente-aislado-sin-guardar";

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaColumnas",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
    };

    private static readonly string[] PropiedadesSnapshot =
    {
        "Id", "NombreInterno", "Nombre", "Orden", "AnchoColumna", "Visible",
        "NombreFuente", "TamanoFuente", "ColorFuente", "ColorFondo",
        "Negrita", "Cursiva", "Alineacion", "FechaModificacion",
    };

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private int _saves;

    public FormColumnasAPUTemaEscenario(
        FormColumnasAPU.ModoColumnas modo,
        SoproTemaPreset preset,
        bool sembrarColumnas = true,
        bool construirDialogo = true)
    {
        Modo = modo;
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_columnas_apu_tema_{modo}_{preset}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
        Contexto = new SOPROContext(DbPath);
        Contexto.Database.EnsureDeleted();
        Contexto.Database.EnsureCreated();
        Contexto.SavedChanges += (_, __) => _saves++;

        Proyecto = CrearProyecto(Contexto, $"Proyecto tema columnas APU {modo} {preset}");

        if (sembrarColumnas)
            SembrarTodasLasTablas();

        Contexto.ChangeTracker.Clear();
        ResetSaveCount();

        if (construirDialogo)
            AbrirDialogo();
    }

    public FormColumnasAPU.ModoColumnas Modo { get; }

    public SOPROContext Contexto { get; }

    public Proyecto Proyecto { get; }

    public string DbPath { get; }

    public string Root => _root;

    public FormColumnasAPU Dialogo { get; private set; } = null!;

    public int SaveCount => _saves;

    public int CantidadFilas { get; private set; }

    public string? InternoCustom { get; private set; }

    public string? InternoOculta { get; private set; }

    public string? InternoBlanca { get; private set; }

    public string DescripcionPendienteAnterior { get; private set; } = string.Empty;

    public static bool TemaDisponible => MetodoTema() != null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormColumnasAPU debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");
        }
    }

    public static MethodInfo? MetodoTema()
    {
        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = typeof(FormColumnasAPU)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => string.Equals(m.Name, nombre, StringComparison.Ordinal)
                                     && m.GetParameters().Length == 0);

            if (metodo != null)
                return metodo;
        }

        return null;
    }

    public void AbrirDialogo()
    {
        Dialogo = new FormColumnasAPU(Contexto, Proyecto.Id, Modo);
        Dialogo.Show();
        System.Windows.Forms.Application.DoEvents();
    }

    public void ReabrirDialogo()
    {
        FormColumnasAPU anterior = Dialogo;
        anterior.Dispose();
        AbrirDialogo();
    }

    public void ResetSaveCount() => _saves = 0;

    public void AplicarTema() => AplicarTema(Dialogo);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormColumnasAPU dialogo)
    {
        MethodInfo metodo = MetodoTema()
            ?? throw new AssertFailedException(
                "FormColumnasAPU debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(dialogo, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public DataGridView Grid => Buscar<DataGridView>(Dialogo, "dgvColumnas");

    public SplitContainer Split => Buscar<SplitContainer>(Dialogo, "splitMain");

    public Panel PanelFormato => Buscar<Panel>(Dialogo, "panelFormato");

    public Label LblPreviewEnc => Buscar<Label>(Dialogo, "lblPreviewEnc");

    public Label LblPreviewCon => Buscar<Label>(Dialogo, "lblPreviewCon");

    public Button BtnColorFondo => Buscar<Button>(Dialogo, "btnColorFondo");

    public Button BtnColorTexto => Buscar<Button>(Dialogo, "btnColorTexto");

    public Button BtnColorFondoContenido => Buscar<Button>(Dialogo, "btnColorFondoContenido");

    public Button BtnColorTextoContenido => Buscar<Button>(Dialogo, "btnColorTextoContenido");

    public NumericUpDown NudTamanoContenido => Buscar<NumericUpDown>(Dialogo, "nudTamañoContenido");

    public IReadOnlyList<object> FilasDelModo()
        => Modo switch
        {
            FormColumnasAPU.ModoColumnas.Matrices => Contexto.ColumnasMatriz
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.Materiales => Contexto.ColumnasMaterial
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.ManoObra => Contexto.ColumnasManoObra
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.Herramientas => Contexto.ColumnasHerramienta
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.Maquinaria => Contexto.ColumnasMaquinaria
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.ProgramaObra => Contexto.ColumnasProgramaObra
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.ProgramaInsumos => Contexto.ColumnasProgramaInsumos
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            FormColumnasAPU.ModoColumnas.Financiamiento => Contexto.ColumnasFinanciamiento
                .AsNoTracking().Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden)
                .ToList().Cast<object>().ToList(),
            _ => Array.Empty<object>(),
        };

    public void PrepararPendienteAislado()
    {
        DescripcionPendienteAnterior = LeerDescripcionProyecto();

        Contexto.ChangeTracker.Clear();
        Proyecto proyecto = Contexto.Proyectos.Single(p => p.Id == Proyecto.Id);
        proyecto.Descripcion = PendienteDescripcion;
        Contexto.ChangeTracker.DetectChanges();
    }

    public EntityState EstadoPendiente
    {
        get
        {
            var entrada = Contexto.ChangeTracker.Entries<Proyecto>()
                .SingleOrDefault(e => e.Entity.Id == Proyecto.Id);
            return entrada?.State ?? EntityState.Detached;
        }
    }

    public string? LeerDescripcionProyecto()
    {
        using var lectura = new SOPROContext(DbPath);
        return lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => p.Descripcion)
            .Single();
    }

    public static DataGridViewRow FilaPorInterno(DataGridView grid, string nombreInterno)
        => grid.Rows.Cast<DataGridViewRow>()
            .Single(r => r.Tag is object item
                         && string.Equals(GetInterno(item), nombreInterno, StringComparison.Ordinal));

    public void SeleccionarFila(string nombreInterno)
    {
        DataGridViewRow fila = FilaPorInterno(Grid, nombreInterno);
        Grid.ClearSelection();
        fila.Selected = true;
        System.Windows.Forms.Application.DoEvents();
    }

    public static object TagDeFila(DataGridViewRow fila)
        => fila.Tag ?? throw new InvalidOperationException("La fila no tiene columna asociada.");

    /// <summary>
    /// Estado que el tema NO puede alterar: selección, orden, anchos,
    /// visibilidad, geometría, layout, valores de controles y banderas.
    /// </summary>
    public string CapturarEstadoEstructural()
    {
        FormColumnasAPU form = Dialogo;
        var lineas = new List<string>
        {
            $"form|client={BoundsTexto(new Rectangle(Point.Empty, form.ClientSize))}" +
            $"|min={SizeTexto(form.MinimumSize)}|state={form.WindowState}" +
            $"|border={form.FormBorderStyle}|text={Texto(form.Text)}" +
            $"|start={form.StartPosition}|padding={form.Padding}" +
            $"|cambios={form.CambiosRealizados}",
        };

        SplitContainer split = Split;
        lineas.Add(
            $"split|dist={split.SplitterDistance}|fixed={split.FixedPanel}" +
            $"|isFixed={split.IsSplitterFixed}|orientation={split.Orientation}" +
            $"|panel1={BoundsTexto(split.Panel1.Bounds)}|panel2={BoundsTexto(split.Panel2.Bounds)}" +
            $"|collapsed1={split.Panel1Collapsed}|collapsed2={split.Panel2Collapsed}" +
            $"|min1={split.Panel1MinSize}|min2={split.Panel2MinSize}|width={split.SplitterWidth}");

        lineas.Add($"panelFormato|enabled={PanelFormato.Enabled}");
        CapturarControles(form, "root", lineas);
        CapturarGridEstructural(lineas);

        return string.Join("\n", lineas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Contrato visual completo (colores, fuentes, estados y valores de
    /// presentación) para probar idempotencia. Incluye swatches y las dos
    /// vistas previas literales del formato de usuario.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Dialogo, "form", valores);
        CapturarVisuales(Dialogo, "root", valores);
        CapturarVisualGrid(valores);
        CapturarVisualFormato(valores);
        return string.Join("\n", valores.Select(p => $"{p.Key}={p.Value}"));
    }

    public string CapturarModeloColumnas()
    {
        var filas = Grid.Rows.Cast<DataGridViewRow>()
            .Where(r => r.Tag != null)
            .Select(r => Snapshot(r.Tag!))
            .ToList();

        return JsonSerializer.Serialize(filas);
    }

    /// <summary>
    /// Snapshot lógico de la base: proyecto y las ocho tablas de columnas. Se
    /// lee con un contexto NUEVO y sin tracking.
    /// </summary>
    public string CapturarBase()
    {
        using var lectura = new SOPROContext(DbPath);

        var proyecto = lectura.Proyectos.AsNoTracking()
            .Where(p => p.Id == Proyecto.Id)
            .Select(p => new { p.Id, p.Nombre, p.Descripcion, p.Ubicacion })
            .Single();

        var payload = new
        {
            Proyecto = proyecto,
            Matriz = Snapshot(lectura.ColumnasMatriz.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            Material = Snapshot(lectura.ColumnasMaterial.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            ManoObra = Snapshot(lectura.ColumnasManoObra.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            Herramienta = Snapshot(lectura.ColumnasHerramienta.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            Maquinaria = Snapshot(lectura.ColumnasMaquinaria.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            ProgramaObra = Snapshot(lectura.ColumnasProgramaObra.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            ProgramaInsumos = Snapshot(lectura.ColumnasProgramaInsumos.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
            Financiamiento = Snapshot(lectura.ColumnasFinanciamiento.AsNoTracking()
                .Where(c => c.ProyectoId == Proyecto.Id).ToList()),
        };

        return JsonSerializer.Serialize(payload);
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

    // ═════════════════════════ Siembra e infraestructura ═════════════════════════

    private void SembrarTodasLasTablas()
    {
        ColumnasMatrizHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasMaterialHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasManoObraHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasHerramientaHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasMaquinariaHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasProgramaObraHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);
        ColumnasFinanciamientoHelper.CrearColumnasPredeterminadas(Contexto, Proyecto.Id);

        // ProgramaInsumos no crea defaults persistidos por diseño; el escenario
        // necesita filas para probar selección/tema en ese modo.
        Contexto.ColumnasProgramaInsumos.AddRange(
            new ColumnaProgramaInsumos
            {
                ProyectoId = Proyecto.Id, Nombre = "Insumo", NombreInterno = "colCustomInsumos",
                Orden = 1, AnchoColumna = 140, Visible = true,
            },
            new ColumnaProgramaInsumos
            {
                ProyectoId = Proyecto.Id, Nombre = "Tipo", NombreInterno = "colOcultaInsumos",
                Orden = 2, AnchoColumna = 90, Visible = true,
            },
            new ColumnaProgramaInsumos
            {
                ProyectoId = Proyecto.Id, Nombre = "Unidad", NombreInterno = "colBlancaInsumos",
                Orden = 3, AnchoColumna = 80, Visible = true,
            });
        Contexto.SaveChanges();

        EstilizarPrimerasTres(Contexto.ColumnasMatriz
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasMaterial
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasManoObra
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasHerramienta
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasMaquinaria
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasProgramaObra
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasProgramaInsumos
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());
        EstilizarPrimerasTres(Contexto.ColumnasFinanciamiento
            .Where(c => c.ProyectoId == Proyecto.Id).OrderBy(c => c.Orden).Take(3).ToList());

        Contexto.SaveChanges();

        IReadOnlyList<object> filas = FilasDelModo();
        CantidadFilas = filas.Count;
        InternoCustom = GetInterno(filas[0]);
        InternoOculta = GetInterno(filas[1]);
        InternoBlanca = GetInterno(filas[2]);
    }

    private static void EstilizarPrimerasTres<T>(IReadOnlyList<T> filas) where T : class
    {
        if (filas.Count < 3)
        {
            throw new InvalidOperationException(
                $"El escenario requiere al menos 3 filas sembradas; llegaron {filas.Count}.");
        }

        AplicarEstilo(filas[0], visible: true, CustomFondoHex, CustomTextoHex, CustomFuente, (int)CustomTamano, negrita: true);
        AplicarEstilo(filas[1], visible: false, OcultaFondoHex, OcultaTextoHex, OcultaFuente, (int)OcultaTamano, negrita: false);
        AplicarEstilo(filas[2], visible: true, BlancaFondoHex, BlancaTextoHex, BlancaFuente, (int)BlancaTamano, negrita: false);
    }

    private static void AplicarEstilo(
        object entidad,
        bool visible,
        string fondo,
        string texto,
        string fuente,
        int tamano,
        bool negrita)
    {
        Type tipo = entidad.GetType();
        tipo.GetProperty("Visible")!.SetValue(entidad, visible);
        tipo.GetProperty("ColorFondo")!.SetValue(entidad, fondo);
        tipo.GetProperty("ColorFuente")!.SetValue(entidad, texto);
        tipo.GetProperty("NombreFuente")!.SetValue(entidad, fuente);
        tipo.GetProperty("TamanoFuente")!.SetValue(entidad, tamano);
        tipo.GetProperty("Negrita")!.SetValue(entidad, negrita);
        tipo.GetProperty("Cursiva")!.SetValue(entidad, false);
        tipo.GetProperty("Alineacion")!.SetValue(entidad, AlineacionColumna.Centro);
        tipo.GetProperty("FechaModificacion")!.SetValue(entidad, new DateTime(2026, 1, 1));
    }

    public static string InternoDe(object item)
        => item.GetType().GetProperty("NombreInterno")!.GetValue(item) as string ?? string.Empty;

    private static string GetInterno(object item) => InternoDe(item);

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

    private void CapturarGridEstructural(ICollection<string> lineas)
    {
        DataGridView grid = Grid;

        lineas.Add(
            $"grid|selection={grid.SelectionMode}|multi={grid.MultiSelect}" +
            $"|readonly={grid.ReadOnly}|enabled={grid.Enabled}" +
            $"|allowAdd={grid.AllowUserToAddRows}|allowDelete={grid.AllowUserToDeleteRows}" +
            $"|rowHeaders={grid.RowHeadersVisible}|columns={grid.Columns.Count}|rows={grid.Rows.Count}");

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
            object item = TagDeFila(fila);
            lineas.Add(
                $"grid.row|{fila.Index}|intern={GetInterno(item)}" +
                $"|id={item.GetType().GetProperty("Id")!.GetValue(item)}" +
                $"|selected={fila.Selected}|visible={fila.Visible}|height={fila.Height}" +
                $"|cells={string.Join(";", fila.Cells.Cast<DataGridViewCell>().Select(celda => Texto(celda.Value?.ToString())))}");
        }

        lineas.Add($"grid.selection|rows={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index))}");
        lineas.Add(
            $"grid.current|row={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|col={grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|column={grid.CurrentCell?.OwningColumn?.Name ?? "<null>"}");
    }

    private void CapturarVisuales(Control padre, string ruta, IDictionary<string, string> valores)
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

    private static void CapturarVisual(Control control, string clave, IDictionary<string, string> valores)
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
            string interno = GetInterno(TagDeFila(fila));
            valores[$"grid.row.{interno}.back"] = Argb(fila.DefaultCellStyle.BackColor);
            valores[$"grid.row.{interno}.fore"] = Argb(fila.DefaultCellStyle.ForeColor);
            valores[$"grid.row.{interno}.font"] = FirmaFuente(fila.DefaultCellStyle.Font) ?? string.Empty;
        }
    }

    private void CapturarVisualFormato(IDictionary<string, string> valores)
    {
        valores["preview.enc.back"] = Argb(LblPreviewEnc.BackColor);
        valores["preview.enc.fore"] = Argb(LblPreviewEnc.ForeColor);
        valores["preview.enc.font"] = FirmaFuente(LblPreviewEnc.Font) ?? string.Empty;
        valores["preview.enc.text"] = Texto(LblPreviewEnc.Text);
        valores["preview.con.back"] = Argb(LblPreviewCon.BackColor);
        valores["preview.con.fore"] = Argb(LblPreviewCon.ForeColor);
        valores["preview.con.font"] = FirmaFuente(LblPreviewCon.Font) ?? string.Empty;
        valores["preview.con.text"] = Texto(LblPreviewCon.Text);

        valores["swatch.fondo"] = Argb(BtnColorFondo.BackColor);
        valores["swatch.fondo.fore"] = Argb(BtnColorFondo.ForeColor);
        valores["swatch.texto"] = Argb(BtnColorTexto.BackColor);
        valores["swatch.texto.fore"] = Argb(BtnColorTexto.ForeColor);
        valores["swatch.fondo.contenido"] = Argb(BtnColorFondoContenido.BackColor);
        valores["swatch.fondo.contenido.fore"] = Argb(BtnColorFondoContenido.ForeColor);
        valores["swatch.texto.contenido"] = Argb(BtnColorTextoContenido.BackColor);
        valores["swatch.texto.contenido.fore"] = Argb(BtnColorTextoContenido.ForeColor);
    }

    private static List<Dictionary<string, string?>> Snapshot<T>(IEnumerable<T> filas) where T : class
        => filas
            .OrderBy(f => (int)f.GetType().GetProperty("Id")!.GetValue(f)!)
            .Select(Snapshot)
            .ToList();

    private static Dictionary<string, string?> Snapshot(object entidad)
        => PropiedadesSnapshot.ToDictionary(
            p => p,
            p => Convertir(entidad.GetType().GetProperty(p)!.GetValue(entidad)));

    private static string? Convertir(object? valor)
        => valor switch
        {
            null => null,
            DateTime fecha => fecha.ToString("O", CultureInfo.InvariantCulture),
            IFormattable formateable => formateable.ToString(null, CultureInfo.InvariantCulture),
            _ => valor.ToString(),
        };

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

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
}
