using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.Application.DTOs.Catalog;
using SOPRO.Core.Entities;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Presupuesto;

/// <summary>
/// Issue #273 — el autocompletado y el preview de APU de
/// <see cref="FormPresupuesto"/> (excluidos de #223) deben vestirse con los
/// tokens de la paleta activa en los tres presets, sin tocar la lógica de
/// selección, posicionamiento, teclado ni el formato de los items.
///
/// Los escenarios construyen el <see cref="FormPresupuesto"/> real con SQLite
/// temporal. No se muestra la ventana ni se ejecuta la búsqueda de catálogo:
/// la fuente de la lista se fija a mano igual que lo hace
/// <c>MostrarAutocompleteApuParaTexto</c>.
/// </summary>
[STATestClass]
[DoNotParallelize] // Paleta global y controles WinForms.
public class FormPresupuestoAutocompleteApuTemaTests
{
    [TestInitialize]
    public void VerificarApartmentState()
    {
        Assert.AreEqual(
            System.Threading.ApartmentState.STA,
            System.Threading.Thread.CurrentThread.GetApartmentState(),
            "Las pruebas que construyen FormPresupuesto deben ejecutarse en STA.");
    }

    // ═════════════════════════════ Tokens ═════════════════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Tema_VisteAutocompleteYPreviewConTokensDelPreset(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset, configurarTitulo: false);
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

        AssertTokens(escenario, paleta);

        // El tema es re-aplicable: perder los colores y volver a invocarlo los
        // restituye, y dos pasadas no acumulan pintados.
        ListBox lista = Autocomplete(escenario);
        Panel preview = Preview(escenario);
        lista.BackColor = Color.Red;
        preview.BackColor = Color.Red;
        Titulo(escenario).ForeColor = Color.Red;

        escenario.AplicarTemaDosVeces();

        AssertTokens(escenario, paleta);
        AssertSuscripcionesUnicas(lista, preview);
    }
    // ════════════════════════════ Contraste ════════════════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Contraste_TextoDelAutocompleteYPreviewCumpleWCAGAA(string presetId)
    {
        SoproTemaPaleta paleta = SoproTheme.GetPalette(Preset(presetId));

        AssertContrast(paleta.Ink2, paleta.Surface, 4.5, "texto de la lista y de la consola");
        AssertContrast(paleta.Ink, paleta.Surface, 4.5, "título del preview");
        AssertContrast(paleta.Ink2, paleta.Surface, 4.5, "meta del preview");
        AssertContrast(paleta.Muted, paleta.Surface, 4.5, "proyecto y rótulo de componentes");
        AssertContrast(paleta.BrandMd, paleta.Surface, 4.5, "costo directo del preview");

        // Texto sobre la fila resaltada: el primer plano del tema sobre el
        // tinte de selección del grid.
        AssertContrast(paleta.OnSelection, paleta.SelBg, 4.5, "texto de la fila resaltada");

        // La fila resaltada debe distinguirse del reposo (no es decoración).
        Assert.AreNotEqual(paleta.SelBg.ToArgb(), paleta.Surface.ToArgb(),
            $"{presetId}: la selección del autocompletado no puede fundirse con la superficie.");
    }

    // ═════════════════════════════ Estados ═════════════════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Estados_FilaResaltadaReposoYFocoSePintanConLosTokens(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        using var escenario = new PresupuestoTemaEscenario(preset, configurarTitulo: false);
        escenario.AplicarTema();
        SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);
        ListBox lista = Autocomplete(escenario);

        lista.CreateControl();
        lista.DataSource = new List<CatalogSearchResultDto>
        {
            new()
            {
                Clave = "APU-001",
                Descripcion = "Concreto 210",
                NombreProyecto = "Proy",
                EsActual = true,
                TipoMatriz = TipoMatriz.APU,
            },
        };
        Assert.AreEqual(1, lista.Items.Count, "Precondición: la lista sincronizó su fuente de datos.");

        // Reposo: superficie con tinta secundaria (nada de Window del sistema).
        // Muestreo en (80, 3): dentro del relleno, fuera del contorno de foco
        // (inset 1) y fuera del glifo del texto (centrado verticalmente).
        Color reposo = RenderFondoFila(escenario, lista, index: 0, selected: false, focused: false);
        AssertColor(paleta.Surface, reposo, "fondo de fila en reposo");

        // Resaltada: mismo registro de selección del grid.
        Color resaltada = RenderFondoFila(escenario, lista, index: 0, selected: true, focused: false);
        AssertColor(paleta.SelBg, resaltada, "fondo de fila resaltada");

        // Foco de teclado: contorno de marca dentro de la fila resaltada.
        Color bordeFoco = RenderFondoFila(escenario, lista, index: 0, selected: true, focused: true, muestrearBorde: true);
        AssertColor(paleta.BrandLt, bordeFoco, "contorno de foco");
        Color fondoConFoco = RenderFondoFila(escenario, lista, index: 0, selected: true, focused: true, muestrearBorde: false);
        AssertColor(paleta.SelBg, fondoConFoco, "fondo de fila con foco");
    }

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Estados_ElResolutorDeColoresEsPuroPorPreset(string presetId)
    {
        SoproTemaPreset preset = Preset(presetId);
        var paletaPrevia = SoproTheme.CurrentPalette.Preset;
        try
        {
            // El resolutor lee la paleta activa del proceso: se activa el
            // preset bajo prueba y se restaura al terminar.
            SoproTheme.InitializePalette(preset);
            SoproTemaPaleta paleta = SoproTheme.GetPalette(preset);

            (Color fondoReposo, Color textoReposo) = FormPresupuesto.ResolverColoresItemAutocomplete(seleccionado: false);
            AssertColor(paleta.Surface, fondoReposo, "fondo en reposo");
            AssertColor(paleta.Ink2, textoReposo, "texto en reposo");

            (Color fondoResaltado, Color textoResaltado) = FormPresupuesto.ResolverColoresItemAutocomplete(seleccionado: true);
            AssertColor(paleta.SelBg, fondoResaltado, "fondo resaltado");
            AssertColor(paleta.OnSelection, textoResaltado, "texto resaltado");
        }
        finally
        {
            SoproTheme.InitializePalette(paletaPrevia);
        }
    }

    // ═════════════════════════ Comportamiento ══════════════════════════

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Comportamiento_ElTextoPintadoPorElItemNoCambia(string presetId)
    {
        using var escenario = new PresupuestoTemaEscenario(Preset(presetId), configurarTitulo: false);
        escenario.AplicarTema();
        ListBox lista = Autocomplete(escenario);

        var actual = new CatalogSearchResultDto
        {
            Clave = "APU-001", Descripcion = "Concreto 210", NombreProyecto = "Proy", EsActual = true,
        };
        var favorito = new CatalogSearchResultDto
        {
            Clave = "APU-002", Descripcion = "Muro de ladrillo", NombreProyecto = "Otro", EsFavorito = true,
        };
        var reciente = new CatalogSearchResultDto
        {
            Clave = "", Descripcion = "Vaciado", NombreProyecto = "Otro", EsReciente = true,
        };
        var simple = new CatalogSearchResultDto
        {
            Clave = "APU-003", Descripcion = "Pintura", NombreProyecto = "Otro",
        };

        lista.CreateControl();
        lista.DisplayMember = nameof(CatalogSearchResultDto.Descripcion);
        lista.DataSource = new List<CatalogSearchResultDto> { actual, favorito, reciente, simple };

        // Ruta real de datos: DisplayMember = Descripción y FormattingEnabled
        // en su valor por omisión (false). El texto que el owner-draw pinta vía
        // GetItemText es EXACTAMENTE el que pintaba la lista nativa antes del
        // tema (el evento Format no entra en el pintado, tampoco antes).
        Assert.IsFalse(lista.FormattingEnabled, "El tema no debe activar FormattingEnabled.");
        Assert.AreEqual("Concreto 210", lista.GetItemText(actual));
        Assert.AreEqual("Muro de ladrillo", lista.GetItemText(favorito));
        Assert.AreEqual("Vaciado", lista.GetItemText(reciente));
        Assert.AreEqual("Pintura", lista.GetItemText(simple));

        // La composición histórica del evento Format se protege invocándolo
        // directamente: la tematización no la alteró.
        Assert.AreEqual("APU-001 — Concreto 210  [Actual · Actual]", TextoFormateado(escenario.Form, actual));
        Assert.AreEqual("APU-002 — Muro de ladrillo  [Otro · Favorito]", TextoFormateado(escenario.Form, favorito));
        Assert.AreEqual("Vaciado  [Otro · Reciente]", TextoFormateado(escenario.Form, reciente));
        Assert.AreEqual("APU-003 — Pintura  [Otro]", TextoFormateado(escenario.Form, simple));
    }

    [DataTestMethod]
    [DataRow("claro-azul")]
    [DataRow("grafito")]
    [DataRow("claro-verde")]
    public void Comportamiento_LaSeleccionMuestraElPreviewComoAntesDelTema(string presetId)
    {
        using var escenario = new PresupuestoTemaEscenario(Preset(presetId), configurarTitulo: false);
        escenario.AplicarTema();
        ListBox lista = Autocomplete(escenario);
        Panel preview = Preview(escenario);

        lista.CreateControl();
        lista.DataSource = new List<CatalogSearchResultDto>
        {
            new()
            {
                EsActual = true,
                // Ruta real del proyecto: es la que entrega el servicio de
                // búsqueda y la que el cache de preview usa como clave.
                RutaProyecto = escenario.DbPath,
                ElementoId = int.MaxValue - 1,
                Clave = "APU-001",
                Descripcion = "Concreto 210",
                Unidad = "m3",
                PrecioOCosto = 1234.5m,
                TipoMatriz = TipoMatriz.APU,
            },
        };
        Assert.AreEqual(1, lista.Items.Count, "Precondición: la lista sincronizó su fuente de datos.");

        // El binding puede fijar la posición inicial en el primer item; se
        // fuerza el estado sin selección para partir del mismo punto que la
        // lógica real (<c>ClearSelected</c> en MostrarAutocompleteApuParaTexto).
        lista.ClearSelected();
        Assert.AreEqual(-1, lista.SelectedIndex, "Precondición: sin selección.");
        Assert.IsFalse(VisibleLocal(preview), "Sin selección no hay preview.");

        lista.SelectedIndex = 0;

        // Nota: Control.Visible (getter) devuelve la visibilidad EFECTIVA
        // (control AND padres); el escenario nunca abre la ventana, así que el
        // estado local se lee vía VisibleCore, que es lo que la lógica real
        // del formulario consume para mostrar/ocultar el preview.
        Assert.IsTrue(VisibleLocal(preview), "La selección debe mostrar el preview igual que antes del tema.");
        Assert.AreEqual("Concreto 210", Titulo(escenario).Text);
        StringAssert.Contains(Proyecto(escenario).Text, "Proyecto:");
        StringAssert.Contains(Meta(escenario).Text, "Clave: APU-001");
        StringAssert.Contains(Costo(escenario).Text, "Costo directo:");
        AssertColor(SoproTheme.GetPalette(Preset(presetId)).Surface, preview.BackColor,
            "el preview visible usa la superficie del preset");

        lista.ClearSelected();
        Assert.IsFalse(VisibleLocal(preview), "Sin selección el preview se oculta igual que antes del tema.");
    }

    // ═════════════════════════ Infraestructura ═════════════════════════

    private static void AssertTokens(PresupuestoTemaEscenario e, SoproTemaPaleta paleta)
    {
        ListBox lista = Autocomplete(e);
        AssertColor(paleta.Surface, lista.BackColor, "fondo de la lista");
        AssertColor(paleta.Ink2, lista.ForeColor, "texto de la lista");
        Assert.AreEqual(DrawMode.OwnerDrawFixed, lista.DrawMode, "modo de dibujo de la lista");
        Assert.AreEqual(SoproDialogTheme.CalcularAltoItemLista(lista), lista.ItemHeight, "alto de item");

        Panel preview = Preview(e);
        AssertColor(paleta.Surface, preview.BackColor, "fondo de la tarjeta de preview");
        Assert.AreEqual(BorderStyle.None, preview.BorderStyle, "el tema no cambia el borde del sistema");

        AssertColor(paleta.Ink, Titulo(e).ForeColor, "título del preview");
        AssertColor(paleta.Muted, Proyecto(e).ForeColor, "proyecto del preview");
        AssertColor(paleta.Ink2, Meta(e).ForeColor, "meta del preview");
        AssertColor(paleta.BrandMd, Costo(e).ForeColor, "costo del preview");
        AssertColor(paleta.Muted, RotuloComponentes(e).ForeColor, "rótulo de componentes");

        TextBox consola = ConsolaComponentes(e);
        AssertColor(paleta.Surface, consola.BackColor, "consola de componentes: fondo");
        AssertColor(paleta.Ink2, consola.ForeColor, "consola de componentes: texto");
    }

    private static void AssertSuscripcionesUnicas(ListBox lista, Panel preview)
    {
        Assert.HasCount(1, Invocadores(lista, ClaveEvento(typeof(ListBox), "s_drawItemEvent")),
            "DrawItem de la lista no debe acumular suscripciones al reaplicar el tema.");
        Assert.HasCount(1, Invocadores(lista, ClaveEvento(typeof(Control), "s_dpiChangedAfterParentEvent")),
            "DpiChangedAfterParent de la lista no debe acumular suscripciones.");
        Assert.HasCount(1, Invocadores(preview, ClaveEvento(typeof(Control), "s_paintEvent")),
            "Paint del preview no debe acumular suscripciones.");
    }

    private static Color RenderFondoFila(
        PresupuestoTemaEscenario escenario,
        ListBox lista,
        int index,
        bool selected,
        bool focused,
        bool muestrearBorde = false)
    {
        MethodInfo metodo = typeof(FormPresupuesto).GetMethod(
            "ListaApuAutocomplete_DrawItem",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertInconclusiveException(
                "El lane todavía no expone el pintado owner-draw del autocompletado.");

        const int ancho = 160;
        const int alto = 24;
        using var bitmap = new Bitmap(ancho, alto);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var estado = DrawItemState.Default;
            if (selected) estado |= DrawItemState.Selected;
            if (focused) estado |= DrawItemState.Focus;

            var argumentos = new DrawItemEventArgs(
                graphics, lista.Font, new Rectangle(0, 0, ancho, alto), index, estado);

            metodo.Invoke(escenario.Form, new object?[] { lista, argumentos });
        }

        // El relleno cubre todo el rectángulo y el texto se dibuja centrado
        // con elipsis antes del borde: (80, 3) cae en el relleno; (1, 12) cae
        // en el trazo del contorno de foco cuando corresponde.
        return bitmap.GetPixel(muestrearBorde ? 1 : 80, 3);
    }

    private static object ClaveEvento(Type tipo, string campo)
        => tipo.GetField(campo, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new AssertInconclusiveException($"No se encontró la clave de evento '{campo}'.");

    /// <summary>
    /// Invoca el handler <c>LstApuAutocomplete_Format</c> del formulario y
    /// devuelve el valor compuesto: protege la lógica histórica de formato
    /// (clave — descripción [proyecto · etiqueta]) sin depender del motor de
    /// binding de la lista.
    /// </summary>
    private static string TextoFormateado(FormPresupuesto form, CatalogSearchResultDto item)
    {
        MethodInfo formato = typeof(FormPresupuesto).GetMethod(
            "LstApuAutocomplete_Format", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertInconclusiveException("El lane todavía no expone el formato de items.");

        var argumentos = new ListControlConvertEventArgs(item, typeof(string), item);
        formato.Invoke(form, new object?[] { null, argumentos });
        return argumentos.Value as string ?? string.Empty;
    }

    private static IReadOnlyList<Delegate> Invocadores(Control control, object clave)
    {
        var eventos = (System.ComponentModel.EventHandlerList?)typeof(Control)
            .GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(control);
        Delegate? handler = eventos?[clave];
        return handler?.GetInvocationList() ?? Array.Empty<Delegate>();
    }

    private static ListBox Autocomplete(PresupuestoTemaEscenario e)
        => (ListBox)e.BuscarRequerido("lstApuAutocomplete");

    /// <summary>
    /// Estado local de visibilidad del control: el getter público
    /// <c>Visible</c> devuelve la visibilidad efectiva (control AND padres) y
    /// el escenario nunca abre la ventana, así que se lee el bit interno
    /// <c>State.Visible</c> (estable en WinForms) vía <c>GetState</c>.
    /// </summary>
    private const int EstadoControlVisible = 0x0002;

    private static bool VisibleLocal(Control control)
    {
        MethodInfo getState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new AssertInconclusiveException("No se pudo leer el estado local de visibilidad.");
        return (bool)getState.Invoke(control, new object[] { EstadoControlVisible })!;
    }

    private static Panel Preview(PresupuestoTemaEscenario e)
        => (Panel)e.BuscarRequerido("pnlApuPreview");

    private static Label Titulo(PresupuestoTemaEscenario e)
        => (Label)e.BuscarRequerido("lblApuPreviewTitulo");

    private static Label Proyecto(PresupuestoTemaEscenario e)
        => (Label)e.BuscarRequerido("lblApuPreviewProyecto");

    private static Label Meta(PresupuestoTemaEscenario e)
        => (Label)e.BuscarRequerido("lblApuPreviewMeta");

    private static Label Costo(PresupuestoTemaEscenario e)
        => (Label)e.BuscarRequerido("lblApuPreviewCosto");

    private static Label RotuloComponentes(PresupuestoTemaEscenario e)
        => (Label)e.BuscarRequerido("lblApuPreviewComponentes");

    private static TextBox ConsolaComponentes(PresupuestoTemaEscenario e)
        => (TextBox)e.BuscarRequerido("txtApuPreviewComponentes");

    private static SoproTemaPreset Preset(string presetId)
    {
        Assert.IsTrue(SoproTheme.TryParsePreset(presetId, out SoproTemaPreset preset),
            $"Preset desconocido: '{presetId}'.");
        return preset;
    }

    private static void AssertColor(Color esperado, Color real, string contexto)
        => Assert.AreEqual(esperado.ToArgb(), real.ToArgb(),
            $"{contexto}: se esperaba {esperado} y se obtuvo {real}.");

    private static void AssertContrast(Color primero, Color segundo, double minimo, string contexto)
    {
        double ratio = RatioContraste(primero, segundo);
        Assert.IsTrue(
            ratio >= minimo,
            $"{contexto}: contraste {ratio:F2}:1 por debajo del mínimo {minimo:F1}:1 ({primero} vs {segundo}).");
    }

    private static double RatioContraste(Color a, Color b)
    {
        double la = LuminanciaRelativa(a);
        double lb = LuminanciaRelativa(b);
        double claro = Math.Max(la, lb);
        double oscuro = Math.Min(la, lb);
        return (claro + 0.05) / (oscuro + 0.05);
    }

    private static double LuminanciaRelativa(Color color)
    {
        static double Canal(double componente)
            => componente <= 0.04045
                ? componente / 12.92
                : Math.Pow((componente + 0.055) / 1.055, 2.4);

        return 0.2126 * Canal(color.R / 255.0)
             + 0.7152 * Canal(color.G / 255.0)
             + 0.0722 * Canal(color.B / 255.0);
    }
}
