namespace Sopro.DesktopPoc;

/// <summary>Selección lógica de filas, aislada de la selección de celdas.</summary>
internal sealed class RowSelectionModel
{
    private readonly HashSet<int> _selectedIds = [];
    private int? _anchorId;

    internal IReadOnlyCollection<int> SelectedIds => _selectedIds;
    internal int? AnchorId => _anchorId;

    internal void Select(int conceptId, IReadOnlyList<int> orderedConceptIds, bool extend, bool toggle)
    {
        if (conceptId <= 0)
            return;

        var index = IndexOf(orderedConceptIds, conceptId);
        if (index < 0)
            return;

        if (toggle)
        {
            if (!_selectedIds.Add(conceptId))
                _selectedIds.Remove(conceptId);
            _anchorId = conceptId;
            return;
        }

        if (extend && _anchorId is int anchorId && IndexOf(orderedConceptIds, anchorId) is int anchorIndex
            && anchorIndex >= 0)
        {
            _selectedIds.Clear();
            var first = Math.Min(anchorIndex, index);
            var last = Math.Max(anchorIndex, index);
            for (var i = first; i <= last; i++)
                _selectedIds.Add(orderedConceptIds[i]);
            return;
        }

        _selectedIds.Clear();
        _selectedIds.Add(conceptId);
        _anchorId = conceptId;
    }

    internal void Reconcile(IReadOnlyList<int> orderedConceptIds)
    {
        var valid = orderedConceptIds.ToHashSet();
        _selectedIds.RemoveWhere(id => !valid.Contains(id));
        if (_anchorId is int anchorId && !valid.Contains(anchorId))
            _anchorId = null;
    }

    internal IReadOnlyList<int> GetSelectedIndexes(IReadOnlyList<int> orderedConceptIds)
        => orderedConceptIds
            .Select((id, index) => (id, index))
            .Where(item => _selectedIds.Contains(item.id))
            .Select(item => item.index)
            .ToArray();

    private static int IndexOf(IReadOnlyList<int> values, int value)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] == value)
                return i;
        }

        return -1;
    }
}
