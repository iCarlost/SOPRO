using System;
using System.Collections.Generic;
using System.ComponentModel;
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
/// Escenario de tema de <see cref="FormPreviewImportacionMatrices"/> (issue #261).
/// Construye el formulario REAL con un preview en memoria e invoca el mismo
/// <c>Populate</c> que engancha el <c>Load</c> (por reflexión) para llenar el
/// árbol y las listas sin <c>Show</c>/<c>ShowDialog</c> y sin registrar el
/// formulario en <c>Application.OpenForms</c>; nunca se muestra el diálogo ni
/// se pulsa un botón.
///
/// La costura <c>AplicarTema()</c> se descubre por reflexión. Si la lane de
/// producto no la expone, los tests fallan con mensaje explícito. La paleta es
/// GLOBAL al proceso y cada instancia restaura el preset previo al liberar o al
/// fallar.
/// </summary>
internal sealed class FormPreviewImportacionMatricesTemaEscenario : IDisposable
{
    private static readonly string[] NombresMetodoTema =
    {
        "AplicarTema",
        "AplicarTemaMatrices",
        "AplicarTemaPreview",
        "AplicarTemaFormulario",
        "AplicarTemaDialogo",
        "AplicarTheme",
    };

    private static readonly MethodInfo? SeamAplicarTema = BuscarSeamAplicarTema();
    private static readonly MethodInfo? Populate = typeof(FormPreviewImportacionMatrices).GetMethod(
        "Populate", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly SoproTemaPreset _presetPrevio;

    public FormPreviewImportacionMatricesTemaEscenario(
        SoproTemaPreset preset,
        bool conConflictos)
    {
        ConConflictos = conConflictos;
        Preview = CrearPreview(conConflictos);
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Form = new FormPreviewImportacionMatrices(Preview);
            Form.CreateControl();
            Form.PerformLayout();

            // Sin Show/ShowDialog no se dispara Load por sí solo. Se invoca su
            // handler real desde el EventHandlerList (sin Form.OnLoad, que
            // registraría el formulario en OpenForms); si el runtime cambia la
            // clave, se llama al mismo Populate que ese Load engancha.
            if (!DispararLoad(Form))
            {
                if (Populate is null)
                {
                    throw new AssertFailedException(
                        "FormPreviewImportacionMatrices debe conservar el Load/Populate " +
                        "para ejercitar el contenido sin mostrar el diálogo.");
                }

                Populate.Invoke(Form, null);
            }

            ContenidoCargado = Arbol.Nodes.Count > 0;
            Form.PerformLayout();
        }
        catch
        {
            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public bool ConConflictos { get; }

    public bool ContenidoCargado { get; }

    public ExternalMatrixImportPreview Preview { get; }

    public FormPreviewImportacionMatrices Form { get; } = null!;

    public Label Resumen =>
        PreviewImportacionTemaSoporte.Descendientes<Label>(Form)
            .Single(etiqueta => etiqueta.Text.StartsWith("Matriz:", StringComparison.Ordinal));

    public GroupBox GrupoArbol =>
        PreviewImportacionTemaSoporte.BuscarPorTexto<GroupBox>(Form, "Árbol de dependencias");

    public GroupBox GrupoImpacto =>
        PreviewImportacionTemaSoporte.BuscarPorTexto<GroupBox>(Form, "Impacto de reemplazo");

    public TreeView Arbol => PreviewImportacionTemaSoporte.Descendientes<TreeView>(Form).Single();

    public TabControl Tabs => PreviewImportacionTemaSoporte.BuscarUnico<TabControl>(Form);

    public TabPage PaginaConflictos =>
        Tabs.TabPages.Cast<TabPage>().Single(pagina =>
            string.Equals(pagina.Text, "Conflictos", StringComparison.Ordinal));

    public TabPage PaginaAcciones =>
        Tabs.TabPages.Cast<TabPage>().Single(pagina =>
            string.Equals(pagina.Text, "Plan de importación", StringComparison.Ordinal));

    public ListBox ListaConflictos =>
        PreviewImportacionTemaSoporte.Descendientes<ListBox>(PaginaConflictos).Single();

    public ListBox ListaAcciones =>
        PreviewImportacionTemaSoporte.Descendientes<ListBox>(PaginaAcciones).Single();

    public ListBox ListaImpacto =>
        PreviewImportacionTemaSoporte.Descendientes<ListBox>(GrupoImpacto).Single();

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
                "FormPreviewImportacionMatrices debe exponer AplicarTema() (costura de " +
                "tema del producto); sin ella el tema de #261 no puede validarse.");
        }
    }

    public void AplicarTema() => AplicarTema(Form);

    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    public static void AplicarTema(FormPreviewImportacionMatrices formulario)
    {
        MethodInfo metodo = SeamAplicarTema
            ?? throw new AssertFailedException(
                "FormPreviewImportacionMatrices debe exponer AplicarTema() (costura de " +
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

    /// <summary>Contenido de árbol esperado tras ejecutar el Load real.</summary>
    public static string ArbolEsperado =>
        "MATRIZ AUX-261\n" +
        "  BÁSICO A\n" +
        "    MATERIAL A\n" +
        "    MANO DE OBRA A\n" +
        "  BÁSICO B\n" +
        "    MATERIAL B\n" +
        "    MAQUINARIA B\n" +
        "      HERRAMIENTA B\n" +
        "  CUADRILLA C\n" +
        "    MATERIAL C\n";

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
            $"|acceptsame={ReferenceEquals(Form.AcceptButton, BtnPrincipal)}" +
            $"|cancelsame={ReferenceEquals(Form.CancelButton, BtnCancelar)}" +
            $"|accept={(Form.AcceptButton as Control)?.Text ?? "<null>"}" +
            $"|cancel={(Form.CancelButton as Control)?.Text ?? "<null>"}" +
            $"|selectedpolicy={Form.SelectedPolicy?.ToString() ?? "<null>"}",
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

    private static ExternalMatrixImportPreview CrearPreview(bool conConflictos)
        => new()
        {
            MatrixKey = "AUX-261",
            MatrixDescription = "Matriz auxiliar de prueba",
            SourceProjectName = conConflictos
                ? "Proyecto externo 261 con conflictos"
                : "Proyecto externo 261 sin conflictos",
            TotalMatrices = 3,
            TotalBasicos = 4,
            TotalCuadrillas = 1,
            TotalMateriales = 6,
            TotalManoDeObra = 2,
            TotalMaquinaria = 1,
            TotalHerramientas = 1,
            MaxDepth = 4,
            MatrixConflicts = conConflictos ? 1 : 0,
            MaterialConflicts = conConflictos ? 1 : 0,
            ManoDeObraConflicts = conConflictos ? 1 : 0,
            MaquinariaConflicts = 0,
            HerramientaConflicts = 0,
            DependencyTreeLines =
            {
                "MATRIZ AUX-261",
                "  BÁSICO A",
                "    MATERIAL A",
                "    MANO DE OBRA A",
                "  BÁSICO B",
                "    MATERIAL B",
                "    MAQUINARIA B",
                "      HERRAMIENTA B",
                "  CUADRILLA C",
                "    MATERIAL C",
            },
            ConflictKeyLines = conConflictos
                ? new List<string>
                {
                    "AUX-261 ya existe en el proyecto destino.",
                    "MAT-001 ya existe con otra unidad.",
                    "MO-001 ya existe con otro precio.",
                }
                : new List<string>(),
            ActionSummaryLines = new List<string>
            {
                "Reutilizar MAT-001",
                "Crear MAT-002",
                "Reemplazar AUX-261",
            },
            ImpactSummaryLines = new List<string>
            {
                "3 matrices dependientes",
                "2 conceptos afectados",
                "1 insumo se reemplazará",
            },
        };

    private Button BuscarBoton(string texto)
        => PreviewImportacionTemaSoporte.Descendientes<Button>(Form)
            .Single(boton => string.Equals(boton.Text, texto, StringComparison.Ordinal));

    /// <summary>
    /// Invoca el handler real de <c>Load</c> sin pasar por <c>Form.OnLoad</c>
    /// (que registraría el formulario en <c>Application.OpenForms</c>).
    /// Devuelve false si el runtime no expone la clave del evento.
    /// </summary>
    private static bool DispararLoad(Form formulario)
    {
        PropertyInfo? propiedadEventos = typeof(Component).GetProperty(
            "Events", BindingFlags.Instance | BindingFlags.NonPublic);
        if (propiedadEventos?.GetValue(formulario) is not EventHandlerList eventos)
            return false;

        for (Type? tipo = typeof(Form); tipo is not null && tipo != typeof(object); tipo = tipo.BaseType)
        {
            foreach (FieldInfo campo in tipo.GetFields(
                         BindingFlags.Static | BindingFlags.Public |
                         BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (campo.FieldType != typeof(object)
                    || campo.Name.IndexOf("load", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                object? clave = campo.GetValue(null);
                if (clave is null)
                    continue;

                if (eventos[clave] is EventHandler handler)
                {
                    handler(formulario, EventArgs.Empty);
                    return true;
                }
            }
        }

        return false;
    }

    private static MethodInfo? BuscarSeamAplicarTema()
    {
        MethodInfo[] metodos = typeof(FormPreviewImportacionMatrices)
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
