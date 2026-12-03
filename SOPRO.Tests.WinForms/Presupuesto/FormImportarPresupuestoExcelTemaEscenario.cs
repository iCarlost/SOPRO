using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Presupuesto;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Escenario de los tests de tema de <see cref="FormImportarPresupuestoExcel"/>
/// (issue #251). Construye el diálogo real con el constructor sin parámetros,
/// sin <c>Show</c>/<c>ShowDialog</c>, sin archivos Excel, sin servicio de
/// importación y sin persistencia. La vista previa se simula con un
/// <see cref="DataTable"/> en memoria y el grid de agrupadores con una lista de
/// DTOs enlazada a su <see cref="BindingSource"/>; nunca se abre un
/// <c>OpenFileDialog</c>.
///
/// La costura de tema se descubre por reflexión (<c>AplicarTema</c> y alias).
/// Si la lane de producto no la expone, el test falla con un mensaje explícito;
/// nunca se simula el tema ni se marca Inconclusive.
///
/// La paleta es GLOBAL al proceso: cada instancia restaura el preset previo al
/// liberar.
/// </summary>
internal sealed class FormImportarPresupuestoExcelTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaImportarPresupuesto",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly SoproTemaPreset _presetPrevio;

    public FormImportarPresupuestoExcelTemaEscenario(SoproTemaPreset preset)
    {
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Formulario = new FormImportarPresupuestoExcel();
            // Sin Show/ShowDialog: sólo se crea el handle para que el enlace de
            // datos de los grids resuelva columnas y filas.
            Formulario.CreateControl();
            Formulario.PerformLayout();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public FormImportarPresupuestoExcel Formulario { get; }

    public DataTable? TablaVistaPrevia { get; private set; }

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormImportarPresupuestoExcel debe exponer AplicarTema() (costura de " +
                "tema del producto); sin ella el tema no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Formulario);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormImportarPresupuestoExcel formulario)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormImportarPresupuestoExcel debe exponer AplicarTema() (costura de " +
                "tema del producto); sin ella el tema no puede validarse.");

        try
        {
            metodo.Invoke(formulario, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    // ─────────────────────────── Controles con nombre ───────────────────────────

    public Panel PanelTop => Buscar<Panel>("panelTop");

    public Panel PanelArchivo => Buscar<Panel>("panelArchivo");

    public Panel PanelMapeo => Buscar<Panel>("panelMapeo");

    public Panel PanelAgrupadores => Buscar<Panel>("panelAgrupadores");

    public Label LblTitulo => Buscar<Label>("lblTitulo");

    public Label LblArchivo => Buscar<Label>("lblArchivo");

    public Label LblHoja => Buscar<Label>("lblHoja");

    public Label LblClave => Buscar<Label>("lblClave");

    public Label LblDescripcion => Buscar<Label>("lblDescripcion");

    public Label LblUnidad => Buscar<Label>("lblUnidad");

    public Label LblCantidad => Buscar<Label>("lblCantidad");

    public Label LblTipo => Buscar<Label>("lblTipo");

    public Label LblAyuda => Buscar<Label>("lblAyuda");

    public Label LblAgrupadores => Buscar<Label>("lblAgrupadores");

    public TextBox TxtRutaArchivo => Buscar<TextBox>("txtRutaArchivo");

    public ComboBox CmbHojas => Buscar<ComboBox>("cmbHojas");

    public ComboBox CmbClave => Buscar<ComboBox>("cmbClave");

    public ComboBox CmbDescripcion => Buscar<ComboBox>("cmbDescripcion");

    public ComboBox CmbUnidad => Buscar<ComboBox>("cmbUnidad");

    public ComboBox CmbCantidad => Buscar<ComboBox>("cmbCantidad");

    public ComboBox CmbTipo => Buscar<ComboBox>("cmbTipo");

    public CheckBox ChkPrimeraFila => Buscar<CheckBox>("chkPrimeraFilaEncabezados");

    public Button BtnExaminar => Buscar<Button>("btnExaminar");

    public Button BtnRecargar => Buscar<Button>("btnRecargar");

    public Button BtnImportar => Buscar<Button>("btnImportar");

    public Button BtnCancelar => Buscar<Button>("btnCancelar");

    public IEnumerable<Button> Botones => new[] { BtnExaminar, BtnRecargar, BtnImportar, BtnCancelar };

    public IEnumerable<ComboBox> CombosMapeo =>
        new[] { CmbClave, CmbDescripcion, CmbUnidad, CmbCantidad, CmbTipo };

    public DataGridView DgvPreview => Buscar<DataGridView>("dgvPreview");

    public DataGridView DgvAgrupadores => Buscar<DataGridView>("dgvAgrupadores");

    public SplitContainer Split => Buscar<SplitContainer>("splitContainer");

    public StatusStrip StatusStrip => Buscar<StatusStrip>("statusStrip");

    public ToolStripStatusLabel LblStatus
        => StatusStrip.Items.OfType<ToolStripStatusLabel>()
               .FirstOrDefault(item => string.Equals(item.Name, "lblStatus", StringComparison.Ordinal))
           ?? throw new AssertFailedException("No se encontró el ítem de estado 'lblStatus'.");

    public T Buscar<T>(string nombre) where T : Control
    {
        Control? control = Formulario.Controls.Find(nombre, searchAllChildren: true).FirstOrDefault()
            ?? throw new AssertFailedException($"No se encontró el control '{nombre}'.");

        return control as T
            ?? throw new AssertFailedException(
                $"El control '{nombre}' es {control.GetType().FullName}, no {typeof(T).FullName}.");
    }

    // ─────────────────────── Sembrado sin archivos ni servicios ───────────────────────

    /// <summary>
    /// Vista previa en memoria: columnas dinámicas generadas por el grid y
    /// filas de datos. No interviene el servicio de Excel ni el sistema de
    /// archivos.
    /// </summary>
    public DataTable SembrarVistaPrevia()
    {
        TablaVistaPrevia?.Dispose();

        var tabla = new DataTable("VistaPrevia");
        tabla.Columns.Add("Clave", typeof(string));
        tabla.Columns.Add("Descripción", typeof(string));
        tabla.Columns.Add("Unidad", typeof(string));
        tabla.Columns.Add("Cantidad", typeof(decimal));
        tabla.Columns.Add("Tipo", typeof(string));

        tabla.Rows.Add("A-01", "Excavación", "m3", 12.5m, "Capitulo");
        tabla.Rows.Add("A-02", "Cimentación", "m2", 8m, "Subcapitulo");
        tabla.Rows.Add("A-03", "Relleno", "m3", 30m, string.Empty);

        TablaVistaPrevia = tabla;
        DgvPreview.DataSource = tabla;
        Formulario.CreateControl();
        Formulario.PerformLayout();
        return tabla;
    }

    /// <summary>
    /// Grid de agrupadores con datos: usa el <see cref="BindingSource"/> real
    /// del diálogo. Los valores del combo pertenecen a los ítems del propio
    /// grid para evitar <c>DataError</c>.
    /// </summary>
    public IReadOnlyList<BudgetExcelImportRowDto> SembrarAgrupadores()
    {
        var filas = new[]
        {
            new BudgetExcelImportRowDto
            {
                SourceRowNumber = 4,
                Clave = "CAP-1",
                Descripcion = "Preliminares",
                TipoTexto = "Capitulo",
                EsAgrupadorDetectado = true,
            },
            new BudgetExcelImportRowDto
            {
                SourceRowNumber = 9,
                Clave = "SUB-1",
                Descripcion = "Limpieza",
                TipoTexto = "No importar",
                EsAgrupadorDetectado = true,
            },
        };

        var binding = DgvAgrupadores.DataSource as BindingSource
            ?? throw new AssertFailedException(
                "El grid de agrupadores debe conservar su BindingSource.");

        binding.DataSource = filas;
        Formulario.CreateControl();
        Formulario.PerformLayout();
        return filas;
    }

    /// <summary>
    /// Estado funcional representativo: ruta escrita, hoja elegida, casilla
    /// desmarcada, mapeos seleccionados y filas importadas ya cargadas. Ninguna
    /// asignación abre archivos ni dispara manejadores que muestren
    /// <c>MessageBox</c> (la ruta no existe y no se pulsa ningún botón).
    /// </summary>
    public void SembrarEstadoFuncional()
    {
        // Primero la casilla (ruta vacía: el handler no recarga nada).
        ChkPrimeraFila.Checked = false;

        CmbHojas.Items.Clear();
        CmbHojas.Items.Add("Hoja1");
        CmbHojas.Items.Add("Hoja2");
        CmbHojas.SelectedIndex = 1; // ruta aún vacía: no hay recarga.

        TxtRutaArchivo.Text = "C:\\datos\\presupuesto-demo.xlsx";

        int índice = 1;
        foreach (ComboBox combo in CombosMapeo)
        {
            combo.Items.Clear();
            combo.Items.Add("(No importar)");
            combo.Items.Add("Clave");
            combo.Items.Add("Descripción");
            combo.Items.Add("Unidad");
            combo.Items.Add("Cantidad");
            combo.Items.Add("Tipo");
            combo.SelectedIndex = índice;
            índice++;
        }

        var filas = new List<BudgetExcelImportRowDto>
        {
            new()
            {
                SourceRowNumber = 2,
                Clave = "A-01",
                Descripcion = "Excavación",
                Unidad = "m3",
                Cantidad = 12.5m,
                TipoTexto = "Concepto",
            },
            new()
            {
                SourceRowNumber = 3,
                Clave = "A-02",
                Descripcion = "Cimentación",
                Unidad = "m2",
                Cantidad = 8m,
                TipoTexto = "Concepto",
            },
        };

        typeof(FormImportarPresupuestoExcel)
            .GetProperty(nameof(FormImportarPresupuestoExcel.FilasImportadas))!
            .SetValue(Formulario, filas);
    }

    // ─────────────────────────── Snapshots ───────────────────────────

    /// <summary>
    /// Contrato visual: colores, fuentes, textos, estados nativos y estilos de
    /// grid. Reaplicar el tema debe dejarlo idéntico.
    /// </summary>
    public string CapturarContratoVisual()
    {
        var líneas = new SortedDictionary<string, string>(StringComparer.Ordinal);
        CapturarVisual(Formulario, "form", líneas);
        CapturarVisuales(Formulario, "root", líneas);
        CapturarVisualGrid(DgvPreview, "preview", líneas);
        CapturarVisualGrid(DgvAgrupadores, "agrupadores", líneas);
        return string.Join("\n", líneas.Select(par => $"{par.Key}={par.Value}"));
    }

    /// <summary>
    /// Estructura que el tema no puede alterar: geometría, docking/anclas,
    /// tabulación, textos, fuentes, visibilidad, columnas (incluido el combo),
    /// filas, enlace de datos y banderas del diálogo.
    /// </summary>
    public string CapturarEstructura()
    {
        var líneas = new List<string>
        {
            $"form|client={SizeTexto(Formulario.ClientSize)}|size={SizeTexto(Formulario.Size)}" +
            $"|min={SizeTexto(Formulario.MinimumSize)}|max={SizeTexto(Formulario.MaximumSize)}" +
            $"|autoscale={Formulario.AutoScaleMode}|dims={SizeFTexto(Formulario.AutoScaleDimensions)}" +
            $"|padding={PaddingTexto(Formulario.Padding)}|margin={PaddingTexto(Formulario.Margin)}" +
            $"|border={Formulario.FormBorderStyle}|start={Formulario.StartPosition}" +
            $"|state={Formulario.WindowState}|maximize={Formulario.MaximizeBox}" +
            $"|minimize={Formulario.MinimizeBox}|controlbox={Formulario.ControlBox}" +
            $"|taskbar={Formulario.ShowInTaskbar}|topmost={Formulario.TopMost}" +
            $"|text={Texto(Formulario.Text)}|font={FirmaFuente(Formulario.Font)}" +
            $"|dialog={Formulario.DialogResult}" +
            $"|accept={(Formulario.AcceptButton as Control)?.Text ?? "<null>"}" +
            $"|cancel={(Formulario.CancelButton as Control)?.Text ?? "<null>"}",
            $"split|dist={Split.SplitterDistance}|fixed={Split.FixedPanel}" +
            $"|isFixed={Split.IsSplitterFixed}|orientation={Split.Orientation}" +
            $"|panel1={BoundsTexto(Split.Panel1.Bounds)}|panel2={BoundsTexto(Split.Panel2.Bounds)}" +
            $"|collapsed1={Split.Panel1Collapsed}|collapsed2={Split.Panel2Collapsed}" +
            $"|min1={Split.Panel1MinSize}|min2={Split.Panel2MinSize}|width={Split.SplitterWidth}",
        };

        CapturarControles(Formulario, "root", líneas);
        CapturarEstructuraGrid(DgvPreview, "preview", líneas);
        CapturarEstructuraGrid(DgvAgrupadores, "agrupadores", líneas);

        return string.Join("\n", líneas.OrderBy(l => l, StringComparer.Ordinal));
    }

    /// <summary>
    /// Estado funcional: filas importadas, casilla de encabezado, mapeos,
    /// hoja/ruta, panel de agrupadores oculto, textos de estado, botones y
    /// datos enlazados de ambos grids.
    /// </summary>
    public string CapturarEstadoFuncional()
    {
        var líneas = new List<string>
        {
            $"form|dialog={Formulario.DialogResult}" +
            $"|accept={(Formulario.AcceptButton as Control)?.Name ?? "<null>"}" +
            $"|cancel={(Formulario.CancelButton as Control)?.Name ?? "<null>"}" +
            $"|status={Texto(LblStatus.Text)}|statusback={Argb(StatusStrip.BackColor)}",
            $"archivo|ruta={Texto(TxtRutaArchivo.Text)}" +
            $"|hojaIndex={CmbHojas.SelectedIndex}|hoja={Texto(CmbHojas.SelectedItem?.ToString())}" +
            $"|hojas={Join(CmbHojas.Items)}",
            $"checkbox|checked={ChkPrimeraFila.Checked}|text={Texto(ChkPrimeraFila.Text)}",
            $"agrupadoresPanel|visible={PanelAgrupadores.Visible}",
            $"importadas|{SerializarFilas(Formulario.FilasImportadas)}",
        };

        foreach (ComboBox combo in CombosMapeo)
        {
            líneas.Add(
                $"mapeo|{combo.Name}|index={combo.SelectedIndex}" +
                $"|selected={Texto(combo.SelectedItem?.ToString())}|items={Join(combo.Items)}");
        }

        foreach (Button boton in Botones)
        {
            líneas.Add(
                $"boton|{boton.Name}|text={Texto(boton.Text)}|dialog={boton.DialogResult}" +
                $"|enabled={boton.Enabled}|visible={boton.Visible}");
        }

        líneas.Add($"previewEnlace|{DescribirEnlace(DgvPreview)}");
        líneas.Add($"agrupadoresEnlace|{DescribirEnlace(DgvAgrupadores)}");
        líneas.Add($"previewDatos|{SerializarFilasGrid(DgvPreview)}");
        líneas.Add($"agrupadoresDatos|{SerializarFilasGrid(DgvAgrupadores)}");

        return string.Join("\n", líneas.OrderBy(l => l, StringComparer.Ordinal));
    }

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form => $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    public static void AssertarContraste(Color frente, Color fondo, double mínimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= mínimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {mínimo:F1}:1)");
    }

    public static Color FondoEfectivo(Control control)
    {
        Control? actual = control;
        while (actual is not null)
        {
            Color fondo = actual.BackColor;
            if (!fondo.IsEmpty && fondo != Color.Transparent)
                return fondo;

            actual = actual.Parent;
        }

        return SystemColors.Control;
    }

    public static string Argb(Color color)
        => color.IsEmpty ? "<empty>" : color.ToArgb().ToString(CultureInfo.InvariantCulture);

    public static string FirmaFuente(Font? fuente)
        => fuente is null
            ? string.Empty
            : $"{fuente.Name}|{fuente.Size.ToString(CultureInfo.InvariantCulture)}|" +
              $"{fuente.Style}|{fuente.Unit}|{fuente.GdiCharSet}";

    public static string FirmaEstilo(DataGridViewCellStyle estilo)
        => $"{Argb(estilo.BackColor)}|{Argb(estilo.ForeColor)}" +
           $"|{Argb(estilo.SelectionBackColor)}|{Argb(estilo.SelectionForeColor)}" +
           $"|{FirmaFuente(estilo.Font)}|{estilo.Alignment}|{estilo.WrapMode}|{estilo.Format}";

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
            Formulario.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }

        TablaVistaPrevia?.Dispose();
        SoproTheme.InitializePalette(_presetPrevio);
    }

    // ─────────────────────────── Infraestructura ───────────────────────────

    private static void CapturarVisual(
        Control control,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[$"{clave}.back"] = Argb(control.BackColor);
        valores[$"{clave}.fore"] = Argb(control.ForeColor);
        valores[$"{clave}.font"] = FirmaFuente(control.Font);
        valores[$"{clave}.visible"] = control.Visible.ToString();
        valores[$"{clave}.enabled"] = control.Enabled.ToString();
        valores[$"{clave}.text"] = Texto(control.Text);
        valores[$"{clave}.flat"] = control is Button boton
            ? $"{boton.FlatStyle}|{boton.FlatAppearance.BorderSize}|" +
              $"{Argb(boton.FlatAppearance.BorderColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseOverBackColor)}|" +
              $"{Argb(boton.FlatAppearance.MouseDownBackColor)}|" +
              $"{boton.UseVisualStyleBackColor}|{boton.DialogResult}"
            : string.Empty;
    }

    private static void CapturarVisuales(
        Control padre,
        string ruta,
        IDictionary<string, string> valores)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            CapturarVisual(hijo, rutaHija, valores);

            if (hijo is DataGridView)
                continue;

            CapturarVisuales(hijo, rutaHija, valores);
        }
    }

    private static void CapturarVisualGrid(
        DataGridView grid,
        string clave,
        IDictionary<string, string> valores)
    {
        valores[$"{clave}.background"] = Argb(grid.BackgroundColor);
        valores[$"{clave}.line"] = Argb(grid.GridColor);
        valores[$"{clave}.headersVisuales"] = grid.EnableHeadersVisualStyles.ToString();
        valores[$"{clave}.columnHeaders"] = FirmaEstilo(grid.ColumnHeadersDefaultCellStyle);
        valores[$"{clave}.rowHeaders"] = FirmaEstilo(grid.RowHeadersDefaultCellStyle);
        valores[$"{clave}.body"] = FirmaEstilo(grid.DefaultCellStyle);
        valores[$"{clave}.zebra"] = FirmaEstilo(grid.AlternatingRowsDefaultCellStyle);

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>())
        {
            valores[$"{clave}.col.{columna.Name}.estilo"] = FirmaEstilo(columna.DefaultCellStyle);
        }
    }

    private void CapturarControles(Control padre, string ruta, ICollection<string> líneas)
    {
        foreach (Control hijo in padre.Controls)
        {
            string nombre = string.IsNullOrEmpty(hijo.Name)
                ? $"#{padre.Controls.GetChildIndex(hijo)}"
                : hijo.Name;
            string rutaHija = $"{ruta}/{nombre}";

            líneas.Add(
                $"ctrl|{rutaHija}|type={hijo.GetType().FullName}" +
                $"|index={padre.Controls.GetChildIndex(hijo)}" +
                $"|bounds={BoundsTexto(hijo.Bounds)}|client={SizeTexto(hijo.ClientSize)}" +
                $"|min={SizeTexto(hijo.MinimumSize)}|max={SizeTexto(hijo.MaximumSize)}" +
                $"|margin={PaddingTexto(hijo.Margin)}|padding={PaddingTexto(hijo.Padding)}" +
                $"|dock={hijo.Dock}|anchor={hijo.Anchor}" +
                $"|tab={hijo.TabIndex}|tabstop={hijo.TabStop}" +
                $"|visible={hijo.Visible}|enabled={hijo.Enabled}|autosize={hijo.AutoSize}" +
                $"|text={Texto(hijo.Text)}|font={FirmaFuente(hijo.Font)}" +
                $"|border={(hijo as Panel)?.BorderStyle.ToString() ?? string.Empty}" +
                $"|value={ValorControl(hijo)}");

            if (hijo is DataGridView)
                continue;

            CapturarControles(hijo, rutaHija, líneas);
        }
    }

    private static string ValorControl(Control control)
        => control switch
        {
            CheckBox casilla => casilla.Checked.ToString(),
            ComboBox combo => $"{combo.SelectedIndex}:{Texto(combo.SelectedItem?.ToString())}:{combo.Items.Count}",
            TextBox texto => Texto(texto.Text),
            Button boton => boton.DialogResult.ToString(),
            _ => string.Empty,
        };

    private static void CapturarEstructuraGrid(
        DataGridView grid,
        string clave,
        ICollection<string> líneas)
    {
        líneas.Add(
            $"grid.{clave}|autogenerate={grid.AutoGenerateColumns}|allowAdd={grid.AllowUserToAddRows}" +
            $"|allowDelete={grid.AllowUserToDeleteRows}|readonly={grid.ReadOnly}" +
            $"|selection={grid.SelectionMode}|multi={grid.MultiSelect}" +
            $"|rowHeaders={grid.RowHeadersVisible}|rowHeadersWidth={grid.RowHeadersWidth}" +
            $"|colHeadersMode={grid.ColumnHeadersHeightSizeMode}|colHeadersHeight={grid.ColumnHeadersHeight}" +
            $"|rowTemplate={grid.RowTemplate.Height}|border={grid.BorderStyle}" +
            $"|columns={grid.Columns.Count}|rows={grid.Rows.Count}");

        foreach (DataGridViewColumn columna in grid.Columns.Cast<DataGridViewColumn>())
        {
            string combo = columna is DataGridViewComboBoxColumn c
                ? $"{c.FlatStyle}|{c.DisplayStyle}|{Join(c.Items)}|{Texto(c.HeaderText)}"
                : string.Empty;

            líneas.Add(
                $"grid.{clave}.col|{columna.Name}|index={columna.Index}" +
                $"|display={columna.DisplayIndex}|width={columna.Width}|visible={columna.Visible}" +
                $"|readonly={columna.ReadOnly}|frozen={columna.Frozen}" +
                $"|header={Texto(columna.HeaderText)}|sort={columna.SortMode}" +
                $"|autosize={columna.AutoSizeMode}|type={columna.GetType().FullName}" +
                $"|combo={combo}");
        }

        foreach (DataGridViewRow fila in grid.Rows)
        {
            líneas.Add(
                $"grid.{clave}.row|{fila.Index}|height={fila.Height}|visible={fila.Visible}" +
                $"|selected={fila.Selected}|cells={Join(fila.Cells.Cast<DataGridViewCell>())}");
        }

        líneas.Add(
            $"grid.{clave}.selection|rows={string.Join(",", grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index))}" +
            $"|currentRow={grid.CurrentCell?.RowIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}" +
            $"|currentCol={grid.CurrentCell?.ColumnIndex.ToString(CultureInfo.InvariantCulture) ?? "<null>"}");
    }

    private static string DescribirEnlace(DataGridView grid)
    {
        if (grid.DataSource is DataTable tabla)
        {
            return $"DataTable|{tabla.TableName}|columns={Join(tabla.Columns.Cast<DataColumn>().Select(c => c.ColumnName))}" +
                   $"|rows={tabla.Rows.Count}";
        }

        if (grid.DataSource is BindingSource binding)
        {
            string tipo = binding.DataSource?.GetType().FullName ?? "<null>";
            int cuenta = binding.DataSource is System.Collections.ICollection colección
                ? colección.Count
                : binding.Count;
            return $"BindingSource|{tipo}|count={cuenta}|position={binding.Position}";
        }

        return grid.DataSource?.GetType().FullName ?? "<null>";
    }

    private static string SerializarFilas(IEnumerable<BudgetExcelImportRowDto>? filas)
        => filas is null
            ? "<null>"
            : string.Join(";", filas.Select(f =>
                $"{f.SourceRowNumber}|{Texto(f.Clave)}|{Texto(f.Descripcion)}|{Texto(f.Unidad)}|" +
                $"{f.Cantidad?.ToString(CultureInfo.InvariantCulture) ?? "<null>"}|" +
                $"{Texto(f.TipoTexto)}|{f.EsAgrupadorDetectado}"));

    private static string SerializarFilasGrid(DataGridView grid)
        => string.Join(
            ";",
            grid.Rows.Cast<DataGridViewRow>().Select(fila =>
                $"{fila.Index}:{Join(fila.Cells.Cast<DataGridViewCell>().Select(celda => celda.Value))}"));

    private static string Join(System.Collections.IEnumerable? items)
        => items is null
            ? "<null>"
            : string.Join(",", items.Cast<object?>().Select(item => Texto(item?.ToString())));

    private static string SizeTexto(Size size)
        => $"{size.Width},{size.Height}";

    private static string SizeFTexto(SizeF size)
        => $"{size.Width.ToString(CultureInfo.InvariantCulture)}," +
           $"{size.Height.ToString(CultureInfo.InvariantCulture)}";

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormImportarPresupuestoExcel)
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
}
