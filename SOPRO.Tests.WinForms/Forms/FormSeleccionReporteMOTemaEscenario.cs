using System;
using System.Collections.Generic;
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
/// Escenario de los tests de tema de <see cref="FormSeleccionReporteMO"/>
/// (issue #263). Construye el diálogo REAL sin <c>Show()</c>/<c>ShowDialog()</c>,
/// sin pulsar Generar ni Cancelar y sin tocar base de datos ni archivos.
///
/// Los controles se descubren por NOMBRE y TIPO (nunca por texto localizado);
/// los textos actuales sólo se verifican en la prueba dedicada. La costura de
/// tema se busca por reflexión (<c>AplicarTema()</c> de instancia, sin
/// parámetros y sin retorno). Si la lane de producto todavía no la expone, el
/// test falla con un mensaje explícito en vez de quedar verde sin validar nada.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar y también si la construcción o el enlace de controles falla.
/// </summary>
internal sealed class FormSeleccionReporteMOTemaEscenario : IDisposable
{
    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly SoproTemaPreset _presetPrevio;

    public FormSeleccionReporteMOTemaEscenario(SoproTemaPreset preset)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Form = new FormSeleccionReporteMO();

            // Sin Show/ShowDialog: se crea el handle y se ejecuta el layout
            // para que los controles reales queden medibles.
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            EnlazarControles();
        }
        catch
        {
            if (Form is { IsDisposed: false })
                Form.Dispose();

            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public FormSeleccionReporteMO Form { get; } = null!;

    public Label LblTitulo { get; private set; } = null!;

    public GroupBox GrpOpciones { get; private set; } = null!;

    public RadioButton RbCatalogo { get; private set; } = null!;

    public RadioButton RbTabulador { get; private set; } = null!;

    public Panel PanelOpcion1 { get; private set; } = null!;

    public Panel PanelOpcion2 { get; private set; } = null!;

    public Label LblDescCatalogo { get; private set; } = null!;

    public Label LblDescTabulador { get; private set; } = null!;

    public Button BtnGenerar { get; private set; } = null!;

    public Button BtnCancelar { get; private set; } = null!;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormSeleccionReporteMO debe exponer AplicarTema() (costura de tema " +
                "del producto) para validar el issue #263; sin ella el tema no " +
                "puede comprobarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormSeleccionReporteMO form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormSeleccionReporteMO debe exponer AplicarTema() (costura de tema " +
                "del producto) para validar el issue #263; sin ella el tema no " +
                "puede comprobarse.");

        try
        {
            metodo.Invoke(form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ═════════════════════════ Descubrimiento de controles ═════════════════════════

    private void EnlazarControles()
    {
        LblTitulo = Campo<Label>("lblTitulo");
        GrpOpciones = Campo<GroupBox>("grpOpciones");
        RbCatalogo = Campo<RadioButton>("rbCatalogo");
        RbTabulador = Campo<RadioButton>("rbTabulador");
        PanelOpcion1 = Campo<Panel>("panelOpcion1");
        PanelOpcion2 = Campo<Panel>("panelOpcion2");
        LblDescCatalogo = Campo<Label>("lblDescCatalogo");
        LblDescTabulador = Campo<Label>("lblDescTabulador");
        BtnGenerar = Campo<Button>("btnGenerar");
        BtnCancelar = Campo<Button>("btnCancelar");
    }

    private T Campo<T>(string nombre) where T : Control
    {
        Control[] encontrados = Form.Controls.Find(nombre, searchAllChildren: true);

        Assert.AreEqual(
            1,
            encontrados.Length,
            $"El Designer de FormSeleccionReporteMO debe exponer exactamente un " +
            $"control llamado '{nombre}'; se encontraron {encontrados.Length}.");

        Assert.IsInstanceOfType(
            encontrados[0],
            typeof(T),
            $"El control '{nombre}' debe ser {typeof(T).Name}; es " +
            $"{encontrados[0].GetType().Name}.");

        return (T)encontrados[0];
    }

    public bool EsRadioDeTarjeta(RadioButton radio)
        => ReferenceEquals(radio, RbCatalogo) || ReferenceEquals(radio, RbTabulador);

    public IEnumerable<RadioButton> Radios => new[] { RbCatalogo, RbTabulador };

    public IEnumerable<Panel> Tarjetas => new[] { PanelOpcion1, PanelOpcion2 };

    public int ContarControles() => ContarControles(Form);

    public IReadOnlyList<string> NombresControles()
    {
        var nombres = new List<string>();
        Recorrer(Form, control =>
        {
            if (!string.IsNullOrEmpty(control.Name))
                nombres.Add(control.Name);
        });
        return nombres;
    }

    // ═════════════════════════ Capturas de estado ═════════════════════════

    /// <summary>
    /// Contrato visual completo (colores, fuentes, estado nativo de radios,
    /// relieve de botones, bordes y cursores) para probar que reaplicar el
    /// tema es idempotente. No incluye geometría: eso lo cubre
    /// <see cref="CapturarEstructura"/>.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Form, "form", valores);
        CapturarVisuales(Form, "root", valores);
        return string.Join("\n", valores.Select(par => $"{par.Key}={par.Value}"));
    }

    /// <summary>
    /// Snapshot estructural: geometría, márgenes, docking/anclas, orden,
    /// TabIndex/TabStop, visibilidad/estado, textos, fuentes, número de
    /// controles, referencias AcceptButton/CancelButton y estados funcionales
    /// (Checked, DialogResult). El tema no puede alterar nada de esto.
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
            $"|modal={Form.Modal}|dialog={Form.DialogResult}" +
            $"|accept={(Form.AcceptButton as Control)?.Name ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Name ?? "<null>"}" +
            $"|accept_generar={ReferenceEquals(Form.AcceptButton, BtnGenerar)}" +
            $"|cancel_cancelar={ReferenceEquals(Form.CancelButton, BtnCancelar)}" +
            $"|labels={ContarEtiquetas()}|groups={Form.Controls.OfType<GroupBox>().Count()}" +
            $"|panels={Contar<Panel>()}|radios={Contar<RadioButton>()}" +
            $"|buttons={Contar<Button>()}|total={ContarControles()}",
        };

        CapturarEstructura(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estado funcional que el tema nunca debe tocar: selección pública
    /// (<c>Catalogo</c> hasta pulsar Generar), radios, tarjetas,
    /// DialogResult del formulario y de cada botón, y las referencias de
    /// aceptar/cancelar.
    /// </summary>
    public string CapturarEstadoFuncional()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["Seleccion"] = Form.Seleccion.ToString(),
            ["RbCatalogo"] = RbCatalogo.Checked.ToString(),
            ["RbTabulador"] = RbTabulador.Checked.ToString(),
            ["PanelOpcion1"] = Argb(PanelOpcion1.BackColor),
            ["PanelOpcion2"] = Argb(PanelOpcion2.BackColor),
            ["FormDialogResult"] = Form.DialogResult.ToString(),
            ["GenerarDialogResult"] = BtnGenerar.DialogResult.ToString(),
            ["CancelarDialogResult"] = BtnCancelar.DialogResult.ToString(),
            ["AcceptEsGenerar"] = ReferenceEquals(Form.AcceptButton, BtnGenerar).ToString(),
            ["CancelEsCancelar"] = ReferenceEquals(Form.CancelButton, BtnCancelar).ToString(),
            ["Visible"] = Form.Visible.ToString(),
            ["Modal"] = Form.Modal.ToString(),
            ["Disposed"] = Form.IsDisposed.ToString(),
        };

        return string.Join("\n", valores.Select(par => $"{par.Key}={par.Value}"));
    }

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|" +
                            $"{form.Visible}|{form.Modal}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    // ═════════════════════════ Tokens y contraste ═════════════════════════

    public static bool EsTokenDeTexto(SoproTemaPaleta paleta, Color color)
        => Igual(color, paleta.Ink)
           || Igual(color, paleta.Ink2)
           || Igual(color, paleta.Muted);

    /// <summary>
    /// Fondos neutros admitidos para una tarjeta NO seleccionada.
    /// </summary>
    public static bool EsTokenDeFondoNeutro(SoproTemaPaleta paleta, Color color)
        => Igual(color, paleta.Surface)
           || Igual(color, paleta.CenterBg)
           || Igual(color, paleta.SecondaryBg)
           || Igual(color, paleta.RowAlt)
           || Igual(color, paleta.BgTint2)
           || Igual(color, paleta.BgBase)
           || Igual(color, paleta.HeaderBg)
           || Igual(color, paleta.SidebarBg)
           || Igual(color, paleta.SidebarBg2)
           || Igual(color, paleta.SidebarActive);

    /// <summary>
    /// Fondos con énfasis admitidos para la tarjeta SELECCIONADA. La selección
    /// siempre debe distinguirse del fondo neutro y no puede ser un color
    /// hexadecimal heredado del Designer.
    /// </summary>
    public static bool EsTokenDeSeleccion(SoproTemaPaleta paleta, Color color)
        => Igual(color, paleta.SelBg)
           || Igual(color, paleta.HoverBg)
           || Igual(color, paleta.SecondaryHoverBg)
           || Igual(color, paleta.RibbonPressed)
           || Igual(color, paleta.BgTint2)
           || Igual(color, paleta.BgBase)
           || Igual(color, paleta.SecondaryBg);

    public static string TokensDeFondoTexto(SoproTemaPaleta paleta)
        => $"Surface={Argb(paleta.Surface)}, CenterBg={Argb(paleta.CenterBg)}, " +
           $"SecondaryBg={Argb(paleta.SecondaryBg)}, SelBg={Argb(paleta.SelBg)}, " +
           $"HoverBg={Argb(paleta.HoverBg)}, BgTint2={Argb(paleta.BgTint2)}, " +
           $"BgBase={Argb(paleta.BgBase)}";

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

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    public static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    public static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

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

    // ═════════════════════════ Infraestructura ═════════════════════════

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
        valores[$"{clave}.type"] = control.GetType().FullName ?? string.Empty;
        valores[$"{clave}.back"] = Argb(control.BackColor);
        valores[$"{clave}.fore"] = Argb(control.ForeColor);
        valores[$"{clave}.font"] = FirmaFuente(control.Font);

        if (control is Button boton)
        {
            valores[$"{clave}.flat"] =
                $"{boton.FlatStyle}|{boton.UseVisualStyleBackColor}|" +
                $"{boton.FlatAppearance.BorderSize}|{Argb(boton.FlatAppearance.BorderColor)}|" +
                $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
                $"{Argb(boton.FlatAppearance.MouseDownBackColor)}|{boton.DialogResult}";
        }

        if (control is RadioButton radio)
        {
            valores[$"{clave}.radio"] =
                $"{radio.Appearance}|{radio.AutoCheck}|{radio.FlatStyle}|" +
                $"{radio.UseVisualStyleBackColor}|{radio.CheckAlign}|" +
                $"{radio.TextAlign}|{radio.Checked}";
        }

        if (control is Panel panel)
        {
            valores[$"{clave}.border"] = panel.BorderStyle.ToString();
            valores[$"{clave}.cursor"] = panel.Cursor?.ToString() ?? "<null>";
        }

        if (control is GroupBox grupo)
            valores[$"{clave}.group"] = grupo.FlatStyle.ToString();
    }

    private static void CapturarEstructura(
        Control padre,
        string ruta,
        ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string rutaHija = $"{ruta}/{RutaControl(padre, hijo)}";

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
                $"|checked={(hijo as RadioButton)?.Checked.ToString() ?? string.Empty}" +
                $"|appearance={(hijo as RadioButton)?.Appearance.ToString() ?? string.Empty}" +
                $"|autocheck={(hijo as RadioButton)?.AutoCheck.ToString() ?? string.Empty}" +
                $"|flat={(hijo as ButtonBase)?.FlatStyle.ToString() ?? string.Empty}" +
                $"|border={(hijo as Panel)?.BorderStyle.ToString() ?? string.Empty}" +
                $"|cursor={hijo.Cursor?.ToString() ?? string.Empty}");

            CapturarEstructura(hijo, rutaHija, lineas);
        }
    }

    private static string RutaControl(Control padre, Control hijo)
    {
        string nombre = string.IsNullOrEmpty(hijo.Name)
            ? $"{hijo.GetType().Name}#{padre.Controls.GetChildIndex(hijo)}"
            : hijo.Name;
        return nombre;
    }

    private static void Recorrer(Control padre, Action<Control> accion)
    {
        foreach (Control hijo in padre.Controls)
        {
            accion(hijo);
            Recorrer(hijo, accion);
        }
    }

    private static int ContarControles(Control padre)
        => padre.Controls.Cast<Control>().Sum(hijo => 1 + ContarControles(hijo));

    private int Contar<T>() where T : Control
    {
        int total = 0;
        Recorrer(Form, control =>
        {
            if (control is T)
                total++;
        });
        return total;
    }

    private int ContarEtiquetas()
    {
        int total = 0;
        Recorrer(Form, control =>
        {
            if (control is Label)
                total++;
        });
        return total;
    }

    private static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    private static bool Igual(Color a, Color b) => a.ToArgb() == b.ToArgb();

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

    private static MethodInfo? BuscarSeamAplicarTema()
        => typeof(FormSeleccionReporteMO)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(metodo =>
                string.Equals(metodo.Name, "AplicarTema", StringComparison.Ordinal)
                && metodo.GetParameters().Length == 0
                && metodo.ReturnType == typeof(void));
}
