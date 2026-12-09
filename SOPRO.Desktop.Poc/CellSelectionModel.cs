namespace Sopro.DesktopPoc;

/// <summary>
/// Logical cell selection independent of realized DataGrid visuals. Row and
/// column identities must be stable for the lifetime of the current view.
/// </summary>
internal sealed class CellSelectionModel
{
    private readonly HashSet<CellAddress> _selected = [];
    private CellAddress? _anchor;

    internal IReadOnlyCollection<CellAddress> Selected => _selected;
    internal CellAddress? Anchor => _anchor;

    internal void Select(CellAddress cell)
    {
        _selected.Clear();
        _selected.Add(cell);
        _anchor = cell;
    }

    internal void Extend(CellAddress cell, IReadOnlyList<string> rowOrder, IReadOnlyList<string> columnOrder)
    {
        if (_anchor is not { } anchor)
        {
            Select(cell);
            return;
        }

        var anchorRow = rowOrder.IndexOf(anchor.RowId);
        var targetRow = rowOrder.IndexOf(cell.RowId);
        var anchorColumn = columnOrder.IndexOf(anchor.ColumnId);
        var targetColumn = columnOrder.IndexOf(cell.ColumnId);
        if (anchorRow < 0 || targetRow < 0 || anchorColumn < 0 || targetColumn < 0)
        {
            Select(cell);
            return;
        }

        _selected.Clear();
        for (var row = Math.Min(anchorRow, targetRow); row <= Math.Max(anchorRow, targetRow); row++)
        for (var column = Math.Min(anchorColumn, targetColumn); column <= Math.Max(anchorColumn, targetColumn); column++)
            _selected.Add(new(rowOrder[row], columnOrder[column]));
    }

    internal void Toggle(CellAddress cell)
    {
        if (!_selected.Add(cell))
            _selected.Remove(cell);
        _anchor = cell;
    }

    internal bool IsSelected(CellAddress cell) => _selected.Contains(cell);

    internal bool IsRectangular(IReadOnlyList<string> rowOrder, IReadOnlyList<string> columnOrder)
    {
        if (_selected.Count == 0)
            return true;
        var selectedRowIndexes = _selected.Select(cell => rowOrder.IndexOf(cell.RowId)).ToArray();
        var selectedColumnIndexes = _selected.Select(cell => columnOrder.IndexOf(cell.ColumnId)).ToArray();
        if (selectedRowIndexes.Any(index => index < 0) || selectedColumnIndexes.Any(index => index < 0))
            return false;
        var height = selectedRowIndexes.Max() - selectedRowIndexes.Min() + 1;
        var width = selectedColumnIndexes.Max() - selectedColumnIndexes.Min() + 1;
        return _selected.Count == height * width;
    }

    internal void Reconcile(IReadOnlyCollection<string> rowIds, IReadOnlyCollection<string> columnIds)
    {
        var rows = rowIds.ToHashSet(StringComparer.Ordinal);
        var columns = columnIds.ToHashSet(StringComparer.Ordinal);
        _selected.RemoveWhere(cell => !rows.Contains(cell.RowId) || !columns.Contains(cell.ColumnId));
        if (_anchor is { } anchor && (!rows.Contains(anchor.RowId) || !columns.Contains(anchor.ColumnId)))
            _anchor = _selected.FirstOrDefault() is var first && _selected.Count > 0 ? first : null;
    }

    internal string ToTsv(
        IReadOnlyList<string> rowOrder,
        IReadOnlyList<string> columnOrder,
        Func<string, string, string?> value)
    {
        if (_selected.Count == 0)
            return string.Empty;

        var selectedRows = rowOrder
            .Select((id, index) => (id, index))
            .Where(item => _selected.Any(cell => cell.RowId == item.id))
            .ToArray();
        var selectedColumns = columnOrder
            .Select((id, index) => (id, index))
            .Where(item => _selected.Any(cell => cell.ColumnId == item.id))
            .ToArray();
        if (selectedRows.Length == 0 || selectedColumns.Length == 0)
            return string.Empty;

        return string.Join("\n", selectedRows.Select(row => string.Join("\t",
            selectedColumns.Select(column =>
                _selected.Contains(new(row.id, column.id))
                    ? Escape(value(row.id, column.id) ?? string.Empty)
                    : string.Empty))));
    }

    private static string Escape(string value)
        => value.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
}

internal readonly record struct CellAddress(string RowId, string ColumnId);

internal static class SelectionListExtensions
{
    internal static int IndexOf(this IReadOnlyList<string> values, string value)
    {
        for (var i = 0; i < values.Count; i++)
            if (StringComparer.Ordinal.Equals(values[i], value))
                return i;
        return -1;
    }
}
