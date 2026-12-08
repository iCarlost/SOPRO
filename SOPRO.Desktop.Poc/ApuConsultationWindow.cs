using Avalonia;
using Avalonia.Controls;

namespace Sopro.DesktopPoc;

internal sealed class ApuConsultationWindow : Window
{
    private readonly IReadOnlyList<PocApuDetail> _matrices;
    private readonly ListBox _list = new();
    private readonly TextBlock _summary = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly ListBox _components = new();

    internal ApuConsultationWindow(IReadOnlyList<PocApuDetail> matrices)
    {
        _matrices = matrices;
        Title = "Consulta de matrices APU";
        Width = 900;
        Height = 620;
        MinWidth = 680;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _list.ItemsSource = matrices.Select(matrix => $"{matrix.Clave} — {matrix.Descripcion}").ToList();
        _list.SelectionChanged += (_, _) => ShowSelected();
        var note = new TextBlock
        {
            Text = "Consulta de solo lectura. El costo directo y los importes son los valores guardados.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        var detailPanel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                _summary,
                new TextBlock { Text = "Componentes", FontWeight = Avalonia.Media.FontWeight.Bold },
                _components
            }
        };
        Grid.SetColumn(detailPanel, 1);
        Grid.SetRow(detailPanel, 1);
        var grid = new Grid
        {
            Margin = new Thickness(16),
            RowDefinitions = new RowDefinitions("Auto,*"),
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 16,
            RowSpacing = 10,
            Children = { note, _list, detailPanel }
        };
        Grid.SetColumnSpan(note, 2);
        Grid.SetRow(_list, 1);
        Content = grid;
    }

    private void ShowSelected()
    {
        var index = _list.SelectedIndex;
        if (index < 0 || index >= _matrices.Count)
        {
            _summary.Text = string.Empty;
            _components.ItemsSource = Array.Empty<string>();
            return;
        }

        var matrix = _matrices[index];
        _summary.Text = $"{matrix.Clave} — {matrix.Descripcion}\n"
            + $"Unidad: {matrix.Unidad}   Costo directo guardado: {matrix.CostoDirecto.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)}";
        _components.ItemsSource = matrix.Componentes.Select(component =>
            $"{component.Tipo} · {component.Clave} — {component.Descripcion}\n"
            + $"Unidad: {component.Unidad}   Cantidad: {component.Cantidad.ToString(System.Globalization.CultureInfo.CurrentCulture)}"
            + $"   Importe guardado: {component.Importe.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)}").ToList();
    }
}
