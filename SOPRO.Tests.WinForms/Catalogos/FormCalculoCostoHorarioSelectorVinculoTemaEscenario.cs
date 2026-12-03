using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SOPRO.WinForms.Forms;
using SOPRO.WinForms.Helpers;

namespace SOPRO.Tests.WinForms.Catalogos;

/// <summary>
/// Escenario del tema del selector de vínculos de costo horario (issue #255):
/// reproduce EXACTAMENTE la composición inline de <c>SeleccionarVinculo&lt;T&gt;</c>
/// (formulario 520×390 centrado en el padre, lista con DisplayMember "Text",
/// banda vacía superior, pie FlowLayoutPanel derecho-a-izquierda de 42 px y los
/// botones Cancelar/Vincular de 90 px con sus DialogResult) usando controles
/// WinForms REALES, sin <c>Show</c>/<c>ShowDialog</c> ni clics.
///
/// El escenario NO aplica el tema en el constructor: expone
/// <see cref="AplicarTema"/> para que el test invoque DIRECTAMENTE la costura
/// interna <c>FormCalculoCostoHorario.AplicarTemaSelectorVinculo</c> sobre el
/// mismo árbol de controles. La paleta es GLOBAL al proceso y se restaura en
/// <see cref="Dispose"/> y en el constructor fallido.
///
/// La lista conserva <see cref="ListBox.DrawMode"/> en <c>Normal</c>: el
/// resaltado nativo de selección lo sigue dibujando Windows y este escenario
/// no afirma que esos píxeles queden tematizados.
/// </summary>
internal sealed class FormCalculoCostoHorarioSelectorVinculoTemaEscenario : IDisposable
{
    public const string TituloDialogo = "Vincular prueba";
    public const string TextoCancelar = "Cancelar";
    public const string TextoVincular = "Vincular";
    public const string TextoVacio = "No hay elementos disponibles en este alcance.";

    public static readonly IReadOnlyList<string> TextosPoblados = new[]
    {
        "DIE-01 — Diésel del proyecto ($31.7500)",
        "ACE-01 — Aceite del proyecto ($92.5000)",
        "OP-01 — Operador del proyecto ($512.34; FSR 1.9234)",
    };

    private readonly SoproTemaPreset _presetPrevio;
    private readonly List<OpcionPrueba> _filas = new();

    public FormCalculoCostoHorarioSelectorVinculoTemaEscenario(
        SoproTemaPreset preset,
        bool conElementos)
    {
        ConElementos = conElementos;
        _presetPrevio = SoproTheme.CurrentPalette.Preset;
        SoproTheme.InitializePalette(preset);

        try
        {
            Dialog = new Form
            {
                Text = TituloDialogo,
                Width = 520,
                Height = 390,
                StartPosition = FormStartPosition.CenterParent,
            };

            Lista = new ListBox { Dock = DockStyle.Fill, DisplayMember = "Text" };
            if (conElementos)
            {
                foreach (string texto in TextosPoblados)
                {
                    var fila = new OpcionPrueba(texto);
                    _filas.Add(fila);
                    Lista.Items.Add(fila);
                }
            }

            Lista.DisplayMember = nameof(OpcionPrueba.Text);

            Pie = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                FlowDirection = FlowDirection.RightToLeft,
            };

            Cancelar = new Button
            {
                Text = TextoCancelar,
                Width = 90,
                DialogResult = DialogResult.Cancel,
            };

            Vincular = new Button
            {
                Text = TextoVincular,
                Width = 90,
                DialogResult = DialogResult.OK,
                Enabled = _filas.Count > 0,
            };

            Vacio = new Label
            {
                Text = _filas.Count == 0 ? TextoVacio : string.Empty,
                Dock = DockStyle.Top,
                Height = 28,
                TextAlign = ContentAlignment.MiddleLeft,
            };

            Pie.Controls.Add(Cancelar);
            Pie.Controls.Add(Vincular);
            Dialog.Controls.Add(Lista);
            Dialog.Controls.Add(Vacio);
            Dialog.Controls.Add(Pie);
            Dialog.CancelButton = Cancelar;
            Dialog.AcceptButton = Vincular;

            if (conElementos)
                Lista.SelectedIndex = 1;

            Dialog.CreateControl();
            Dialog.PerformLayout();
            System.Windows.Forms.Application.DoEvents();
        }
        catch
        {
            try
            {
                Dialog?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            SoproTheme.InitializePalette(_presetPrevio);
            throw;
        }
    }

    public Form Dialog { get; } = null!;

    public ListBox Lista { get; } = null!;

    public Label Vacio { get; } = null!;

    public FlowLayoutPanel Pie { get; } = null!;

    public Button Cancelar { get; } = null!;

    public Button Vincular { get; } = null!;

    public bool ConElementos { get; }

    public IReadOnlyList<object> Filas => _filas;

    /// <summary>Invoca directamente la costura real del producto.</summary>
    public void AplicarTema()
        => FormCalculoCostoHorario.AplicarTemaSelectorVinculo(
            Dialog,
            Lista,
            Vacio,
            Pie,
            Cancelar,
            Vincular);

    /// <summary>Reaplica el tema dos veces para validar idempotencia.</summary>
    public void AplicarTemaDosVeces()
    {
        AplicarTema();
        AplicarTema();
    }

    /// <summary>
    /// Instantánea de TODO lo que el tema no debe alterar: texto, geometría,
    /// fuente, Visible/Enabled, items, DisplayMember, selección, DialogResult y
    /// referencias AcceptButton/CancelButton/parenting.
    /// </summary>
    public string CapturarEstructura()
    {
        var lineas = new List<string>
        {
            $"form|text={Texto(Dialog.Text)}" +
            $"|width={Dialog.Width}|height={Dialog.Height}" +
            $"|start={Dialog.StartPosition}|borde={Dialog.FormBorderStyle}" +
            $"|dialog={Dialog.DialogResult}" +
            $"|accept_vincular={ReferenceEquals(Dialog.AcceptButton, Vincular)}" +
            $"|cancel_cancelar={ReferenceEquals(Dialog.CancelButton, Cancelar)}",

            $"lista|dock={Lista.Dock}|display={Lista.DisplayMember}" +
            $"|items={Lista.Items.Count}" +
            $"|textos={string.Join(";", Lista.Items.Cast<object>().Select(item => Texto(Lista.GetItemText(item))))}" +
            $"|selectedindex={Lista.SelectedIndex}" +
            $"|selectedtext={Texto(Lista.SelectedItem is null ? string.Empty : Lista.GetItemText(Lista.SelectedItem))}" +
            $"|bounds={BoundsTexto(Lista.Bounds)}|font={FirmaFuente(Lista.Font)}" +
            $"|visible={Lista.Visible}|enabled={Lista.Enabled}|drawmode={Lista.DrawMode}" +
            $"|parent_dialog={ReferenceEquals(Lista.Parent, Dialog)}",

            $"vacio|text={Texto(Vacio.Text)}|dock={Vacio.Dock}|height={Vacio.Height}" +
            $"|align={Vacio.TextAlign}|autosize={Vacio.AutoSize}" +
            $"|bounds={BoundsTexto(Vacio.Bounds)}|font={FirmaFuente(Vacio.Font)}" +
            $"|visible={Vacio.Visible}|enabled={Vacio.Enabled}" +
            $"|parent_dialog={ReferenceEquals(Vacio.Parent, Dialog)}",

            $"pie|dock={Pie.Dock}|height={Pie.Height}|flow={Pie.FlowDirection}" +
            $"|controles={Pie.Controls.Count}" +
            $"|orden={string.Join(",", Pie.Controls.Cast<Control>().Select(control => control.Text))}" +
            $"|bounds={BoundsTexto(Pie.Bounds)}|font={FirmaFuente(Pie.Font)}" +
            $"|visible={Pie.Visible}|enabled={Pie.Enabled}" +
            $"|parent_dialog={ReferenceEquals(Pie.Parent, Dialog)}",

            Boton("cancelar", Cancelar),
            Boton("vincular", Vincular),
        };

        return string.Join("\n", lineas);
    }

    /// <summary>Instantánea de sólo los tokens/estilos que el tema SÍ cambia.</summary>
    public string CapturarTema()
    {
        var lineas = new List<string>
        {
            $"dialog|back={Argb(Dialog.BackColor)}",
            $"lista|back={Argb(Lista.BackColor)}|fore={Argb(Lista.ForeColor)}",
            $"vacio|back={Argb(Vacio.BackColor)}|fore={Argb(Vacio.ForeColor)}",
            $"pie|back={Argb(Pie.BackColor)}",
            TemaBoton("cancelar", Cancelar),
            TemaBoton("vincular", Vincular),
        };

        return string.Join("\n", lineas);
    }

    public static List<string> CapturarVentanas()
        => System.Windows.Forms.Application.OpenForms
            .Cast<Form>()
            .Select(form =>
                $"{form.GetType().FullName}|{Texto(form.Text)}|{form.Visible}|{form.IsDisposed}")
            .OrderBy(linea => linea, StringComparer.Ordinal)
            .ToList();

    // ═════════════════════════ Infraestructura de aserción ═════════════════════════

    public static void AssertarContraste(Color frente, Color fondo, double minimo, string contexto)
    {
        double contraste = Contraste(frente, fondo);
        Assert.IsTrue(
            contraste >= minimo,
            $"{contexto}: {contraste:F2}:1 (mínimo {minimo:F1}:1)");
    }

    public static double Contraste(Color frente, Color fondo)
    {
        double la = Luminancia(frente);
        double lb = Luminancia(fondo);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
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

    public static string Texto(string? texto)
        => (texto ?? string.Empty)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    public void Dispose()
    {
        try
        {
            if (Dialog is { IsDisposed: false })
                Dialog.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
        finally
        {
            SoproTheme.InitializePalette(_presetPrevio);
        }
    }

    private string Boton(string nombre, Button boton)
        => $"{nombre}|text={Texto(boton.Text)}|width={boton.Width}|height={boton.Height}" +
           $"|enabled={boton.Enabled}|dialog={boton.DialogResult}" +
           $"|bounds={BoundsTexto(boton.Bounds)}|font={FirmaFuente(boton.Font)}" +
           $"|visible={boton.Visible}|tabstop={boton.TabStop}" +
           $"|parent_pie={ReferenceEquals(boton.Parent, Pie)}";

    private static string TemaBoton(string nombre, Button boton)
        => $"{nombre}|back={Argb(boton.BackColor)}|fore={Argb(boton.ForeColor)}" +
           $"|flat={boton.FlatStyle}|visual={boton.UseVisualStyleBackColor}" +
           $"|border={boton.FlatAppearance.BorderSize}" +
           $"|bordercolor={Argb(boton.FlatAppearance.BorderColor)}" +
           $"|hover={Argb(boton.FlatAppearance.MouseOverBackColor)}" +
           $"|down={Argb(boton.FlatAppearance.MouseDownBackColor)}";

    private static double Luminancia(Color color)
    {
        static double Canal(int valor)
        {
            double s = valor / 255d;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Canal(color.R) + 0.7152 * Canal(color.G) + 0.0722 * Canal(color.B);
    }

    internal sealed record OpcionPrueba(string Text);
}
