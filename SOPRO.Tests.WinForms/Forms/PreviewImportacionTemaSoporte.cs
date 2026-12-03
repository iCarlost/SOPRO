using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Helpers compartidos por los escenarios/tests de tema de las previsualizaciones
/// de importación (#261). Todo se resuelve sobre controles vivos y sin
/// <c>Show</c>/<c>ShowDialog</c>: snapshots de estructura, búsqueda por tipo,
/// contraste WCAG y serialización de listas/árboles.
/// </summary>
internal static class PreviewImportacionTemaSoporte
{
    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|" +
                            $"{form.Visible}|{form.IsDisposed}|{form.Modal}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    public static IEnumerable<T> Descendientes<T>(Control raiz) where T : Control
    {
        foreach (Control hijo in raiz.Controls)
        {
            if (hijo is T encontrado)
                yield return encontrado;

            foreach (T anidado in Descendientes<T>(hijo))
                yield return anidado;
        }
    }

    public static T BuscarUnico<T>(Control raiz) where T : Control
        => Descendientes<T>(raiz).Single();

    public static T BuscarPorTexto<T>(Control raiz, string texto) where T : Control
        => Descendientes<T>(raiz)
            .Single(control => string.Equals(control.Text, texto, StringComparison.Ordinal));

    public static Control? Ancestro<T>(Control control) where T : Control
    {
        for (Control? actual = control.Parent; actual is not null; actual = actual.Parent)
        {
            if (actual is T encontrado)
                return encontrado;
        }

        return null;
    }

    /// <summary>
    /// Lee la visibilidad DECLARADA del control (independiente de que el formulario
    /// anfitrión esté oculto). Si el runtime no expone el estado interno, cae en
    /// <see cref="Control.Visible"/>.
    /// </summary>
    public static bool VisibleDeclarado(Control control)
    {
        // .NET moderno: bool GetState(Control.States flag), con States.Visible.
        MethodInfo? getState = typeof(Control)
            .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .FirstOrDefault(metodo => string.Equals(metodo.Name, "GetState", StringComparison.Ordinal)
                                      && metodo.GetParameters().Length == 1);

        if (getState is not null)
        {
            Type tipoBandera = getState.GetParameters()[0].ParameterType;
            if (tipoBandera.IsEnum && Enum.GetNames(tipoBandera).Contains("Visible"))
            {
                object bandera = Enum.Parse(tipoBandera, "Visible");
                return (bool)getState.Invoke(control, new[] { bandera })!;
            }

            if (tipoBandera == typeof(int))
                return (bool)getState.Invoke(control, new object[] { 0x2 })!;
        }

        // Respaldo: campo de estado (int o enum banderas).
        FieldInfo? campoEstado = typeof(Control).GetField(
            "_state", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? typeof(Control).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic);
        object? estado = campoEstado?.GetValue(control);
        if (estado is not null)
        {
            Type tipoEstado = estado.GetType();
            if (tipoEstado.IsEnum && Enum.GetNames(tipoEstado).Contains("Visible"))
            {
                object bandera = Enum.Parse(tipoEstado, "Visible");
                return (Convert.ToInt64(estado) & Convert.ToInt64(bandera)) != 0;
            }

            if (estado is int valor)
                return (valor & 0x2) != 0;
        }

        return control.Visible;
    }

    public static void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string rutaHija = $"{ruta}/{RutaControl(padre, hijo)}";
            valores[$"{rutaHija}.back"] = Argb(hijo.BackColor);
            valores[$"{rutaHija}.fore"] = Argb(hijo.ForeColor);
            valores[$"{rutaHija}.font"] = FirmaFuente(hijo.Font);
            valores[$"{rutaHija}.text"] = Texto(hijo.Text);

            if (hijo is Button boton)
            {
                valores[$"{rutaHija}.button"] =
                    $"{boton.FlatStyle}|{boton.UseVisualStyleBackColor}|" +
                    $"{boton.FlatAppearance.BorderSize}|" +
                    $"{Argb(boton.FlatAppearance.BorderColor)}|" +
                    $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
                    $"{Argb(boton.FlatAppearance.MouseDownBackColor)}|" +
                    $"{boton.DialogResult}";
            }
            else if (hijo is ListBox lista)
            {
                valores[$"{rutaHija}.list"] =
                    $"{lista.DrawMode}|{lista.SelectionMode}|{lista.HorizontalScrollbar}|" +
                    $"{lista.ScrollAlwaysVisible}|{lista.Sorted}|{lista.BorderStyle}|" +
                    $"{lista.SelectedIndex}|{Texto(lista.SelectedItem?.ToString())}";
            }
            else if (hijo is TreeView arbol)
            {
                valores[$"{rutaHija}.tree"] =
                    $"{arbol.DrawMode}|{arbol.HideSelection}|{arbol.FullRowSelect}|" +
                    $"{arbol.ShowLines}|{arbol.ShowRootLines}|{arbol.ShowPlusMinus}|" +
                    $"{RutaNodo(arbol.SelectedNode)}";
            }
            else if (hijo is TabControl tabs)
            {
                valores[$"{rutaHija}.tabs"] =
                    $"{tabs.DrawMode}|{tabs.SelectedIndex}|" +
                    string.Join(",", tabs.TabPages.Cast<TabPage>().Select(p => Texto(p.Text)));
            }

            CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    public static void CapturarEstructura(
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
                $"visible={VisibleDeclarado(hijo)}",
                $"enabled={hijo.Enabled}",
                $"autosize={hijo.AutoSize}",
                $"text={Texto(hijo.Text)}",
                $"font={FirmaFuente(hijo.Font)}",
            };

            switch (hijo)
            {
                case Button boton:
                    partes.Add($"dialog={boton.DialogResult}");
                    partes.Add($"flat={boton.FlatStyle}");
                    partes.Add($"visual={boton.UseVisualStyleBackColor}");
                    break;
                case ListBox lista:
                    partes.Add($"draw={lista.DrawMode}");
                    partes.Add($"selection={lista.SelectionMode}");
                    partes.Add($"items={Join(lista.Items)}");
                    partes.Add($"selected={lista.SelectedIndex}");
                    partes.Add($"selecteditem={Texto(lista.SelectedItem?.ToString())}");
                    partes.Add($"hscroll={lista.HorizontalScrollbar}");
                    break;
                case TreeView arbol:
                    partes.Add($"draw={arbol.DrawMode}");
                    partes.Add($"hide={arbol.HideSelection}");
                    partes.Add($"fullrow={arbol.FullRowSelect}");
                    partes.Add($"lines={arbol.ShowLines}");
                    partes.Add($"rootlines={arbol.ShowRootLines}");
                    partes.Add($"plusminus={arbol.ShowPlusMinus}");
                    partes.Add($"nodes={SerializarArbol(arbol.Nodes)}");
                    partes.Add($"selected={RutaNodo(arbol.SelectedNode)}");
                    break;
                case TabControl tabs:
                    partes.Add($"draw={tabs.DrawMode}");
                    partes.Add($"selected={tabs.SelectedIndex}");
                    partes.Add($"pages={Join(tabs.TabPages.Cast<TabPage>().Select(p => p.Text))}");
                    break;
            }

            lineas.Add(string.Join(":", partes));
            CapturarEstructura(hijo, rutaHija, lineas);
        }
    }

    public static string SerializarArbol(TreeNodeCollection nodos)
        => SerializarArbol(nodos, 0);

    public static string RutaNodo(TreeNode? nodo)
    {
        if (nodo is null)
            return "<null>";

        var partes = new List<string>();
        for (TreeNode? actual = nodo; actual is not null; actual = actual.Parent)
            partes.Add($"{actual.Index}:{Texto(actual.Text)}");

        partes.Reverse();
        return string.Join(" > ", partes);
    }

    public static Color FondoEfectivo(Control control)
    {
        for (Control? actual = control; actual is not null; actual = actual.Parent)
        {
            Color fondo = actual.BackColor;
            if (!fondo.IsEmpty && fondo != Color.Transparent)
                return fondo;
        }

        return SystemColors.Control;
    }

    public static bool EsTokenDeTexto(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.Ink.ToArgb()
           || color.ToArgb() == paleta.Ink2.ToArgb()
           || color.ToArgb() == paleta.Muted.ToArgb();

    public static void AssertarContraste(
        Color frente,
        Color fondo,
        double minimo,
        string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    /// <summary>
    /// Contrato común de los tres botones de las previsualizaciones #261:
    /// primaria de marca, salida neutral y acción alternativa tematizada con
    /// contraste legible. Textos, DialogResult y referencias los valida cada test.
    /// </summary>
    public static void AssertarContratoBotones(
        Button principal,
        Button cancelar,
        Button reemplazar,
        SoproTemaPaleta paleta,
        string contexto)
    {
        Assert.AreEqual(FlatStyle.Flat, principal.FlatStyle,
            $"{contexto}: la acción principal es plana.");
        Assert.IsFalse(principal.UseVisualStyleBackColor,
            $"{contexto}: la acción principal pinta su propio fondo.");
        Assert.AreEqual(0, principal.FlatAppearance.BorderSize,
            $"{contexto}: la acción principal no lleva hairline.");
        Assert.AreEqual(paleta.OnBrand.ToArgb(), principal.ForeColor.ToArgb(),
            $"{contexto}: la acción principal usa OnBrand.");
        Assert.AreEqual(paleta.RibbonActive.ToArgb(), principal.BackColor.ToArgb(),
            $"{contexto}: la acción principal usa el relleno de marca.");
        Assert.AreEqual(paleta.BrandHover.ToArgb(),
            principal.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de la acción principal.");
        Assert.AreEqual(paleta.RibbonDown.ToArgb(),
            principal.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de la acción principal.");
        AssertarContraste(principal.ForeColor, principal.BackColor, 4.5,
            $"{contexto}: texto de la acción principal");
        AssertarContraste(paleta.OnBrand, paleta.BrandHover, 4.5,
            $"{contexto}: acción principal en hover");
        AssertarContraste(paleta.OnBrand, paleta.RibbonDown, 4.5,
            $"{contexto}: acción principal presionada");

        Assert.AreEqual(FlatStyle.Flat, cancelar.FlatStyle,
            $"{contexto}: Cancelar es plano.");
        Assert.IsFalse(cancelar.UseVisualStyleBackColor,
            $"{contexto}: Cancelar pinta su propio fondo.");
        Assert.AreEqual(1, cancelar.FlatAppearance.BorderSize,
            $"{contexto}: Cancelar lleva hairline neutral.");
        Assert.AreEqual(paleta.SurfaceBorder.ToArgb(),
            cancelar.FlatAppearance.BorderColor.ToArgb(),
            $"{contexto}: borde neutral de Cancelar.");
        Assert.AreEqual(paleta.Surface.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: Cancelar usa Surface.");
        Assert.IsTrue(
            cancelar.ForeColor.ToArgb() == paleta.Muted.ToArgb()
            || cancelar.ForeColor.ToArgb() == paleta.Ink2.ToArgb(),
            $"{contexto}: Cancelar usa una tinta secundaria; " +
            $"actual={Argb(cancelar.ForeColor)}.");
        Assert.AreEqual(paleta.HoverBg.ToArgb(),
            cancelar.FlatAppearance.MouseOverBackColor.ToArgb(),
            $"{contexto}: hover de Cancelar.");
        Assert.AreEqual(paleta.SelBg.ToArgb(),
            cancelar.FlatAppearance.MouseDownBackColor.ToArgb(),
            $"{contexto}: presionado de Cancelar.");
        AssertarContraste(cancelar.ForeColor, cancelar.BackColor, 4.5,
            $"{contexto}: texto de Cancelar");
        AssertarContraste(cancelar.ForeColor, paleta.HoverBg, 4.5,
            $"{contexto}: Cancelar en hover");
        AssertarContraste(cancelar.ForeColor, paleta.SelBg, 4.5,
            $"{contexto}: Cancelar presionado");

        Assert.AreEqual(FlatStyle.Flat, reemplazar.FlatStyle,
            $"{contexto}: Reemplazar es plano.");
        Assert.IsFalse(reemplazar.UseVisualStyleBackColor,
            $"{contexto}: Reemplazar pinta su propio fondo.");
        Assert.IsTrue(EsRellenoDeAccionTematico(reemplazar.BackColor, paleta),
            $"{contexto}: Reemplazar usa un relleno de la paleta; " +
            $"actual={Argb(reemplazar.BackColor)}.");
        AssertarContraste(reemplazar.ForeColor, reemplazar.BackColor, 4.5,
            $"{contexto}: texto de Reemplazar");

        Assert.AreEqual(DialogResult.Cancel, cancelar.DialogResult,
            $"{contexto}: Cancelar conserva DialogResult.Cancel.");
        Assert.AreEqual(DialogResult.None, principal.DialogResult,
            $"{contexto}: la acción principal decide el resultado en su Click.");
        Assert.AreEqual(DialogResult.None, reemplazar.DialogResult,
            $"{contexto}: Reemplazar decide el resultado en su Click.");
        Assert.AreNotEqual(principal.BackColor.ToArgb(), cancelar.BackColor.ToArgb(),
            $"{contexto}: primaria y neutral no comparten relleno.");
    }

    private static bool EsRellenoDeAccionTematico(Color color, SoproTemaPaleta paleta)
        => color.ToArgb() == paleta.RibbonActive.ToArgb()
           || color.ToArgb() == paleta.RibbonDown.ToArgb()
           || color.ToArgb() == paleta.Brand.ToArgb()
           || color.ToArgb() == paleta.BrandMd.ToArgb()
           || color.ToArgb() == paleta.BrandHover.ToArgb()
           || color.ToArgb() == paleta.AcentoAviso.ToArgb()
           || color.ToArgb() == paleta.AcentoExito.ToArgb()
           || color.ToArgb() == paleta.Surface.ToArgb();

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    public static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    public static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    public static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    public static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private static string SerializarArbol(TreeNodeCollection nodos, int nivel)
    {
        var builder = new StringBuilder();
        foreach (TreeNode nodo in nodos)
        {
            builder.Append(new string(' ', nivel * 2))
                .Append(Texto(nodo.Text))
                .Append('\n');
            builder.Append(SerializarArbol(nodo.Nodes, nivel + 1));
        }

        return builder.ToString();
    }

    private static string Join(System.Collections.IEnumerable items)
        => string.Join(",", items.Cast<object?>().Select(item => Texto(item?.ToString())));

    private static string RutaControl(Control padre, Control hijo)
        => string.IsNullOrEmpty(hijo.Name)
            ? $"{hijo.GetType().Name}#{padre.Controls.GetChildIndex(hijo)}"
            : hijo.Name;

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
}
