using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Sopro.DesktopPoc;

/// <summary>
/// Small DataGrid adapter. Selection state is logical; realized cells are only
/// queried for hit testing and restyled on demand, never retained.
/// </summary>
internal sealed class CellSelectionBehavior
{
    private readonly DataGrid _grid;
    private readonly CellSelectionModel _model = new();
    private readonly Func<object, string> _rowId;
    private readonly Func<object, string, string?> _value;
    private bool _pointerDown;

    internal CellSelectionBehavior(
        DataGrid grid,
        Func<object, string> rowId,
        Func<object, string, string?> value)
    {
        _grid = grid;
        _rowId = rowId;
        _value = value;
        grid.CurrentCellChanged += OnCurrentCellChanged;
        grid.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        grid.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged, RoutingStrategies.Bubble);
    }

    internal string CopyTsv()
    {
        var rows = GridRows().Select(_rowId).ToArray();
        var columns = _grid.Columns
            .OrderBy(column => column.DisplayIndex)
            .Select(column => column.Header?.ToString() ?? string.Empty)
            .ToArray();
        return _model.ToTsv(rows, columns, (rowId, columnId) =>
        {
            var row = GridRows().FirstOrDefault(item => _rowId(item) == rowId);
            return row is null ? null : _value(row, columnId);
        });
    }

    internal void Reconcile()
    {
        var rows = GridRows().Select(_rowId).ToArray();
        var columns = _grid.Columns.Select(column => column.Header?.ToString() ?? string.Empty).ToArray();
        _model.Reconcile(rows, columns);
        RefreshRealizedCells();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_grid).Properties.IsLeftButtonPressed)
            return;
        var cell = HitCell(e.GetPosition(_grid));
        if (!TryAddress(cell, out var address))
            return;

        var modifiers = e.KeyModifiers;
        if (modifiers.HasFlag(KeyModifiers.Control))
            _model.Toggle(address);
        else if (modifiers.HasFlag(KeyModifiers.Shift))
            _model.Extend(address, CurrentRows(), CurrentColumns());
        else
            _model.Select(address);

        _pointerDown = true;
        RefreshRealizedCells();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_pointerDown || !e.GetCurrentPoint(_grid).Properties.IsLeftButtonPressed)
            return;
        if (TryAddress(HitCell(e.GetPosition(_grid)), out var address))
        {
            _model.Extend(address, CurrentRows(), CurrentColumns());
            RefreshRealizedCells();
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pointerDown = false;
    }

    private void OnCurrentCellChanged(object? sender, EventArgs e)
    {
        if (_pointerDown || _grid.SelectedItem is not { } row || _grid.CurrentColumn?.Header is not { } header)
            return;
        _model.Select(new(_rowId(row), header.ToString() ?? string.Empty));
        RefreshRealizedCells();
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
        => RefreshRealizedCells();

    private DataGridCell? HitCell(Avalonia.Point position)
    {
        var hit = _grid.InputHitTest(position) as Control;
        return hit?.GetVisualAncestors().OfType<DataGridCell>().FirstOrDefault()
            ?? hit as DataGridCell;
    }

    private bool TryAddress(DataGridCell? cell, out CellAddress address)
    {
        if (cell?.DataContext is { } row && TryGetColumnHeader(cell, out var header))
        {
            address = new(_rowId(row), header);
            return true;
        }

        address = default;
        return false;
    }

    private IEnumerable<object> GridRows() => _grid.ItemsSource?.Cast<object>() ?? [];
    private string[] CurrentRows() => GridRows().Select(_rowId).ToArray();
    private string[] CurrentColumns() => _grid.Columns
        .OrderBy(column => column.DisplayIndex)
        .Select(column => column.Header?.ToString() ?? string.Empty)
        .ToArray();

    private bool TryGetColumnHeader(DataGridCell cell, out string header)
    {
        var point = OffsetToGrid(cell)
            + new Avalonia.Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2);
        foreach (var columnHeader in _grid.GetVisualDescendants().OfType<DataGridColumnHeader>())
        {
            var headerOrigin = OffsetToGrid(columnHeader);
            if (point.X >= headerOrigin.X
                && point.X <= headerOrigin.X + columnHeader.Bounds.Width)
            {
                header = columnHeader.Content?.ToString() ?? string.Empty;
                return header.Length > 0;
            }
        }

        header = string.Empty;
        return false;
    }

    private Avalonia.Point OffsetToGrid(Visual visual)
    {
        var offset = new Avalonia.Point();
        Visual? current = visual;
        while (current is not null && current != _grid)
        {
            offset += current.Bounds.Position;
            current = current.GetVisualParent();
        }
        return current == _grid ? offset : new Avalonia.Point(double.NaN, double.NaN);
    }

    private void RefreshRealizedCells()
    {
        foreach (var cell in _grid.GetVisualDescendants().OfType<DataGridCell>())
        {
            if (TryAddress(cell, out var address))
            {
                cell.Classes.Set("poc-cell-selected", _model.IsSelected(address));
                cell.Classes.Set("poc-cell-anchor", _model.Anchor == address);
            }
            else
            {
                cell.Classes.Set("poc-cell-selected", false);
                cell.Classes.Set("poc-cell-anchor", false);
            }
        }
    }
}
