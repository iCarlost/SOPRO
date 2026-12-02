using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Core.Entities;
using SOPRO.Data.Context;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Reportes;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormExportarReporte"/>
/// (issue #245): contexto SQLite temporal y <see cref="Proyecto"/> en memoria.
/// El constructor del diálogo solo guarda contexto/proyecto y arma los
/// controles, de modo que no se crea ni se toca ninguna base: cualquier
/// aparición del archivo durante el tema delata una escritura inesperada.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c> y alias).
/// Si la lane de producto no la expone, el test falla con un mensaje explícito;
/// nunca se simula el tema ni se marca Inconclusive.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar y el directorio temporal se elimina con reintentos.
/// </summary>
internal sealed class FormExportarReporteTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaExportarReporte",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;

    private int _saves;
    private int _saving;
    private int _clicExportar;
    private int _clicCancelar;
    private int _checkedPresupuesto;
    private int _checkedPU;
    private int _load;
    private int _shown;
    private int _closing;
    private int _closed;
    private DialogResult? _dialogResultAlCerrar;

    public FormExportarReporteTemaEscenario(SoproTemaPreset preset, bool exportarPdf)
    {
        ExportarPdf = exportarPdf;
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_exportar_reporte_tema_{PresetTexto(preset)}_{(exportarPdf ? "pdf" : "excel")}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        SoproTheme.InitializePalette(preset);

        try
        {
            DbPath = Path.Combine(_root, "proyecto-temporal.soproproj");
            Contexto = new SOPROContext(DbPath);
            Contexto.SavedChanges += (_, __) => _saves++;
            Contexto.SavingChanges += (_, __) => _saving++;

            Proyecto = CrearProyecto();
            Form = new FormExportarReporte(Contexto, Proyecto, exportarPdf);
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            Contexto?.Dispose();
            LimpiarDirectorio();
            throw;
        }
    }

    public bool ExportarPdf { get; }

    public SOPROContext Contexto { get; private set; } = null!;

    public Proyecto Proyecto { get; private set; } = null!;

    public string DbPath { get; private set; } = string.Empty;

    public FormExportarReporte Form { get; private set; } = null!;

    public string Root => _root;

    public int SaveCount => _saves;

    public int SavingCount => _saving;

    public int EventosClicExportar => _clicExportar;

    public int EventosClicCancelar => _clicCancelar;

    public int EventosCheckedPresupuesto => _checkedPresupuesto;

    public int EventosCheckedPU => _checkedPU;

    public int EventosLoad => _load;

    public int EventosShown => _shown;

    public int EventosFormClosing => _closing;

    public int EventosFormClosed => _closed;

    public DialogResult? DialogResultAlCerrar => _dialogResultAlCerrar;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static MethodInfo? MetodoTema() => SeamAplicarTema;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormExportarReporte debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");
        }
    }

    public Label LblTitulo => Buscar<Label>(Form, "lblTitulo");

    public GroupBox GrpTipo => Buscar<GroupBox>(Form, "grpTipo");

    public RadioButton RdoPresupuesto => Buscar<RadioButton>(Form, "rdoPresupuesto");

    public RadioButton RdoPU => Buscar<RadioButton>(Form, "rdoPU");

    public Button BtnExportar => Buscar<Button>(Form, "btnExportar");

    public Button BtnCancelar => Buscar<Button>(Form, "btnCancelar");

    public void Mostrar()
    {
        if (!Form.Visible)
            Form.Show();

        System.Windows.Forms.Application.DoEvents();
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormExportarReporte form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormExportarReporte debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public void SuscribirEspias()
    {
        BtnExportar.Click += (_, __) => _clicExportar++;
        BtnCancelar.Click += (_, __) => _clicCancelar++;
        RdoPresupuesto.CheckedChanged += (_, __) => _checkedPresupuesto++;
        RdoPU.CheckedChanged += (_, __) => _checkedPU++;
        Form.Load += (_, __) => _load++;
        Form.Shown += (_, __) => _shown++;
        Form.FormClosing += (_, __) => _closing++;
        Form.FormClosed += (_, __) =>
        {
            _closed++;
            _dialogResultAlCerrar = Form.DialogResult;
        };
    }

    public void ReiniciarEspias()
    {
        _clicExportar = 0;
        _clicCancelar = 0;
        _checkedPresupuesto = 0;
        _checkedPU = 0;
        _load = 0;
        _shown = 0;
        _closing = 0;
        _closed = 0;
        _dialogResultAlCerrar = null;
    }

    public void PulsarExportar() => BtnExportar.PerformClick();

    public void PulsarCancelar() => BtnCancelar.PerformClick();

    public int ContarControles() => ContarControles(Form);

    public List<string> NombresControles()
    {
        var nombres = new List<string>();
        RecogerNombres(Form, nombres);
        return nombres
            .Where(nombre => !string.IsNullOrEmpty(nombre))
            .OrderBy(nombre => nombre, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría, márgenes, padding,
    /// docking/anclas, orden z, TabIndex/TabStop, Enabled, Visible, textos,
    /// fuentes, DialogResult, Checked y banderas de la ventana.
    /// </summary>
    public string CapturarEstructura()
    {
        var lineas = new List<string>
        {
            $"form|client={SizeTexto(Form.ClientSize)}|size={SizeTexto(Form.Size)}" +
            $"|min={SizeTexto(Form.MinimumSize)}|max={SizeTexto(Form.MaximumSize)}" +
            $"|autoscale={Form.AutoScaleMode}|dims={SizeFTexto(Form.AutoScaleDimensions)}" +
            $"|padding={PaddingTexto(Form.Padding)}|margin={PaddingTexto(Form.Margin)}" +
            $"|border={Form.FormBorderStyle}|start={Form.StartPosition}|state={Form.WindowState}" +
            $"|maximize={Form.MaximizeBox}|minimize={Form.MinimizeBox}|controlbox={Form.ControlBox}" +
            $"|taskbar={Form.ShowInTaskbar}|topmost={Form.TopMost}|keypreview={Form.KeyPreview}" +
            $"|text={Texto(Form.Text)}|enabled={Form.Enabled}|visible={Form.Visible}" +
            $"|dialog={Form.DialogResult}" +
            $"|accept={(Form.AcceptButton as Control)?.Name ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Name ?? "<null>"}",
        };

        CapturarControles(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Contrato visual completo (colores, fuentes, textos, estados y
    /// apariencia plana de botones) para probar idempotencia y que el tema no
    /// pisa textos ni selección.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Form, "form", valores);
        CapturarVisuales(Form, "root", valores);
        return string.Join("\n", valores.Select(par => $"{par.Key}={par.Value}"));
    }

    public List<string> CapturarArchivos()
        => Directory.Exists(_root)
            ? Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
                .Select(ruta => $"{Path.GetRelativePath(_root, ruta)}|{new FileInfo(ruta).Length}")
                .OrderBy(linea => linea, StringComparer.Ordinal)
                .ToList()
            : new List<string>();

    /// <summary>
    /// Ventanas abiertas del proceso. Un tema que llame a Show/ShowDialog o a
    /// un generador que abra ventanas cambia esta lista.
    /// </summary>
    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<System.Windows.Forms.Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    public static bool HayPresupuestoAbierto()
        => System.Windows.Forms.Application.OpenForms
            .OfType<FormPresupuesto>()
            .Any();

    public static T Buscar<T>(Control form, string nombre) where T : Control
    {
        Control? control = form.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
            ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

        return control as T
            ?? throw new AssertFailedException(
                $"El control '{nombre}' es {control.GetType().FullName}, no {typeof(T).FullName}.");
    }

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

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    public static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public void Dispose()
    {
        try
        {
            if (Form is { IsDisposed: false })
                Form.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            Contexto?.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        SoproTheme.InitializePalette(_presetPrevio);
        LimpiarDirectorio();
    }

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormExportarReporte)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(metodo => metodo.GetParameters().Length == 0
                             && metodo.ReturnType == typeof(void))
            .ToArray();

        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(m => string.Equals(m.Name, nombre, StringComparison.Ordinal));
            if (metodo is not null)
                return metodo;
        }

        return null;
    }

    private static void CapturarControles(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            lineas.Add(
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}" +
                $"|index={padre.Controls.GetChildIndex(hijo)}" +
                $"|bounds={BoundsTexto(hijo.Bounds)}|client={SizeTexto(hijo.ClientSize)}" +
                $"|min={SizeTexto(hijo.MinimumSize)}|max={SizeTexto(hijo.MaximumSize)}" +
                $"|margin={PaddingTexto(hijo.Margin)}|padding={PaddingTexto(hijo.Padding)}" +
                $"|dock={hijo.Dock}|anchor={hijo.Anchor}" +
                $"|tab={hijo.TabIndex}|tabstop={hijo.TabStop}" +
                $"|visible={hijo.Visible}|enabled={hijo.Enabled}|autosize={hijo.AutoSize}" +
                $"|text={Texto(hijo.Text)}|font={FirmaFuente(hijo.Font)}" +
                $"|dialog={(hijo as Button)?.DialogResult.ToString() ?? string.Empty}" +
                $"|checked={(hijo as RadioButton)?.Checked.ToString() ?? string.Empty}");

            CapturarControles(hijo, rutaHija, lineas);
        }
    }

    private static void CapturarVisuales(Control padre, string ruta, IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            CapturarVisual(hijo, rutaHija, valores);
            CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarVisual(Control control, string clave, IDictionary<string, string> valores)
    {
        valores[$"{clave}.back"] = Argb(control.BackColor);
        valores[$"{clave}.fore"] = Argb(control.ForeColor);
        valores[$"{clave}.font"] = FirmaFuente(control.Font);
        valores[$"{clave}.text"] = Texto(control.Text);
        valores[$"{clave}.visible"] = control.Visible.ToString();
        valores[$"{clave}.enabled"] = control.Enabled.ToString();
        valores[$"{clave}.flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{Argb(boton.FlatAppearance.BorderColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseDownBackColor)}|" +
              $"{boton.UseVisualStyleBackColor}|{boton.DialogResult}"
            : string.Empty;
        valores[$"{clave}.checked"] = control is RadioButton radio
            ? radio.Checked.ToString()
            : string.Empty;
    }

    private static int ContarControles(Control raiz)
        => raiz.Controls.Cast<Control>().Sum(hijo => 1 + ContarControles(hijo));

    private static void RecogerNombres(Control padre, ICollection<string> nombres)
    {
        foreach (Control hijo in padre.Controls)
        {
            nombres.Add(hijo.Name);
            RecogerNombres(hijo, nombres);
        }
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

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    private static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    private static string PresetTexto(SoproTemaPreset preset) => preset switch
    {
        SoproTemaPreset.Grafito => "grafito",
        SoproTemaPreset.ClaroVerde => "claro-verde",
        _ => "claro-azul",
    };

    private static Proyecto CrearProyecto() => new()
    {
        Id = 1,
        Nombre = "Proyecto tema exportar reporte",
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

    private void LimpiarDirectorio()
    {
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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
