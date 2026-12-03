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
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormEditarTituloReporte"/>
/// (issue #259). Construye el diálogo real con una configuración distintiva
/// (título, fuente, tamaño, negrita/cursiva y color HTML custom) SIN
/// <c>Show()</c>/<c>ShowDialog()</c>, sin pulsar botones y sin abrir ningún
/// <see cref="ColorDialog"/>.
///
/// El diálogo no usa archivos ni base de datos: este escenario no crea ni
/// consulta SQLite. La costura de tema se descubre por reflexión
/// (<c>AplicarTema()</c> de instancia, sin parámetros y sin retorno). Si la
/// lane de producto todavía no la expone, el test falla con un mensaje
/// explícito en vez de quedar verde sin validar nada.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar (o al fallar la construcción).
/// </summary>
internal sealed class FormEditarTituloReporteTemaEscenario : IDisposable
{
    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly SoproTemaPreset _presetPrevio;

    public FormEditarTituloReporteTemaEscenario(SoproTemaPreset preset)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Configuracion = CrearConfiguracion();
            Form = new FormEditarTituloReporte(Configuracion);

            // Sin Show/ShowDialog: sólo se crea el handle y se ejecuta el
            // layout para que los controles reales queden medibles.
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            EnlazarControles();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public ConfiguracionTituloReporte Configuracion { get; }

    public FormEditarTituloReporte Form { get; } = null!;

    public TextBox TxtTitulo { get; private set; } = null!;

    public ComboBox CboFuente { get; private set; } = null!;

    public NumericUpDown NudTamano { get; private set; } = null!;

    public CheckBox ChkNegrita { get; private set; } = null!;

    public CheckBox ChkCursiva { get; private set; } = null!;

    public Button BtnColor { get; private set; } = null!;

    public GroupBox GrpPreview { get; private set; } = null!;

    public Label LblPreview { get; private set; } = null!;

    public Button BtnGuardar { get; private set; } = null!;

    public Button BtnCancelar { get; private set; } = null!;

    public IReadOnlyList<Label> EtiquetasCampo { get; private set; } = Array.Empty<Label>();

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormEditarTituloReporte debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema de #259 no puede validarse.");
        }
    }

    /// <summary>Configuración distintiva compartida por los tres presets.</summary>
    public static ConfiguracionTituloReporte CrearConfiguracion() => new()
    {
        TextoTitulo = "Título distintivo de obra 259",
        NombreFuente = "Consolas",
        TamanoFuente = 21.5f,
        Negrita = true,
        Cursiva = true,
        ColorTexto = "#123456",
    };

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormEditarTituloReporte form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormEditarTituloReporte debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema de #259 no puede validarse.");

        try
        {
            metodo.Invoke(form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    /// <summary>
    /// Contrato visual completo (colores, fuentes y presentación de botones)
    /// para probar que reaplicar el tema es idempotente.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Form, "form", valores);
        CapturarVisuales(Form, "root", valores);
        return string.Join("\n", valores.Select(par => $"{par.Key}={par.Value}"));
    }

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría, márgenes, orden,
    /// textos, fuentes, visibilidad, habilitación, valores/rangos de los
    /// editores, selección del combo, estado de los checkboxes,
    /// <c>DialogResult</c>, <c>AcceptButton</c>/<c>CancelButton</c> y eventos.
    /// </summary>
    public string CapturarEstructura()
    {
        var lineas = new List<string>
        {
            $"form|client={SizeTexto(Form.ClientSize)}|size={SizeTexto(Form.Size)}" +
            $"|min={SizeTexto(Form.MinimumSize)}|max={SizeTexto(Form.MaximumSize)}" +
            $"|autoscale={Form.AutoScaleMode}|border={Form.FormBorderStyle}" +
            $"|start={Form.StartPosition}|state={Form.WindowState}" +
            $"|maximize={Form.MaximizeBox}|minimize={Form.MinimizeBox}" +
            $"|controlbox={Form.ControlBox}|taskbar={Form.ShowInTaskbar}" +
            $"|text={Texto(Form.Text)}|enabled={Form.Enabled}|visible={Form.Visible}" +
            $"|modal={Form.Modal}|dialog={Form.DialogResult}" +
            $"|accept={Texto((Form.AcceptButton as Control)?.Text)}" +
            $"|cancel={Texto((Form.CancelButton as Control)?.Text)}" +
            $"|acceptsame={ReferenceEquals(Form.AcceptButton, BtnGuardar)}" +
            $"|cancelsame={ReferenceEquals(Form.CancelButton, BtnCancelar)}",
        };

        CapturarEstructura(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>Salidas públicas del diálogo antes/después de tematizar.</summary>
    public string CapturarSalidasPublicas()
        => string.Join("|",
            Form.TextoTitulo,
            Form.NombreFuente,
            Form.TamanoFuente.ToString(CultureInfo.InvariantCulture),
            Form.Negrita,
            Form.Cursiva,
            Form.ColorTexto);

    /// <summary>Muestra de color custom: fondo elegido y primer plano legible.</summary>
    public string CapturarSwatchColor()
        => $"{Argb(BtnColor.BackColor)}|{Argb(BtnColor.ForeColor)}|{Texto(BtnColor.Text)}" +
           $"|{BtnColor.Enabled}|{BtnColor.Visible}";

    /// <summary>Vista previa: texto, fuente, color de tinta y alineación elegidos.</summary>
    public string CapturarVistaPrevia()
        => $"{Texto(LblPreview.Text)}|{FirmaFuente(LblPreview.Font)}" +
           $"|{Argb(LblPreview.ForeColor)}|{LblPreview.TextAlign}";

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|" +
                            $"{form.Visible}|{form.IsDisposed}|{form.Modal}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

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

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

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

    private void EnlazarControles()
    {
        List<Control> directos = Form.Controls.Cast<Control>().ToList();

        TxtTitulo = directos.OfType<TextBox>().Single();
        CboFuente = directos.OfType<ComboBox>().Single();
        NudTamano = directos.OfType<NumericUpDown>().Single();
        ChkNegrita = directos.OfType<CheckBox>()
            .Single(check => string.Equals(check.Text, "Negrita", StringComparison.Ordinal));
        ChkCursiva = directos.OfType<CheckBox>()
            .Single(check => string.Equals(check.Text, "Cursiva", StringComparison.Ordinal));
        GrpPreview = directos.OfType<GroupBox>().Single();
        LblPreview = GrpPreview.Controls.OfType<Label>().Single();

        List<Button> botones = directos.OfType<Button>().ToList();
        BtnColor = botones.Single(boton =>
            string.Equals(boton.Text, "Color del texto", StringComparison.Ordinal));
        BtnGuardar = botones.Single(boton =>
            string.Equals(boton.Text, "Guardar", StringComparison.Ordinal));
        BtnCancelar = botones.Single(boton =>
            string.Equals(boton.Text, "Cancelar", StringComparison.Ordinal));

        EtiquetasCampo = new[]
        {
            BuscarEtiqueta(directos, "Título:"),
            BuscarEtiqueta(directos, "Fuente:"),
            BuscarEtiqueta(directos, "Tamaño:"),
        };
    }

    private static Label BuscarEtiqueta(IEnumerable<Control> controles, string texto)
        => controles.OfType<Label>()
            .Single(etiqueta => string.Equals(etiqueta.Text, texto, StringComparison.Ordinal));

    private static MethodInfo? BuscarSeamAplicarTema()
        => typeof(FormEditarTituloReporte)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(metodo =>
                string.Equals(metodo.Name, "AplicarTema", StringComparison.Ordinal)
                && metodo.GetParameters().Length == 0
                && metodo.ReturnType == typeof(void));

    private static void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string rutaHija = $"{ruta}/{RutaControl(padre, hijo)}";
            CapturarVisual(hijo, rutaHija, valores);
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
        valores[$"{clave}.font"] = FirmaFuente(control.Font);

        if (control is Button boton)
        {
            valores[$"{clave}.flat"] =
                $"{boton.FlatStyle}|{boton.UseVisualStyleBackColor}|" +
                $"{boton.FlatAppearance.BorderSize}|{Argb(boton.FlatAppearance.BorderColor)}|" +
                $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
                $"{Argb(boton.FlatAppearance.MouseDownBackColor)}";
        }
        else if (control is ComboBox combo)
        {
            valores[$"{clave}.combo"] = $"{combo.FlatStyle}|{combo.DropDownStyle}";
        }
    }

    private static void CapturarEstructura(
        Control padre,
        string ruta,
        ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string rutaHija = $"{ruta}/{RutaControl(padre, hijo)}";
            var partes = new List<string>
            {
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}",
                $"index={padre.Controls.GetChildIndex(hijo)}",
                $"bounds={BoundsTexto(hijo.Bounds)}",
                $"client={SizeTexto(hijo.ClientSize)}",
                $"min={SizeTexto(hijo.MinimumSize)}",
                $"max={SizeTexto(hijo.MaximumSize)}",
                $"margin={PaddingTexto(hijo.Margin)}",
                $"padding={PaddingTexto(hijo.Padding)}",
                $"dock={hijo.Dock}",
                $"anchor={hijo.Anchor}",
                $"tab={hijo.TabIndex}",
                $"tabstop={hijo.TabStop}",
                $"visible={hijo.Visible}",
                $"enabled={hijo.Enabled}",
                $"autosize={hijo.AutoSize}",
                $"text={Texto(hijo.Text)}",
                $"font={FirmaFuente(hijo.Font)}",
                $"events={EventosTexto(hijo)}",
            };

            switch (hijo)
            {
                case NumericUpDown numerico:
                    partes.Add($"value={numerico.Value.ToString(CultureInfo.InvariantCulture)}");
                    partes.Add($"nudmin={numerico.Minimum.ToString(CultureInfo.InvariantCulture)}");
                    partes.Add($"nudmax={numerico.Maximum.ToString(CultureInfo.InvariantCulture)}");
                    partes.Add($"decimales={numerico.DecimalPlaces}");
                    partes.Add($"incremento={numerico.Increment.ToString(CultureInfo.InvariantCulture)}");
                    break;
                case TextBox caja:
                    partes.Add($"border={caja.BorderStyle}");
                    partes.Add($"multiline={caja.Multiline}");
                    partes.Add($"readonly={caja.ReadOnly}");
                    break;
                case ComboBox combo:
                    partes.Add($"dropdown={combo.DropDownStyle}");
                    partes.Add($"items={combo.Items.Count}");
                    partes.Add($"selected={combo.SelectedIndex}");
                    break;
                case CheckBox check:
                    partes.Add($"checked={check.Checked}");
                    partes.Add($"autocheck={check.AutoCheck}");
                    break;
                case Button boton:
                    partes.Add($"dialog={boton.DialogResult}");
                    break;
            }

            lineas.Add(string.Join(":", partes));
            CapturarEstructura(hijo, rutaHija, lineas);
        }
    }

    /// <summary>
    /// Firma estable de los handlers suscritos en el <see cref="EventHandlerList"/>
    /// nativo del control (claves estáticas <c>Event*</c> de su jerarquía).
    /// El tema no debe añadir, quitar ni reemplazar suscripciones.
    /// </summary>
    private static string EventosTexto(Control control)
    {
        PropertyInfo? propiedad = typeof(Component).GetProperty(
            "Events", BindingFlags.Instance | BindingFlags.NonPublic);
        if (propiedad?.GetValue(control) is not EventHandlerList lista)
            return string.Empty;

        var eventos = new List<string>();
        for (Type? tipo = control.GetType(); tipo is not null && tipo != typeof(object); tipo = tipo.BaseType)
        {
            FieldInfo[] campos = tipo.GetFields(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

            foreach (FieldInfo campo in campos)
            {
                if (campo.FieldType != typeof(object)
                    || !campo.Name.StartsWith("Event", StringComparison.Ordinal))
                {
                    continue;
                }

                object? clave = campo.GetValue(null);
                if (clave is null)
                    continue;

                Delegate? handler;
                try
                {
                    handler = lista[clave];
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (handler is null)
                    continue;

                foreach (Delegate d in handler.GetInvocationList())
                {
                    eventos.Add(
                        $"{tipo.Name}.{campo.Name}=" +
                        $"{d.Target?.GetType().FullName ?? "static"}::{d.Method.Name}");
                }
            }
        }

        return string.Join(";", eventos.OrderBy(evento => evento, StringComparer.Ordinal));
    }

    private static string RutaControl(Control padre, Control hijo)
    {
        string nombre = string.IsNullOrEmpty(hijo.Name)
            ? $"{hijo.GetType().Name}#{padre.Controls.GetChildIndex(hijo)}"
            : hijo.Name;
        return nombre;
    }

    private static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    private static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

    private static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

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
