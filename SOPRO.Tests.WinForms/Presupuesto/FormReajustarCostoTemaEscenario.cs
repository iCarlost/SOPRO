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
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Services;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormReajustarCosto"/>
/// (issue #249). Construye el diálogo REAL con los dos contextos de producto
/// (concepto hoja y agrupador), sin base de datos, sin persistencia y sin
/// mostrar la ventana. La cultura se fija sólo durante el constructor para
/// poder validar el texto de <c>Monto actual</c> con formato cultural, y se
/// restaura de inmediato.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c> y alias).
/// Si la lane de producto no la expone, el test falla con un mensaje explícito;
/// nunca se simula el tema.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar y elimina su directorio temporal.
/// </summary>
internal sealed class FormReajustarCostoTemaEscenario : IDisposable
{
    public const string TituloHoja = "Reajustar costo";
    public const string TituloAgrupador = "Reajustar costo de agrupador";

    public const string ContextoHoja =
        "Concepto: Muro de block de 15x20x40 cm \n" +
        "Se reajustará la matriz por rendimiento/cantidad para acercar el P.U. del concepto al monto objetivo. " +
        "La cantidad del concepto en presupuesto no se modificará.";

    public const string ContextoAgrupador =
        "Agrupador: Estructura \n" +
        "Se reajustarán recursivamente los conceptos descendientes por rendimiento/cantidad dentro de sus matrices. " +
        "La cantidad de los conceptos en presupuesto no se modificará.";

    /// <summary>
    /// Cultura con separadores y símbolo distintos a la invariante: así el
    /// texto de <c>Monto actual</c> demuestra que se congeló con la cultura
    /// activa al construir y que el tema no lo reformatea.
    /// </summary>
    public static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");

    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaReajustarCosto",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;

    public FormReajustarCostoTemaEscenario(
        SoproTemaPreset preset,
        bool agrupador,
        decimal actual)
    {
        EsAgrupador = agrupador;
        Actual = actual;
        Titulo = agrupador ? TituloAgrupador : TituloHoja;
        ContextoTexto = agrupador ? ContextoAgrupador : ContextoHoja;
        TextoActualEsperado = $"Monto actual: {actual.ToString("C2", Cultura)}";

        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_reajustar_costo_tema_{PresetTexto(preset)}_{(agrupador ? "agrupador" : "hoja")}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        SoproTheme.InitializePalette(preset);

        CultureInfo culturaPrevia = CultureInfo.CurrentCulture;
        CultureInfo culturaUiPrevia = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = Cultura;
            CultureInfo.CurrentUICulture = Cultura;

            Form = new FormReajustarCosto(Titulo, actual, ContextoTexto);

            // Sin Show/ShowDialog: se crea el handle para que layout y enlace
            // de controles nativos se resuelvan como en producción.
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            LimpiarDirectorio();
            throw;
        }
        finally
        {
            CultureInfo.CurrentCulture = culturaPrevia;
            CultureInfo.CurrentUICulture = culturaUiPrevia;
        }
    }

    public FormReajustarCosto Form { get; } = null!;

    public bool EsAgrupador { get; }

    public decimal Actual { get; }

    public string Titulo { get; }

    public string ContextoTexto { get; }

    public string TextoActualEsperado { get; }

    public string Root => _root;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormReajustarCosto debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormReajustarCosto form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormReajustarCosto debe exponer AplicarTema() (costura de tema del " +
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

    // ═════════════════════════ Controles del diálogo ═════════════════════════

    private IEnumerable<Label> Etiquetas => Form.Controls.OfType<Label>();

    public Label RotuloContexto => Etiquetas.Single(etiqueta =>
        string.Equals(etiqueta.Text, ContextoTexto, StringComparison.Ordinal));

    public Label MontoActual => Etiquetas.Single(etiqueta =>
        etiqueta.Text.StartsWith("Monto actual:", StringComparison.Ordinal));

    public Label MontoObjetivo => Etiquetas.Single(etiqueta =>
        string.Equals(etiqueta.Text, "Monto objetivo:", StringComparison.Ordinal));

    public GroupBox GrupoRubros => Form.Controls.OfType<GroupBox>().Single();

    public NumericUpDown Objetivo => Form.Controls.OfType<NumericUpDown>().Single();

    public IEnumerable<CheckBox> Casillas => GrupoRubros.Controls.OfType<CheckBox>();

    public CheckBox CasillaManoObra => Casillas.Single(casilla =>
        string.Equals(casilla.Text, "Mano de obra", StringComparison.Ordinal));

    public CheckBox CasillaMateriales => Casillas.Single(casilla =>
        string.Equals(casilla.Text, "Materiales", StringComparison.Ordinal));

    public CheckBox CasillaMaquinaria => Casillas.Single(casilla =>
        string.Equals(casilla.Text, "Maquinaria", StringComparison.Ordinal));

    public CheckBox CasillaHerramienta => Casillas.Single(casilla =>
        string.Equals(casilla.Text, "Herramienta", StringComparison.Ordinal));

    private IEnumerable<Button> Botones => Form.Controls.OfType<Button>();

    public Button BtnAplicar => Botones.Single(boton =>
        string.Equals(boton.Text, "Aplicar", StringComparison.Ordinal));

    public Button BtnCancelar => Botones.Single(boton =>
        string.Equals(boton.Text, "Cancelar", StringComparison.Ordinal));

    public int ContarControles() => ContarControles(Form);

    private static int ContarControles(Control padre)
        => padre.Controls.Cast<Control>().Sum(hijo => 1 + ContarControles(hijo));

    // ═════════════════════════ Capturas de estado ═════════════════════════

    /// <summary>
    /// Contrato visual completo (colores, fuentes, textos y estado nativo de
    /// cada control) para probar idempotencia. No incluye geometría: eso lo
    /// cubre <see cref="CapturarEstructura"/>.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var lineas = new List<string>
        {
            $"form|type={Form.GetType().FullName}|back={Argb(Form.BackColor)}" +
            $"|fore={Argb(Form.ForeColor)}|font={FirmaFuente(Form.Font)}" +
            $"|text={Texto(Form.Text)}|dialog={Form.DialogResult}",
        };

        CapturarContratoVisual(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Snapshot estructural: geometría, márgenes, docking/anclas, orden,
    /// TabIndex/TabStop, visibilidad/estado, textos, fuentes, número de
    /// controles, referencias AcceptButton/CancelButton y estados funcionales
    /// (Checked, Value, DialogResult). El tema no puede alterar nada de esto.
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
            $"|accept={(Form.AcceptButton as Control)?.Text ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Text ?? "<null>"}" +
            $"|accept_aplicar={ReferenceEquals(Form.AcceptButton, BtnAplicar)}" +
            $"|cancel_cancelar={ReferenceEquals(Form.CancelButton, BtnCancelar)}" +
            $"|labels={Form.Controls.OfType<Label>().Count()}" +
            $"|groups={Form.Controls.OfType<GroupBox>().Count()}" +
            $"|numeric={Form.Controls.OfType<NumericUpDown>().Count()}" +
            $"|buttons={Form.Controls.OfType<Button>().Count()}" +
            $"|checks={Casillas.Count()}|total={ContarControles()}",
        };

        CapturarEstructura(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estado funcional que el tema nunca debe tocar: objetivo, alcances,
    /// casillas, texto cultural del monto actual, DialogResult del formulario
    /// (None), de Aplicar (None) y de Cancelar (Cancel, asignado por
    /// <c>Form.CancelButton</c>), y las referencias de aceptar/cancelar.
    /// </summary>
    public string CapturarEstadoFuncional()
    {
        return JsonSerializer.Serialize(new
        {
            TargetAmount = Form.TargetAmount,
            SelectedScopes = Form.SelectedScopes.ToString(),
            ManoObra = CasillaManoObra.Checked,
            Materiales = CasillaMateriales.Checked,
            Maquinaria = CasillaMaquinaria.Checked,
            Herramienta = CasillaHerramienta.Checked,
            MontoActual = MontoActual.Text,
            FormDialogResult = Form.DialogResult.ToString(),
            AplicarDialogResult = BtnAplicar.DialogResult.ToString(),
            CancelarDialogResult = BtnCancelar.DialogResult.ToString(),
            AcceptEsAplicar = ReferenceEquals(Form.AcceptButton, BtnAplicar),
            CancelEsCancelar = ReferenceEquals(Form.CancelButton, BtnCancelar),
            Objetivo = new
            {
                Objetivo.Value,
                Objetivo.Minimum,
                Objetivo.Maximum,
                Objetivo.DecimalPlaces,
                Objetivo.ThousandsSeparator,
                Objetivo.ReadOnly,
            },
        });
    }

    public List<string> CapturarArchivos()
        => Directory.Exists(_root)
            ? Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
                .Select(ruta => $"{Path.GetRelativePath(_root, ruta)}|{new FileInfo(ruta).Length}")
                .OrderBy(linea => linea, StringComparer.Ordinal)
                .ToList()
            : new List<string>();

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    public static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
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
        finally
        {
            SoproTheme.InitializePalette(_presetPrevio);
            LimpiarDirectorio();
        }
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static void CapturarContratoVisual(Control padre, string ruta, ICollection<string> lineas)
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
                $"|back={Argb(hijo.BackColor)}|fore={Argb(hijo.ForeColor)}" +
                $"|font={FirmaFuente(hijo.Font)}|text={Texto(hijo.Text)}" +
                $"|flat={(hijo as Button)?.FlatStyle.ToString() ?? string.Empty}" +
                $"|visual={(hijo as Button)?.UseVisualStyleBackColor.ToString() ?? string.Empty}" +
                $"|border={(hijo as Button)?.FlatAppearance.BorderSize.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|borderver={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.BorderColor))}" +
                $"|hover={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.MouseOverBackColor))}" +
                $"|down={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.MouseDownBackColor))}" +
                $"|checked={(hijo as CheckBox)?.Checked.ToString() ?? string.Empty}" +
                $"|checkstate={(hijo as CheckBox)?.CheckState.ToString() ?? string.Empty}" +
                $"|autocheck={(hijo as CheckBox)?.AutoCheck.ToString() ?? string.Empty}" +
                $"|threestate={(hijo as CheckBox)?.ThreeState.ToString() ?? string.Empty}" +
                $"|decimals={(hijo as NumericUpDown)?.DecimalPlaces.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|min={(hijo as NumericUpDown)?.Minimum.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|max={(hijo as NumericUpDown)?.Maximum.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|value={(hijo as NumericUpDown)?.Value.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|thousands={(hijo as NumericUpDown)?.ThousandsSeparator.ToString() ?? string.Empty}" +
                $"|readonly={(hijo as NumericUpDown)?.ReadOnly.ToString() ?? string.Empty}");

            CapturarContratoVisual(hijo, rutaHija, lineas);
        }
    }

    private static void CapturarEstructura(Control padre, string ruta, ICollection<string> lineas)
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
                $"|checked={(hijo as CheckBox)?.Checked.ToString() ?? string.Empty}" +
                $"|checkstate={(hijo as CheckBox)?.CheckState.ToString() ?? string.Empty}" +
                $"|decimals={(hijo as NumericUpDown)?.DecimalPlaces.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|minvalue={(hijo as NumericUpDown)?.Minimum.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|maxvalue={(hijo as NumericUpDown)?.Maximum.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|value={(hijo as NumericUpDown)?.Value.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|thousands={(hijo as NumericUpDown)?.ThousandsSeparator.ToString() ?? string.Empty}");

            CapturarEstructura(hijo, rutaHija, lineas);
        }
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

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormReajustarCosto)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(metodo => metodo.GetParameters().Length == 0
                             && metodo.ReturnType == typeof(void))
            .ToArray();

        foreach (string nombre in NombresMetodoTema)
        {
            MethodInfo? metodo = metodos.FirstOrDefault(m =>
                string.Equals(m.Name, nombre, StringComparison.Ordinal));
            if (metodo is not null)
                return metodo;
        }

        return null;
    }

    private static double Contraste(Color a, Color b)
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

    private void LimpiarDirectorio()
    {
        for (int intento = 0; intento < 5; intento++)
        {
            try
            {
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
