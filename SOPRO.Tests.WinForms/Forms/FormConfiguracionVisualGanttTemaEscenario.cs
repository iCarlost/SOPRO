using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;
using SOPRO.WinForms.Models;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Escenario del tema de <see cref="FormConfiguracionVisualGantt"/> (issue
/// #257). Construye el diálogo REAL con un <see cref="GanttVisualSettings"/> de
/// valores personalizados y distintivos (familia/estilo de fuente y los cinco
/// colores de importe/barra) y expone el árbol de controles, los ajustes
/// devueltos por el formulario y las instantáneas de estructura/contrato.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c> y alias).
/// Si la lane de producto todavía no la expone, los tests fallan con un mensaje
/// explícito; nunca se simula el tema ni se marca Inconclusive. No se llama a
/// <c>Show</c>/<c>ShowDialog</c> ni se hace clic en ningún botón: los botones
/// de fuente/color abren diálogos modales nativos.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo en
/// <see cref="Dispose"/> y en el constructor fallido.
/// </summary>
internal sealed class FormConfiguracionVisualGanttTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaConfiguracionVisualGantt",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    // El nombre del campo de la clave del evento Paint cambió entre .NET
    // Framework (EventPaint) y WinForms moderno (s_eventPaint). Se buscan los
    // nombres conocidos y, como respaldo, cualquier clave estática de objeto
    // cuyo nombre mencione Paint.
    private static readonly FieldInfo? CampoEventPaint = BuscarCampoEventPaint();

    private static readonly PropertyInfo? PropiedadEvents =
        typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic);

    private static FieldInfo? BuscarCampoEventPaint()
    {
        foreach (string nombre in new[] { "EventPaint", "s_eventPaint", "s_paintEvent", "PaintEvent" })
        {
            FieldInfo? campo = typeof(Control).GetField(
                nombre, BindingFlags.Static | BindingFlags.NonPublic);
            if (campo is not null)
                return campo;
        }

        return typeof(Control)
            .GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            .FirstOrDefault(campo =>
                campo.FieldType == typeof(object)
                && campo.Name.Contains("Paint", StringComparison.OrdinalIgnoreCase));
    }

    private readonly SoproTemaPreset _presetPrevio;

    public FormConfiguracionVisualGanttTemaEscenario(SoproTemaPreset preset)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Ajustes = CrearAjustesPersonalizados();
            Form = new FormConfiguracionVisualGantt(Ajustes);

            // Sin Show/ShowDialog: se crea el handle para que el layout resuelva
            // exactamente como en producción.
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();
        }
        catch
        {
            try
            {
                if (Form is { IsDisposed: false })
                    Form.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public FormConfiguracionVisualGantt Form { get; } = null!;

    /// <summary>
    /// Ajustes personalizados entregados al constructor. El formulario debe
    /// clonarlos; este objeto es la referencia de "no mutar la entrada".
    /// </summary>
    public GanttVisualSettings Ajustes { get; } = null!;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormConfiguracionVisualGantt debe exponer AplicarTema() (costura de tema " +
                "del producto); sin ella el tema no puede validarse.");
        }
    }

    /// <summary>Reaplica el tema dos veces por el seam real del producto.</summary>
    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public void AplicarTema()
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormConfiguracionVisualGantt debe exponer AplicarTema() (costura de tema " +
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

    // ═════════════════════════ Acceso al árbol real ═════════════════════════

    public Button BtnFuente => Campo<Button>("_btnFuente");
    public Button BtnTexto => Campo<Button>("_btnTexto");
    public Button BtnContorno => Campo<Button>("_btnContorno");
    public Button BtnBarraNormal => Campo<Button>("_btnBarraNormal");
    public Button BtnBarraCritica => Campo<Button>("_btnBarraCritica");
    public Button BtnBarraResumen => Campo<Button>("_btnBarraResumen");
    public Button BtnAceptar => Campo<Button>("_btnAceptar");
    public Button BtnCancelar => Campo<Button>("_btnCancelar");
    public Button BtnRestablecer => Campo<Button>("_btnRestablecer");
    public Label LblFuenteValor => Campo<Label>("_lblFuenteValor");
    public Panel Preview => Campo<Panel>("_previewPanel");

    public IReadOnlyList<Label> Rotulos => TodasLasEtiquetas(Form)
        .OrderBy(etiqueta => etiqueta.Text, StringComparer.Ordinal)
        .ToArray();

    /// <summary>
    /// Muestras de color personalizado: el tema NUNCA debe pisar su ForeColor,
    /// que es el valor real de los ajustes que el usuario edita.
    /// </summary>
    public IReadOnlyList<(string Nombre, Button Boton, Color Esperado)> Muestras => new[]
    {
        (nameof(BtnTexto), BtnTexto, Ajustes.TextColor),
        (nameof(BtnContorno), BtnContorno, Ajustes.OutlineColor),
        (nameof(BtnBarraNormal), BtnBarraNormal, Ajustes.NormalBarColor),
        (nameof(BtnBarraCritica), BtnBarraCritica, Ajustes.CriticalBarColor),
        (nameof(BtnBarraResumen), BtnBarraResumen, Ajustes.SummaryBarColor),
    };

    public GanttVisualSettings Settings => Form.Settings;

    public int PaintHandlersPreview => ContarHandlersPaint(Preview);

    /// <summary>
    /// Firma de los manejadores de Paint de la vista previa: prueba que el
    /// tema no reemplaza el pintado original por otro con el mismo conteo.
    /// </summary>
    public string FirmaPaintPreview => FirmarHandlersPaint(Preview);

    // ═════════════════════════ Instantáneas ═════════════════════════

    /// <summary>
    /// Contrato visual: superficies, tintas y relieve de los controles que el
    /// tema posee, más el ForeColor de las muestras personalizadas y el blanco
    /// exacto de la vista previa.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var lineas = new List<string>
        {
            $"form|back={Argb(Form.BackColor)}|font={FirmaFuente(Form.Font)}",
        };

        foreach (Label rotulo in Rotulos)
        {
            lineas.Add(
                $"label|text={Texto(rotulo.Text)}|fore={Argb(rotulo.ForeColor)}" +
                $"|back={Argb(rotulo.BackColor)}");
        }

        foreach (Button boton in new[]
                 {
                     BtnAceptar, BtnCancelar, BtnRestablecer, BtnFuente,
                     BtnTexto, BtnContorno, BtnBarraNormal, BtnBarraCritica, BtnBarraResumen,
                 })
        {
            lineas.Add(
                $"button|{boton.Text}|fore={Argb(boton.ForeColor)}|back={Argb(boton.BackColor)}" +
                $"|flat={boton.FlatStyle}|visual={boton.UseVisualStyleBackColor}" +
                $"|border={boton.FlatAppearance.BorderSize.ToString(CultureInfo.InvariantCulture)}" +
                $"|borderColor={Argb(boton.FlatAppearance.BorderColor)}" +
                $"|hover={Argb(boton.FlatAppearance.MouseOverBackColor)}" +
                $"|down={Argb(boton.FlatAppearance.MouseDownBackColor)}");
        }

        lineas.Add(
            $"preview|back={Argb(Preview.BackColor)}|border={Preview.BorderStyle}" +
            $"|fore={Argb(Preview.ForeColor)}");

        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría/identidad del formulario,
    /// y por cada control texto, fuente, bounds, visible, enabled, AutoSize,
    /// padre, orden z y propiedades de layout. No incluye colores ni relieve.
    /// </summary>
    public string CapturarEstructura()
    {
        var lineas = new List<string>
        {
            $"form|text={Texto(Form.Text)}|size={SizeTexto(Form.Size)}" +
            $"|client={SizeTexto(Form.ClientSize)}" +
            $"|min={SizeTexto(Form.MinimumSize)}|max={SizeTexto(Form.MaximumSize)}" +
            $"|autoscale={Form.AutoScaleMode}|dims={SizeFTexto(Form.AutoScaleDimensions)}" +
            $"|padding={PaddingTexto(Form.Padding)}|margin={PaddingTexto(Form.Margin)}" +
            $"|border={Form.FormBorderStyle}|start={Form.StartPosition}|state={Form.WindowState}" +
            $"|maximize={Form.MaximizeBox}|minimize={Form.MinimizeBox}|controlbox={Form.ControlBox}" +
            $"|taskbar={Form.ShowInTaskbar}|topmost={Form.TopMost}|keypreview={Form.KeyPreview}" +
            $"|font={FirmaFuente(Form.Font)}|enabled={Form.Enabled}|visible={Form.Visible}" +
            $"|dialog={Form.DialogResult}" +
            $"|accept={(Form.AcceptButton as Control)?.Text ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Text ?? "<null>"}",
        };

        CapturarControles(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>Todos los valores personalizados y la fuente que produce.</summary>
    public string CapturarAjustes()
        => CapturarAjustes(Ajustes);

    public string CapturarAjustesDelFormulario()
        => CapturarAjustes(Form.Settings);

    public static string CapturarAjustes(GanttVisualSettings ajustes)
    {
        using Font fuente = ajustes.CreateFinancialTextFont(8f);
        return $"familia={ajustes.FontFamilyName}|estilo={ajustes.FontStyle}" +
               $"|texto={Argb(ajustes.TextColor)}|contorno={Argb(ajustes.OutlineColor)}" +
               $"|normal={Argb(ajustes.NormalBarColor)}|critica={Argb(ajustes.CriticalBarColor)}" +
               $"|resumen={Argb(ajustes.SummaryBarColor)}|fuente={FirmaFuente(fuente)}";
    }

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form =>
                $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    // ═════════════════════════ Infraestructura de aserción ═════════════════════════

    public static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    public static double Contraste(Color frente, Color fondo)
    {
        double la = Luminancia(frente);
        double lb = Luminancia(fondo);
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

    public static bool EsTokenDeTexto(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink.ToArgb()
           || color.ToArgb() == paleta.Ink2.ToArgb()
           || color.ToArgb() == paleta.Muted.ToArgb();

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
        }
    }

    // ═════════════════════════ Helpers privados ═════════════════════════

    private static GanttVisualSettings CrearAjustesPersonalizados() => new()
    {
        FontFamilyName = "Times New Roman",
        FontStyle = FontStyle.Bold | FontStyle.Italic,
        TextColor = Color.FromArgb(0x11, 0x22, 0x33),
        OutlineColor = Color.FromArgb(0x44, 0x55, 0x66),
        NormalBarColor = Color.FromArgb(0x77, 0x88, 0x99),
        CriticalBarColor = Color.FromArgb(0xAA, 0xBB, 0xCC),
        SummaryBarColor = Color.FromArgb(0xDD, 0xEE, 0xFF),
    };

    private T Campo<T>(string nombre) where T : class
    {
        FieldInfo? campo = typeof(FormConfiguracionVisualGantt).GetField(
            nombre,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        if (campo?.GetValue(Form) is T valor)
            return valor;

        throw new AssertFailedException(
            $"No existe el campo '{nombre}' de tipo {typeof(T).Name} en " +
            $"{nameof(FormConfiguracionVisualGantt)}.");
    }

    private static IEnumerable<Label> TodasLasEtiquetas(Control padre)
    {
        foreach (Control hijo in padre.Controls)
        {
            if (hijo is Label etiqueta)
                yield return etiqueta;

            foreach (Label anidada in TodasLasEtiquetas(hijo))
                yield return anidada;
        }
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
                $"|parent={padre.GetType().Name}:{Texto(padre.Name)}" +
                $"|index={padre.Controls.GetChildIndex(hijo)}" +
                $"|text={Texto(hijo.Text)}|font={FirmaFuente(hijo.Font)}" +
                $"|bounds={BoundsTexto(hijo.Bounds)}|client={SizeTexto(hijo.ClientSize)}" +
                $"|min={SizeTexto(hijo.MinimumSize)}|max={SizeTexto(hijo.MaximumSize)}" +
                $"|margin={PaddingTexto(hijo.Margin)}|padding={PaddingTexto(hijo.Padding)}" +
                $"|dock={hijo.Dock}|anchor={hijo.Anchor}" +
                $"|visible={hijo.Visible}|enabled={hijo.Enabled}|autosize={hijo.AutoSize}" +
                $"|tab={hijo.TabIndex}|tabstop={hijo.TabStop}");

            CapturarControles(hijo, rutaHija, lineas);
        }
    }

    private static int ContarHandlersPaint(Control control)
        => ObtenerHandlersPaint(control)?.GetInvocationList().Length ?? 0;

    private static string FirmarHandlersPaint(Control control)
        => ObtenerHandlersPaint(control) is { } handler
            ? string.Join(
                "|",
                handler.GetInvocationList()
                    .Select(d => $"{d.Method.DeclaringType?.FullName}.{d.Method.Name}")
                    .OrderBy(firma => firma, StringComparer.Ordinal))
            : string.Empty;

    private static Delegate? ObtenerHandlersPaint(Control control)
    {
        if (CampoEventPaint is null || PropiedadEvents is null)
            return null;

        object? clave = CampoEventPaint.GetValue(null);
        if (clave is null)
            return null;

        if (PropiedadEvents.GetValue(control) is not EventHandlerList lista)
            return null;

        return lista[clave] as Delegate;
    }

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormConfiguracionVisualGantt)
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

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    private static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }
}
