using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.Models.ExternalProjects;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Forms;

/// <summary>
/// Escenario de tema de <see cref="FormPreviewImportacionInsumos"/> (issue #261).
/// Construye el formulario REAL con un preview en memoria, sin
/// <c>Show</c>/<c>ShowDialog</c>, sin pulsar botones, sin servicios de
/// importación y sin persistencia. No se dispara <c>Load</c> (sólo ajusta el
/// split) para no registrar el formulario en <c>Application.OpenForms</c>.
///
/// La costura <c>AplicarTema()</c> se descubre por reflexión. Si la lane de
/// producto no la expone, los tests fallan con mensaje explícito; nunca se
/// simula el tema ni se marca Inconclusive. La paleta es GLOBAL al proceso y
/// cada instancia restaura el preset previo al liberar o al fallar.
/// </summary>
internal sealed class FormPreviewImportacionInsumosTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaInsumos",
        "AplicarTemaPreview",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();

    private readonly SoproTemaPreset _presetPrevio;

    public FormPreviewImportacionInsumosTemaEscenario(
        SoproTemaPreset preset,
        bool conConflictos)
    {
        ConConflictos = conConflictos;
        Preview = CrearPreview(conConflictos);
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Form = new FormPreviewImportacionInsumos(Preview);
            Form.CreateControl();
            Form.PerformLayout();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public bool ConConflictos { get; }

    public ExternalInsumoImportPreview Preview { get; }

    public FormPreviewImportacionInsumos Form { get; } = null!;

    public Label Resumen => PreviewImportacionTemaSoporte.Descendientes<Label>(Form).Single();

    public GroupBox GrupoItems =>
        PreviewImportacionTemaSoporte.BuscarPorTexto<GroupBox>(Form, "Elementos seleccionados");

    public GroupBox GrupoConflictos =>
        PreviewImportacionTemaSoporte.BuscarPorTexto<GroupBox>(Form, "Conflictos detectados");

    public ListBox ListaItems =>
        PreviewImportacionTemaSoporte.Descendientes<ListBox>(GrupoItems).Single();

    public ListBox ListaConflictos =>
        PreviewImportacionTemaSoporte.Descendientes<ListBox>(GrupoConflictos).Single();

    public SplitContainer Split => PreviewImportacionTemaSoporte.BuscarUnico<SplitContainer>(Form);

    public Button BtnCancelar => BuscarBoton("Cancelar");

    public Button BtnPrincipal => PreviewImportacionTemaSoporte.Descendientes<Button>(Form)
        .Single(boton => string.Equals(boton.Text, "Importar", StringComparison.Ordinal)
                         || string.Equals(boton.Text, "Mantener ambas (TEMP)", StringComparison.Ordinal));

    public Button BtnReemplazar => BuscarBoton("Reemplazar existentes");

    public IReadOnlyList<Button> Botones =>
        PreviewImportacionTemaSoporte.Descendientes<Button>(Form).ToList();

    public static bool TemaDisponible => SeamAplicarTema is not null;

    public static void RequerirTemaDisponible()
    {
        if (!TemaDisponible)
        {
            throw new AssertFailedException(
                "FormPreviewImportacionInsumos debe exponer AplicarTema() (costura de " +
                "tema del producto); sin ella el tema de #261 no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormPreviewImportacionInsumos formulario)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormPreviewImportacionInsumos debe exponer AplicarTema() (costura de " +
                "tema del producto); sin ella el tema de #261 no puede validarse.");

        try
        {
            metodo.Invoke(formulario, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
        }
    }

    public string CapturarContratoVisual()
    {
        var valores = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["form.back"] = PreviewImportacionTemaSoporte.Argb(Form.BackColor),
            ["form.fore"] = PreviewImportacionTemaSoporte.Argb(Form.ForeColor),
            ["form.font"] = PreviewImportacionTemaSoporte.FirmaFuente(Form.Font),
            ["form.text"] = PreviewImportacionTemaSoporte.Texto(Form.Text),
        };

        PreviewImportacionTemaSoporte.CapturarVisuales(Form, "root", valores);
        return string.Join("\n", valores.Select(par => $"{par.Key}={par.Value}"));
    }

    public string CapturarEstructura()
    {
        var lineas = new List<string>
        {
            $"form|client={PreviewImportacionTemaSoporte.SizeTexto(Form.ClientSize)}" +
            $"|size={PreviewImportacionTemaSoporte.SizeTexto(Form.Size)}" +
            $"|min={PreviewImportacionTemaSoporte.SizeTexto(Form.MinimumSize)}" +
            $"|max={PreviewImportacionTemaSoporte.SizeTexto(Form.MaximumSize)}" +
            $"|autoscale={Form.AutoScaleMode}" +
            $"|dims={PreviewImportacionTemaSoporte.SizeFTexto(Form.AutoScaleDimensions)}" +
            $"|padding={PreviewImportacionTemaSoporte.PaddingTexto(Form.Padding)}" +
            $"|margin={PreviewImportacionTemaSoporte.PaddingTexto(Form.Margin)}" +
            $"|border={Form.FormBorderStyle}|start={Form.StartPosition}|state={Form.WindowState}" +
            $"|maximize={Form.MaximizeBox}|minimize={Form.MinimizeBox}|controlbox={Form.ControlBox}" +
            $"|taskbar={Form.ShowInTaskbar}|topmost={Form.TopMost}|keypreview={Form.KeyPreview}" +
            $"|text={PreviewImportacionTemaSoporte.Texto(Form.Text)}" +
            $"|enabled={Form.Enabled}|visible={Form.Visible}|modal={Form.Modal}" +
            $"|dialog={Form.DialogResult}" +
            $"|accept={(Form.AcceptButton as Control)?.Text ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Text ?? "<null>"}" +
            $"|selectedpolicy={Form.SelectedPolicy?.ToString() ?? "<null>"}",
            $"split|dist={Split.SplitterDistance}|fixed={Split.FixedPanel}|isFixed={Split.IsSplitterFixed}" +
            $"|orientation={Split.Orientation}|panel1={PreviewImportacionTemaSoporte.BoundsTexto(Split.Panel1.Bounds)}" +
            $"|panel2={PreviewImportacionTemaSoporte.BoundsTexto(Split.Panel2.Bounds)}" +
            $"|collapsed1={Split.Panel1Collapsed}|collapsed2={Split.Panel2Collapsed}" +
            $"|min1={Split.Panel1MinSize}|min2={Split.Panel2MinSize}|width={Split.SplitterWidth}",
        };

        PreviewImportacionTemaSoporte.CapturarEstructura(Form, "root", lineas);
        return string.Join("\n", lineas.OrderBy(linea => linea, StringComparer.Ordinal));
    }

    public static List<string> CapturarVentanas()
        => PreviewImportacionTemaSoporte.CapturarVentanas();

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

    private static ExternalInsumoImportPreview CrearPreview(bool conConflictos)
        => new()
        {
            SourceProjectName = conConflictos
                ? "Proyecto externo 261 con conflictos"
                : "Proyecto externo 261 sin conflictos",
            SelectedItems = 5,
            MatrixDependencies = 3,
            MaterialConflicts = conConflictos ? 1 : 0,
            ManoDeObraConflicts = conConflictos ? 1 : 0,
            MaquinariaConflicts = 0,
            HerramientaConflicts = 0,
            MatrizConflicts = conConflictos ? 2 : 0,
            Items =
            {
                "MAT-001 — Cemento gris (kg)",
                "MAT-002 — Arena (m3)",
                "MAT-003 — Grava (m3)",
                "MO-001 — Oficial albañil (jor)",
                "MAQ-001 — Revolvedora (hora)",
            },
            ConflictLines = conConflictos
                ? new List<string>
                {
                    "Material MAT-001 ya existe con otra unidad.",
                    "Mano de obra MO-001 ya existe con otro precio.",
                    "Matriz AUX-261 ya existe en el proyecto destino.",
                }
                : new List<string>(),
        };

    private Button BuscarBoton(string texto)
        => PreviewImportacionTemaSoporte.Descendientes<Button>(Form)
            .Single(boton => string.Equals(boton.Text, texto, StringComparison.Ordinal));

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormPreviewImportacionInsumos)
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
}
