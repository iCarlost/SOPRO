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
/// Escenario de los tests de tema y de búsqueda de
/// <see cref="FormBuscarEnGrid"/> (issue #267). Construye el diálogo REAL con
/// un <see cref="DataGridView"/> sintético, determinista y con apariencia
/// personalizada (colores, estilos y una columna oculta con una aguja única).
///
/// No se llama a <c>Show</c>/<c>ShowDialog</c>, no se pulsa ningún botón y no
/// se envían mensajes: sólo se crean handles y layout para que los controles
/// reales queden medibles y la celda actual sea asignable.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema()</c> de
/// instancia, sin parámetros y sin retorno). Si la lane de producto todavía no
/// la expone, los tests fallan con un mensaje explícito en vez de quedar verdes
/// sin validar nada.
///
/// La paleta es GLOBAL al proceso y la cultura se fija a Invariante para que
/// los mensajes de estado no dependan de la configuración del equipo. Ambas se
/// restauran en <see cref="Dispose"/> y cuando la construcción falla.
/// </summary>
internal sealed class FormBuscarEnGridEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaBuscarEnGrid",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly SoproTemaPreset _presetPrevio;
    private readonly CultureInfo _culturaPrevia;
    private readonly CultureInfo _culturaUiPrevia;

    public FormBuscarEnGridEscenario(SoproTemaPreset preset)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        _culturaPrevia = CultureInfo.CurrentCulture;
        _culturaUiPrevia = CultureInfo.CurrentUICulture;

        SoproTheme.InitializePalette(preset);
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        try
        {
            Grid = CrearGrid();
            Form = new FormBuscarEnGrid(Grid);

            // Sin Show/ShowDialog: el handle del grid permite asignar la celda
            // actual y el del formulario resuelve el layout como en producción.
            Grid.CreateControl();
            Form.CreateControl();
            Form.PerformLayout();
            System.Windows.Forms.Application.DoEvents();

            TxtBuscar = Campo<TextBox>("txtBuscar");
            BtnSiguiente = Campo<Button>("btnSiguiente");
            BtnCerrar = Campo<Button>("btnCerrar");
            LblEstado = Campo<Label>("lblEstado");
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

            try
            {
                if (Grid is { IsDisposed: false })
                    Grid.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            RestaurarGlobales();
            throw;
        }
    }

    public FormBuscarEnGrid Form { get; } = null!;

    public DataGridView Grid { get; } = null!;

    public TextBox TxtBuscar { get; } = null!;

    public Button BtnSiguiente { get; } = null!;

    public Button BtnCerrar { get; } = null!;

    public Label LblEstado { get; } = null!;

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormBuscarEnGrid debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema de #267 no puede validarse.");
        }
    }

    /// <summary>Fija la consulta y ejecuta la búsqueda real, sin mensajes.</summary>
    public void Buscar(string texto)
    {
        TxtBuscar.Text = texto;
        Form.BuscarSiguiente();
    }

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public void AplicarTema()
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormBuscarEnGrid debe exponer AplicarTema() (costura de tema del " +
                "producto); sin ella el tema de #267 no puede validarse.");

        try
        {
            metodo.Invoke(Form, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ═════════════════════════ Instantáneas ═════════════════════════

    /// <summary>
    /// Estado que el tema NO puede alterar: geometría, textos, fuentes,
    /// visibilidad, habilitación, orden, pestañas y las propiedades de marco
    /// del formulario (<c>AcceptButton</c> incluido).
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
            $"|modal={Form.Modal}|dialog={Form.DialogResult}" +
            $"|acceptsame={ReferenceEquals(Form.AcceptButton, BtnSiguiente)}" +
            $"|cancelsame={ReferenceEquals(Form.CancelButton, BtnCerrar)}",
        };

        CapturarControles(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    /// <summary>
    /// Apariencia, datos, selección y celda actual del grid anfitrión. El tema
    /// del buscador no es dueño de NINGUNA de estas propiedades.
    /// </summary>
    public string CapturarGrid()
    {
        var lineas = new List<string>
        {
            $"grid|back={Argb(Grid.BackColor)}|fore={Argb(Grid.ForeColor)}" +
            $"|background={Argb(Grid.BackgroundColor)}|line={Argb(Grid.GridColor)}" +
            $"|border={Grid.BorderStyle}|rowheaders={Grid.RowHeadersVisible}" +
            $"|colheaders={Grid.ColumnHeadersVisible}|headervisual={Grid.EnableHeadersVisualStyles}" +
            $"|headerheight={Grid.ColumnHeadersHeight}" +
            $"|headerheightmode={Grid.ColumnHeadersHeightSizeMode}" +
            $"|rowtemplate={Grid.RowTemplate.Height}" +
            $"|autocols={Grid.AutoSizeColumnsMode}|autorows={Grid.AutoSizeRowsMode}" +
            $"|allowadd={Grid.AllowUserToAddRows}|allowdel={Grid.AllowUserToDeleteRows}" +
            $"|readonly={Grid.ReadOnly}|selection={Grid.SelectionMode}" +
            $"|multi={Grid.MultiSelect}|edit={Grid.EditMode}" +
            $"|rows={Grid.Rows.Count}|cols={Grid.Columns.Count}" +
            $"|current={CeldaActual()}|first={PrimeraFilaVisible()}",
            $"style|default={Estilo(Grid.DefaultCellStyle)}",
            $"style|alternating={Estilo(Grid.AlternatingRowsDefaultCellStyle)}",
            $"style|rows={Estilo(Grid.RowsDefaultCellStyle)}",
            $"style|colheaders={Estilo(Grid.ColumnHeadersDefaultCellStyle)}",
            $"style|rowheaders={Estilo(Grid.RowHeadersDefaultCellStyle)}",
            $"select|cells={CeldasSeleccionadas()}" +
            $"|rows={FilasSeleccionadas()}|cols={ColumnasSeleccionadas()}",
        };

        foreach (DataGridViewColumn columna in Grid.Columns)
        {
            lineas.Add(
                $"col|{columna.Index}|name={Texto(columna.Name)}" +
                $"|header={Texto(columna.HeaderText)}|visible={columna.Visible}" +
                $"|width={columna.Width}|min={columna.MinimumWidth}" +
                $"|autosize={columna.AutoSizeMode}|sort={columna.SortMode}" +
                $"|readonly={columna.ReadOnly}|frozen={columna.Frozen}" +
                $"|resizable={columna.Resizable}" +
                $"|style={Estilo(columna.DefaultCellStyle)}");
        }

        foreach (DataGridViewRow fila in Grid.Rows)
        {
            lineas.Add(
                $"row|{fila.Index}|height={fila.Height}|min={fila.MinimumHeight}" +
                $"|visible={fila.Visible}|readonly={fila.ReadOnly}" +
                $"|header={Texto(Convert.ToString(fila.HeaderCell.Value, CultureInfo.InvariantCulture))}");

            foreach (DataGridViewCell celda in fila.Cells)
            {
                DataGridViewCellStyle estilo = celda.InheritedStyle;
                lineas.Add(
                    $"cell|{fila.Index},{celda.ColumnIndex}" +
                    $"|value={Texto(Convert.ToString(celda.Value, CultureInfo.InvariantCulture))}" +
                    $"|selected={celda.Selected}" +
                    $"|back={Argb(estilo.BackColor)}|fore={Argb(estilo.ForeColor)}" +
                    $"|selback={Argb(estilo.SelectionBackColor)}" +
                    $"|selfore={Argb(estilo.SelectionForeColor)}" +
                    $"|font={FirmaFuente(estilo.Font)}");
            }
        }

        return string.Join("\n", lineas);
    }

    /// <summary>Contenido del buscador y de su estado, ajeno al tema.</summary>
    public string CapturarTextos()
        => $"titulo={Texto(Form.Text)}|consulta={Texto(TxtBuscar.Text)}" +
           $"|estado={Texto(LblEstado.Text)}|siguiente={Texto(BtnSiguiente.Text)}" +
           $"|cerrar={Texto(BtnCerrar.Text)}";

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form =>
                $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}" +
                $"|{form.IsDisposed}|{form.Modal}")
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
            try
            {
                if (Grid is { IsDisposed: false })
                    Grid.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                RestaurarGlobales();
            }
        }
    }

    // ═════════════════════════ Infraestructura de aserción ═════════════════════════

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

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    // ═════════════════════════ Helpers privados ═════════════════════════

    private static DataGridView CrearGrid()
    {
        var grid = new DataGridView
        {
            Name = "dgvAnfitrionBuscar",
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            MultiSelect = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackgroundColor = Color.FromArgb(0x12, 0x34, 0x56),
            GridColor = Color.FromArgb(0x65, 0x43, 0x21),
            RowTemplate = { Height = 24 },
        };

        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colConcepto",
            HeaderText = "Concepto",
            Width = 140,
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colDetalle",
            HeaderText = "Detalle",
            Width = 160,
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colImporte",
            HeaderText = "Importe",
            Width = 90,
        });
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colOculto",
            HeaderText = "Oculto",
            Width = 120,
            Visible = false,
        });

        var estiloCeldas = grid.DefaultCellStyle;
        estiloCeldas.BackColor = Color.FromArgb(0xF1, 0xF2, 0xF3);
        estiloCeldas.ForeColor = Color.FromArgb(0x21, 0x31, 0x41);
        estiloCeldas.SelectionBackColor = Color.FromArgb(0xB1, 0xC2, 0xD3);
        estiloCeldas.SelectionForeColor = Color.FromArgb(0x05, 0x15, 0x25);
        grid.DefaultCellStyle = estiloCeldas;

        var estiloAlterno = grid.AlternatingRowsDefaultCellStyle;
        estiloAlterno.BackColor = Color.FromArgb(0xE1, 0xE2, 0xE3);
        grid.AlternatingRowsDefaultCellStyle = estiloAlterno;

        grid.EnableHeadersVisualStyles = false;
        var estiloCabeceras = grid.ColumnHeadersDefaultCellStyle;
        estiloCabeceras.BackColor = Color.FromArgb(0xD1, 0xD2, 0xD3);
        estiloCabeceras.ForeColor = Color.FromArgb(0x31, 0x41, 0x51);
        grid.ColumnHeadersDefaultCellStyle = estiloCabeceras;

        grid.Rows.Add("Alcantarillado", "Tramo norte", "100", "AGUJA-OCULTA");
        grid.Rows.Add("Pavimento", "Tramo sur", "200", "oculto");
        grid.Rows.Add("Senalizacion", "Tramo norte", "300", "secreto");

        return grid;
    }

    private T Campo<T>(string nombre) where T : class
    {
        FieldInfo? campo = typeof(FormBuscarEnGrid).GetField(
            nombre,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        if (campo?.GetValue(Form) is T valor)
            return valor;

        throw new AssertFailedException(
            $"No existe el campo '{nombre}' de tipo {typeof(T).Name} en " +
            $"{nameof(FormBuscarEnGrid)}.");
    }

    private static void CapturarControles(Control padre, string ruta, ICollection<string> lineas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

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
            };

            switch (hijo)
            {
                case TextBox caja:
                    partes.Add($"border={caja.BorderStyle}");
                    partes.Add($"multiline={caja.Multiline}");
                    partes.Add($"readonly={caja.ReadOnly}");
                    break;
                case Label etiqueta:
                    partes.Add($"align={etiqueta.TextAlign}");
                    partes.Add($"autellipsis={etiqueta.AutoEllipsis}");
                    break;
                case Button boton:
                    partes.Add($"dialog={boton.DialogResult}");
                    break;
            }

            lineas.Add(string.Join(":", partes));
            CapturarControles(hijo, rutaHija, lineas);
        }
    }

    private string CeldaActual()
        => Grid.CurrentCell is null
            ? "<null>"
            : $"{Grid.CurrentCell.RowIndex},{Grid.CurrentCell.ColumnIndex}";

    private string PrimeraFilaVisible()
    {
        try
        {
            return Grid.FirstDisplayedScrollingRowIndex
                .ToString(CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException)
        {
            return "<unavailable>";
        }
    }

    private string CeldasSeleccionadas()
        => string.Join(
            ";",
            Grid.SelectedCells
                .Cast<DataGridViewCell>()
                .OrderBy(celda => celda.RowIndex)
                .ThenBy(celda => celda.ColumnIndex)
                .Select(celda => $"{celda.RowIndex},{celda.ColumnIndex}"));

    private string FilasSeleccionadas()
        => string.Join(
            ";",
            Grid.SelectedRows
                .Cast<DataGridViewRow>()
                .OrderBy(fila => fila.Index)
                .Select(fila => fila.Index.ToString(CultureInfo.InvariantCulture)));

    private string ColumnasSeleccionadas()
        => string.Join(
            ";",
            Grid.SelectedColumns
                .Cast<DataGridViewColumn>()
                .OrderBy(columna => columna.Index)
                .Select(columna => columna.Index.ToString(CultureInfo.InvariantCulture)));

    private static string Estilo(DataGridViewCellStyle estilo)
        => $"back={Argb(estilo.BackColor)}|fore={Argb(estilo.ForeColor)}" +
           $"|selback={Argb(estilo.SelectionBackColor)}" +
           $"|selfore={Argb(estilo.SelectionForeColor)}" +
           $"|font={FirmaFuente(estilo.Font)}|align={estilo.Alignment}" +
           $"|wrap={estilo.WrapMode}|padding={PaddingTexto(estilo.Padding)}" +
           $"|null={Texto(Convert.ToString(estilo.NullValue, CultureInfo.InvariantCulture))}";

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormBuscarEnGrid)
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

    private void RestaurarGlobales()
    {
        SoproTheme.InitializePalette(_presetPrevio);
        CultureInfo.CurrentCulture = _culturaPrevia;
        CultureInfo.CurrentUICulture = _culturaUiPrevia;
    }

    private static string BoundsTexto(Rectangle bounds)
        => $"{bounds.X},{bounds.Y},{bounds.Width},{bounds.Height}";

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    private static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    private static string PaddingTexto(Padding padding)
        => $"{padding.Left},{padding.Top},{padding.Right},{padding.Bottom}";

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
