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
using SOPRO.Application.Services;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormConsolidarInsumos"/>
/// (issue #247). Construye el diálogo real con una lista de
/// <see cref="ConsolidacionInsumoItem"/> y una fábrica de previsualización
/// falsa que cuenta invocaciones: no usa SQLite, no escribe archivos y nunca
/// muestra el formulario ni un diálogo modal.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c> y alias).
/// Si la lane de producto no la expone, el test falla con un mensaje explícito;
/// nunca se simula el tema ni se marca Inconclusive.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar y elimina su directorio temporal.
/// </summary>
internal sealed class FormConsolidarInsumosTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaConsolidarInsumos",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly string _root;
    private readonly SoproTemaPreset _presetPrevio;
    private readonly List<int> _llamadasPreview = new();

    public FormConsolidarInsumosTemaEscenario(
        SoproTemaPreset preset,
        string tipoNombre = "Materiales",
        IReadOnlyList<ConsolidacionInsumoItem>? items = null)
    {
        TipoNombre = tipoNombre;
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _root = Path.Combine(
            Path.GetTempPath(),
            $"sopro_consolidar_insumos_tema_{PresetTexto(preset)}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        SoproTheme.InitializePalette(preset);

        try
        {
            Items = items ?? CrearItems();
            Form = new FormConsolidarInsumos(TipoNombre, Items, CrearPreviewContando);

            // Sin Show/ShowDialog: se crea el handle sólo para que el enlace de
            // datos de la lista nativa resuelva Items/SelectedIndex.
            Form.CreateControl();
            Form.PerformLayout();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            LimpiarDirectorio();
            throw;
        }
    }

    public string TipoNombre { get; }

    public IReadOnlyList<ConsolidacionInsumoItem> Items { get; }

    public FormConsolidarInsumos Form { get; }

    public string Root => _root;

    public IReadOnlyList<int> LlamadasPreview => _llamadasPreview;

    public int PreviewCount => _llamadasPreview.Count;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormConsolidarInsumos debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormConsolidarInsumos form)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormConsolidarInsumos debe exponer AplicarTema() (costura de tema del " +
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

    public Label Titulo => Etiquetas.Single(etiqueta =>
        string.Equals(etiqueta.Text, $"Consolidar {TipoNombre}", StringComparison.Ordinal)
        && etiqueta.Font.Bold);

    public Label Resumen => Etiquetas.Single(etiqueta =>
        etiqueta.Text.StartsWith("Se consolidarán", StringComparison.Ordinal));

    public Label RotuloLista => Etiquetas.Single(etiqueta =>
        string.Equals(etiqueta.Text, "Elementos seleccionados", StringComparison.Ordinal));

    public Label RotuloBase => Etiquetas.Single(etiqueta =>
        string.Equals(etiqueta.Text, "Elemento que gobernará la consolidación", StringComparison.Ordinal));

    public Label Impacto => Etiquetas.Single(etiqueta => !etiqueta.AutoSize);

    public ListBox Lista => Form.Controls.OfType<ListBox>().Single();

    public ComboBox Combo => Form.Controls.OfType<ComboBox>().Single();

    public Button BtnAceptar => Botones.Single(boton =>
        string.Equals(boton.Text, "Consolidar", StringComparison.Ordinal));

    public Button BtnCancelar => Botones.Single(boton =>
        string.Equals(boton.Text, "Cancelar", StringComparison.Ordinal));

    public int InsumoBaseId => Form.InsumoBaseId;

    public string TextoImpactoEsperado(int baseId)
        => $"A consolidar: {baseId + 1}  |  Componentes afectados: {baseId + 2}  |  " +
           $"Matrices afectadas: {baseId + 3}  |  Conceptos impactados: {baseId + 4}";

    /// <summary>
    /// Contrato visual completo (colores, fuentes, textos, estados, geometría,
    /// enlace y comportamiento nativo de lista/combo) para probar idempotencia.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var lineas = new List<string>
        {
            $"form|back={Argb(Form.BackColor)}|fore={Argb(Form.ForeColor)}" +
            $"|font={FirmaFuente(Form.Font)}|text={Texto(Form.Text)}" +
            $"|backcolor={Argb(Lista.BackColor)}|listfore={Argb(Lista.ForeColor)}" +
            $"|listdraw={Lista.DrawMode}|listsel={Lista.SelectionMode}" +
            $"|listhscroll={Lista.HorizontalScrollbar}|listalways={Lista.ScrollAlwaysVisible}" +
            $"|listborder={Lista.BorderStyle}|listintegral={Lista.IntegralHeight}" +
            $"|comboindex={Combo.SelectedIndex}|comboback={Argb(Combo.BackColor)}" +
            $"|combodrop={Combo.DropDownStyle}|comboflat={Combo.FlatStyle}" +
            $"|impacto={Texto(Impacto.Text)}|base={InsumoBaseId}",
        };

        CapturarControles(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría, márgenes, padding,
    /// docking/anclas, orden z, TabIndex/TabStop, Enabled, Visible, textos,
    /// fuentes, DialogResult, selección, Items y enlace de la lista/combo.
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
            $"|coincide={Form.AcceptButton is not null && Form.CancelButton is not null}" +
            $"|listdatasource={Lista.DataSource is not null}" +
            $"|listdatasourcecount={(Lista.DataSource is IEnumerable<ConsolidacionInsumoItem> listaItems ? listaItems.Count() : -1)}" +
            $"|listdisplay={Texto(Lista.DisplayMember)}|listindex={Lista.SelectedIndex}" +
            $"|comboitems={Combo.Items.Count}|combodisplay={Texto(Combo.DisplayMember)}" +
            $"|comboindex={Combo.SelectedIndex}|comboselected={Texto((Combo.SelectedItem as ConsolidacionInsumoItem)?.TextoLista)}" +
            $"|baseid={InsumoBaseId}|preview={PreviewCount}",
        };

        CapturarControles(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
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

    private IEnumerable<Label> Etiquetas => Form.Controls.OfType<Label>();

    private IEnumerable<Button> Botones => Form.Controls.OfType<Button>();

    private ConsolidacionImpactoPreview CrearPreviewContando(int baseId)
    {
        _llamadasPreview.Add(baseId);
        return new ConsolidacionImpactoPreview
        {
            RegistrosSeleccionados = Items.Count,
            RegistrosAConsolidar = baseId + 1,
            ComponentesAfectados = baseId + 2,
            MatricesAfectadas = baseId + 3,
            ConceptosAfectados = baseId + 4,
        };
    }

    private static IReadOnlyList<ConsolidacionInsumoItem> CrearItems() => new[]
    {
        new ConsolidacionInsumoItem
        {
            Id = 101,
            Clave = "MAT-01",
            Descripcion = "Cemento gris",
            Unidad = "kg",
            Precio = 1.5m,
            PrecioEtiqueta = "$1.50",
        },
        new ConsolidacionInsumoItem
        {
            Id = 202,
            Clave = "MAT-02",
            Descripcion = "Arena",
            Unidad = "m3",
            Precio = 320m,
            PrecioEtiqueta = "$320.00",
        },
        new ConsolidacionInsumoItem
        {
            Id = 303,
            Clave = "MAT-03",
            Descripcion = "Grava",
            Unidad = "m3",
            Precio = 410m,
            PrecioEtiqueta = "$410.00",
        },
    };

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormConsolidarInsumos)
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
                $"|back={Argb(hijo.BackColor)}|fore={Argb(hijo.ForeColor)}" +
                $"|dialog={(hijo as Button)?.DialogResult.ToString() ?? string.Empty}" +
                $"|flat={(hijo as Button)?.FlatStyle.ToString() ?? string.Empty}" +
                $"|visual={(hijo as Button)?.UseVisualStyleBackColor.ToString() ?? string.Empty}" +
                $"|border={(hijo as Button)?.FlatAppearance.BorderSize.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|borderver={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.BorderColor))}" +
                $"|hover={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.MouseOverBackColor))}" +
                $"|down={((hijo as Button) is null ? string.Empty : Argb(((Button)hijo).FlatAppearance.MouseDownBackColor))}" +
                $"|listdraw={(hijo as ListBox)?.DrawMode.ToString() ?? string.Empty}" +
                $"|listsel={(hijo as ListBox)?.SelectionMode.ToString() ?? string.Empty}" +
                $"|listhscroll={(hijo as ListBox)?.HorizontalScrollbar.ToString() ?? string.Empty}" +
                $"|listalways={(hijo as ListBox)?.ScrollAlwaysVisible.ToString() ?? string.Empty}" +
                $"|listborder={(hijo as ListBox)?.BorderStyle.ToString() ?? string.Empty}" +
                $"|listindex={(hijo as ListBox)?.SelectedIndex.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|combodrop={(hijo as ComboBox)?.DropDownStyle.ToString() ?? string.Empty}" +
                $"|comboflat={(hijo as ComboBox)?.FlatStyle.ToString() ?? string.Empty}" +
                $"|comboitems={(hijo as ComboBox)?.Items.Count.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|comboindex={(hijo as ComboBox)?.SelectedIndex.ToString(CultureInfo.InvariantCulture) ?? string.Empty}" +
                $"|datasource={(hijo as ListBox)?.DataSource is not null}");

            CapturarControles(hijo, rutaHija, lineas);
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
