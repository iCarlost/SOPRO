using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Sopro.DesktopPoc;

/// <summary>
/// Small DataGrid adapter. Selection state is logical; realized cells are only
/// queried for hit testing and restyled on demand, never retained.
/// </summary>
internal sealed class CellSelectionBehavior
{
    internal const string RowSelectorColumnIdentity = "__poc_row_selector";
    private readonly DataGrid _grid;
    private readonly CellSelectionModel _model = new();
    private readonly Func<object, string> _rowId;
    private readonly Func<object, string, string?> _value;
    private readonly Func<DataGridColumn, string> _columnId;
    private readonly DispatcherTimer _autoScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _pointerDown;
    private bool _toggleClick;
    private IPointer? _dragPointer;
    private Avalonia.Point _lastPointerPosition;

    internal CellSelectionBehavior(
        DataGrid grid,
        Func<object, string> rowId,
        Func<object, string, string?> value,
        Func<DataGridColumn, string>? columnId = null)
    {
        _grid = grid;
        _rowId = rowId;
        _value = value;
        _columnId = columnId ?? (column => column.SortMemberPath ?? column.Header?.ToString() ?? string.Empty);
        grid.CurrentCellChanged += OnCurrentCellChanged;
        grid.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Bubble);
        grid.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged, RoutingStrategies.Bubble);
        _autoScrollTimer.Tick += OnAutoScrollTick;
    }

    internal string CopyTsv()
    {
        var rows = GridRows().Select(_rowId).ToArray();
        var columns = _grid.Columns
            .Where(IsCellColumn)
            .OrderBy(column => column.DisplayIndex)
            .Select(_columnId)
            .ToArray();
        return _model.ToTsv(rows, columns, (rowId, columnId) =>
        {
            var row = GridRows().FirstOrDefault(item => _rowId(item) == rowId);
            return row is null ? null : _value(row, columnId);
        });
    }

    internal bool IsRowSelectorCell(DataGridCell cell)
        => TryGetColumnHeader(cell, out var header)
            && string.Equals(header, RowSelectorColumnIdentity, StringComparison.Ordinal);

    internal bool IsSelectionRectangular()
        => _model.IsRectangular(CurrentRows(), CurrentColumns());

    internal void Reconcile()
    {
        var rows = GridRows().Select(_rowId).ToArray();
        var columns = CurrentColumns();
        _model.Reconcile(rows, columns);
        RefreshRealizedCells();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_grid.GetVisualDescendants().OfType<ComboBox>().Any(combo => combo.IsDropDownOpen))
            return;
        if (!e.GetCurrentPoint(_grid).Properties.IsLeftButtonPressed)
            return;
        if (IsInteractiveEditorHit(e.GetPosition(_grid)))
            return;
        var cell = HitCell(e.GetPosition(_grid));
        if (!TryAddress(cell, out var address))
            return;

        var modifiers = e.KeyModifiers;
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            _model.Toggle(address);
            _pointerDown = true;
            _toggleClick = true;
            _dragPointer = e.Pointer;
            e.Pointer.Capture(_grid);
            RefreshRealizedCells();
            return;
        }
        else if (modifiers.HasFlag(KeyModifiers.Shift))
            _model.Extend(address, CurrentRows(), CurrentColumns());
        else
            _model.Select(address);

        _pointerDown = true;
        _dragPointer = e.Pointer;
        _lastPointerPosition = e.GetPosition(_grid);
        e.Pointer.Capture(_grid);
        UpdateAutoScroll();
        RefreshRealizedCells();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_pointerDown)
            return;
        if (_toggleClick)
            return;
        if (!e.GetCurrentPoint(_grid).Properties.IsLeftButtonPressed)
        {
            EndDrag(releaseCapture: true);
            return;
        }
        _lastPointerPosition = e.GetPosition(_grid);
        UpdateAutoScroll();
        if (TryAddress(HitCell(ClampToViewport(_lastPointerPosition)), out var address))
        {
            _model.Extend(address, CurrentRows(), CurrentColumns());
            RefreshRealizedCells();
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragPointer != e.Pointer)
            return;
        EndDrag(releaseCapture: true);
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_dragPointer == e.Pointer)
            EndDrag(releaseCapture: false);
    }

    private void EndDrag(bool releaseCapture)
    {
        var pointer = _dragPointer;
        _dragPointer = null;
        _pointerDown = false;
        _toggleClick = false;
        _autoScrollTimer.Stop();
        if (releaseCapture && pointer?.Captured == _grid)
            pointer.Capture(null);
    }

    private void UpdateAutoScroll()
    {
        var viewport = _grid.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(viewer => viewer.Bounds.Width > 0 && viewer.Bounds.Height > 0);
        if (viewport is null)
        {
            _autoScrollTimer.Stop();
            return;
        }

        var viewportTop = OffsetToGrid(viewport).Y;
        if (_lastPointerPosition.Y >= viewportTop
            && _lastPointerPosition.Y <= viewportTop + viewport.Bounds.Height)
        {
            _autoScrollTimer.Stop();
            return;
        }

        _autoScrollTimer.Start();
    }

    private void OnAutoScrollTick(object? sender, EventArgs e)
    {
        if (!_pointerDown || _dragPointer?.Captured != _grid)
        {
            EndDrag(releaseCapture: false);
            return;
        }

        var scrollViewer = _grid.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(viewer => viewer.Bounds.Width > 0 && viewer.Bounds.Height > 0);
        if (scrollViewer is null)
        {
            _autoScrollTimer.Stop();
            return;
        }

        var viewportOrigin = OffsetToGrid(scrollViewer);
        var top = viewportOrigin.Y;
        var bottom = top + scrollViewer.Bounds.Height;
        var direction = _lastPointerPosition.Y < top ? -1
            : _lastPointerPosition.Y > bottom ? 1 : 0;
        if (direction == 0)
        {
            _autoScrollTimer.Stop();
            return;
        }

        var offset = scrollViewer.Offset;
        var nextY = Math.Clamp(offset.Y + direction * 24, 0, Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height));
        if (Math.Abs(nextY - offset.Y) < 0.01)
        {
            _autoScrollTimer.Stop();
            return;
        }

        scrollViewer.Offset = new(offset.X, nextY);
        var point = new Avalonia.Point(
            Math.Clamp(_lastPointerPosition.X, 0, Math.Max(0, _grid.Bounds.Width - 1)),
            direction < 0 ? top + 1 : bottom - 1);
        if (TryAddress(HitCell(point), out var address))
        {
            _model.Extend(address, CurrentRows(), CurrentColumns());
            RefreshRealizedCells();
        }
    }

    private Avalonia.Point ClampToViewport(Avalonia.Point point)
        => new(Math.Clamp(point.X, 0, Math.Max(0, _grid.Bounds.Width - 1)),
            Math.Clamp(point.Y, 0, Math.Max(0, _grid.Bounds.Height - 1)));

    private void OnCurrentCellChanged(object? sender, EventArgs e)
    {
        if (_pointerDown
            || _grid.GetVisualDescendants().OfType<TextBox>().Any(editor => editor.IsFocused)
            || _grid.GetVisualDescendants().OfType<ComboBox>()
                .Any(editor => editor.IsFocused || editor.IsDropDownOpen)
            || _grid.SelectedItem is not { } row
            || _grid.CurrentColumn is not { } column)
            return;
        if (string.Equals(column.SortMemberPath, RowSelectorColumnIdentity, StringComparison.Ordinal))
            return;
        _model.Select(new(_rowId(row), _columnId(column)));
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

    private bool IsInteractiveEditorHit(Avalonia.Point position)
    {
        var hit = _grid.InputHitTest(position) as Control;
        return hit is not null
            && hit.GetVisualAncestors().Prepend(hit).Any(control =>
                control is ComboBox or ComboBoxItem or TextBox or Button or CheckBox
                    or Avalonia.Controls.Primitives.ToggleButton);
    }

    private bool TryAddress(DataGridCell? cell, out CellAddress address)
    {
        if (cell?.DataContext is { } row && TryGetColumnHeader(cell, out var header))
        {
            if (string.Equals(header, RowSelectorColumnIdentity, StringComparison.Ordinal))
            {
                address = default;
                return false;
            }
            address = new(_rowId(row), header);
            return true;
        }

        address = default;
        return false;
    }

    private IEnumerable<object> GridRows() => _grid.ItemsSource?.Cast<object>() ?? [];
    private string[] CurrentRows() => GridRows().Select(_rowId).ToArray();
    private string[] CurrentColumns() => _grid.Columns
        .Where(IsCellColumn)
        .OrderBy(column => column.DisplayIndex)
        .Select(_columnId)
        .ToArray();

    private static bool IsCellColumn(DataGridColumn column)
        => column.IsVisible
            && !string.Equals(column.SortMemberPath, RowSelectorColumnIdentity, StringComparison.Ordinal);

    private bool TryGetColumnHeader(DataGridCell cell, out string columnId)
    {
        var point = OffsetToGrid(cell)
            + new Avalonia.Point(cell.Bounds.Width / 2, cell.Bounds.Height / 2);
        foreach (var columnHeader in _grid.GetVisualDescendants().OfType<DataGridColumnHeader>())
        {
            var headerOrigin = OffsetToGrid(columnHeader);
            if (point.X >= headerOrigin.X
                && point.X <= headerOrigin.X + columnHeader.Bounds.Width)
            {
                if (columnHeader.Content is PocGridHeader stableHeader)
                {
                    columnId = stableHeader.ColumnIdentity;
                    return columnId.Length > 0;
                }
                columnId = string.Empty;
                return false;
            }
        }

        columnId = string.Empty;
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
