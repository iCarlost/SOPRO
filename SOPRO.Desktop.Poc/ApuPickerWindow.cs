using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Sopro.DesktopPoc;

internal sealed class ApuPickerWindow : Window
{
    private readonly IReadOnlyList<PocApuOption> _options;
    private readonly TextBox _filter = new() { Watermark = "Filtrar por clave o descripción…" };
    private readonly ListBox _list = new();
    private List<PocApuOption> _visible = [];

    public ApuPickerWindow(IReadOnlyList<PocApuOption> options)
    {
        _options = options;
        Title = "Elegir matriz APU";
        Width = 620;
        Height = 520;
        MinWidth = 460;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var accept = new Button { Content = "Asignar APU", IsEnabled = false };
        var cancel = new Button { Content = "Cancelar" };
        accept.Click += (_, _) =>
        {
            if (_list.SelectedIndex >= 0 && _list.SelectedIndex < _visible.Count)
                Close(_visible[_list.SelectedIndex]);
        };
        cancel.Click += (_, _) => Close(null);
        _list.SelectionChanged += (_, _) => accept.IsEnabled = _list.SelectedIndex >= 0;
        _filter.TextChanged += (_, _) => RefreshOptions();

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancel, accept }
        };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = "Selecciona una APU disponible para el concepto seleccionado. No se crean matrices ni se reemplazan otros conceptos.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                _filter,
                _list,
                buttons
            }
        };
        RefreshOptions();
    }

    private void RefreshOptions()
    {
        var query = _filter.Text?.Trim() ?? string.Empty;
        _visible = _options
            .Where(option => query.Length == 0
                || option.Clave.Contains(query, StringComparison.OrdinalIgnoreCase)
                || option.Descripcion.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        _list.ItemsSource = _visible.Select(option =>
            $"{option.Clave} — {option.Descripcion} ({option.Unidad})").ToList();
        _list.SelectedIndex = -1;
    }
}
