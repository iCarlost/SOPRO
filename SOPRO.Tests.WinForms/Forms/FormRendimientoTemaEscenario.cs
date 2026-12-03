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

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormRendimiento"/> (issue #265).
/// Construye el diálogo real con un nombre y una cantidad distintivos SIN
/// <c>Show()</c>/<c>ShowDialog()</c>, sin pulsar Aceptar/Cancelar y sin entrar
/// nunca al <c>MessageBox</c> de validación.
///
/// La costura <c>AplicarTema()</c> se descubre por reflexión. Si la lane de
/// producto no la expone, el test falla con un mensaje explícito en vez de
/// quedar verde sin validar nada.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar y también si falla la construcción.
/// </summary>
internal sealed class FormRendimientoTemaEscenario : IDisposable
{
    public const string NombreInsumo = "Insumo prueba R-265";
    public const decimal CantidadActual = 4m;

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();
    private readonly SoproTemaPreset _presetPrevio;

    internal FormRendimientoTemaEscenario(
        SoproTemaPreset preset,
        Action? antesDeCrearFormulario = null)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            antesDeCrearFormulario?.Invoke();
            Form = new FormRendimiento(NombreInsumo, CantidadActual);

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

    public FormRendimiento Form { get; } = null!;

    public Label LblNombre { get; private set; } = null!;

    public Label LblRendH { get; private set; } = null!;

    public Label Lbl1RH { get; private set; } = null!;

    public TextBox TxtRendMedio { get; private set; } = null!;

    public TextBox Txt1RMedio { get; private set; } = null!;

    public Button BtnAceptar { get; private set; } = null!;

    public Button BtnCancelar { get; private set; } = null!;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormRendimiento debe exponer AplicarTema() (costura de tema del producto); " +
                "sin ella el tema de #265 no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormRendimiento form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormRendimiento debe exponer AplicarTema() (costura de tema del producto); " +
                "sin ella el tema de #265 no puede validarse.");

        try
        {
            metodo.Invoke(form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    /// <summary>Texto exacto que produce el formulario con la cultura actual.</summary>
    public static string Formatear(decimal valor)
        => valor.ToString("0.######", CultureInfo.CurrentCulture);

    /// <summary>Recíproco exacto con el mismo formato que usa el formulario.</summary>
    public static string FormatearInverso(decimal valor)
        => Formatear(1m / valor);

    public string CapturarTextosDinamicos()
        => $"{Texto(LblNombre.Text)}|{Texto(TxtRendMedio.Text)}|{Texto(Txt1RMedio.Text)}";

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
    /// Estado que el tema NO puede alterar: geometría, orden, textos, fuentes,
    /// visibilidad, habilitación, bordes/alineación de los editores,
    /// <c>DialogResult</c>, referencias AcceptButton/CancelButton y eventos.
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
            $"|font={FirmaFuente(Form.Font)}" +
            $"|accept={Texto((Form.AcceptButton as Control)?.Text)}" +
            $"|cancel={Texto((Form.CancelButton as Control)?.Text)}" +
            $"|acceptsame={ReferenceEquals(Form.AcceptButton, BtnAceptar)}" +
            $"|cancelsame={ReferenceEquals(Form.CancelButton, BtnCancelar)}",
        };

        CapturarEstructura(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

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

    public static Color FondoEfectivo(Control control)
    {
        for (Control? actual = control; actual is not null; actual = actual.Parent)
        {
            if (actual.BackColor.ToArgb() != Color.Transparent.ToArgb())
                return actual.BackColor;
        }

        return SystemColors.Control;
    }

    private void EnlazarControles()
    {
        LblNombre = Buscar<Label>("lblNombre");
        LblRendH = Buscar<Label>("lblRendH");
        Lbl1RH = Buscar<Label>("lbl1RH");
        TxtRendMedio = Buscar<TextBox>("txtRendMedio");
        Txt1RMedio = Buscar<TextBox>("txt1RMedio");
        BtnAceptar = Buscar<Button>("btnAceptar");
        BtnCancelar = Buscar<Button>("btnCancelar");
    }

    private T Buscar<T>(string nombre) where T : Control
        => Form.Controls.Find(nombre, searchAllChildren: true).OfType<T>().Single();

    private static MethodInfo? BuscarSeamAplicarTema()
        => typeof(FormRendimiento)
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
                case Label etiqueta:
                    partes.Add($"autoellipsis={etiqueta.AutoEllipsis}");
                    break;
                case TextBox caja:
                    partes.Add($"border={caja.BorderStyle}");
                    partes.Add($"multiline={caja.Multiline}");
                    partes.Add($"readonly={caja.ReadOnly}");
                    partes.Add($"textalign={caja.TextAlign}");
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
    /// nativo del control. El tema no debe añadir, quitar ni reemplazar
    /// suscripciones (TextChanged recíproco y clicks incluidos).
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
