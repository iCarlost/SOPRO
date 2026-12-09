namespace Sopro.DesktopPoc;

internal static class CellSelectionChecks
{
    internal static int Run()
    {
        var rows = new[] { "row-a", "row-b", "row-c" };
        var columns = new[] { "description", "unit", "quantity" };
        var values = new Dictionary<CellAddress, string>
        {
            [new("row-a", "description")] = "A",
            [new("row-a", "unit")] = "M2",
            [new("row-a", "quantity")] = "1",
            [new("row-b", "description")] = "B",
            [new("row-b", "unit")] = "KG",
            [new("row-b", "quantity")] = "2",
            [new("row-c", "description")] = "C",
            [new("row-c", "unit")] = "M3",
            [new("row-c", "quantity")] = "3"
        };
        var model = new CellSelectionModel();
        var failures = new List<string>();
        void Check(string name, bool condition)
        {
            Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {name}");
            if (!condition)
                failures.Add(name);
        }

        model.Select(new("row-a", "description"));
        Check("single cell", model.Selected.Count == 1);
        model.Extend(new("row-b", "unit"), rows, columns);
        Check("Shift rectangle includes four cells", model.Selected.Count == 4);
        Check("Shift rectangle anchor stable", model.Anchor == new CellAddress("row-a", "description"));

        model.Select(new("row-a", "description"));
        model.Toggle(new("row-c", "quantity"));
        Check("Ctrl toggle produces discontinuous cells", model.Selected.Count == 2);
        Check("discontinuous selection is not a paste-safe rectangle",
            !model.IsRectangular(rows, columns));
        var discontinuous = model.ToTsv(rows, columns, (row, column) =>
            values.GetValueOrDefault(new(row, column)));
        Check("discontinuous serialization exposes empty holes for UI rejection",
            discontinuous == "A\t\n\t3");

        model.Select(new("row-c", "quantity"));
        model.Extend(new("row-a", "description"), rows.Reverse().ToArray(), columns.Reverse().ToArray());
        var reversed = model.ToTsv(rows.Reverse().ToArray(), columns.Reverse().ToArray(),
            (row, column) => values.GetValueOrDefault(new(row, column)));
        Check("TSV follows supplied visual row and column order", reversed == "3\tM3\tC\n2\tKG\tB\n1\tM2\tA");

        model.Select(new("row-b", "unit"));
        var selectionBeforeViewChanges = model.Selected.ToHashSet();
        // Editing a value and scrolling change neither logical identity nor selection.
        values[new("row-b", "unit")] = "PZA";
        _ = 500; // The viewport offset is deliberately not part of the selection model.
        Check("selection survives edit and virtual scroll model changes",
            model.Selected.Count == selectionBeforeViewChanges.Count
            && model.Selected.All(selectionBeforeViewChanges.Contains)
            && model.ToTsv(rows, columns, (row, column) => values.GetValueOrDefault(new(row, column))) == "PZA");

        model.Toggle(new("missing-row", "quantity"));
        model.Reconcile(rows, columns);
        Check("removed data identity is reconciled", model.Selected.All(cell => cell.RowId != "missing-row"));
        model.Select(new("row-a", "description"));
        model.Reconcile(rows.Skip(1).ToArray(), columns);
        Check("removed anchor clears selection", model.Selected.Count == 0 && model.Anchor is null);

        Console.WriteLine(failures.Count == 0
            ? "Headless cell-selection model checks passed. Edit/scroll checks exercise stable logical identities only; they do not validate DataGrid gestures, editing or rendering."
            : $"Headless cell-selection model checks failed: {string.Join(", ", failures)}");
        return failures.Count == 0 ? 0 : 1;
    }
}
