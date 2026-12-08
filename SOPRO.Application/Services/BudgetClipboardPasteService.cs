using SOPRO.Application.Models.Presupuesto;
using System.Globalization;

namespace SOPRO.Application.Services
{
    public static class BudgetClipboardPasteService
    {
        private static readonly string[] AllowedColumns = { "Clave", "Descripcion", "Unidad", "Cantidad" };

        public static BudgetClipboardPastePlan BuildPlan(string? startColumnInternalName, string? clipboardText)
        {
            var plan = new BudgetClipboardPastePlan();

            if (string.IsNullOrWhiteSpace(startColumnInternalName))
            {
                plan.ErrorMessage = "Seleccione una celda válida para pegar.";
                return plan;
            }

            int startIndex = Array.FindIndex(AllowedColumns, c => string.Equals(c, startColumnInternalName, StringComparison.OrdinalIgnoreCase));
            if (startIndex < 0)
            {
                plan.ErrorMessage = "Solo se permite pegar en Clave, Descripción, Unidad o Cantidad.";
                return plan;
            }

            var text = clipboardText ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                plan.ErrorMessage = "El portapapeles no contiene texto para pegar.";
                return plan;
            }

            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int rowOffset = 0; rowOffset < lines.Length; rowOffset++)
            {
                var line = lines[rowOffset];
                if (rowOffset == lines.Length - 1 && string.IsNullOrWhiteSpace(line))
                    continue;

                var cells = line.Split('	');
                var row = new BudgetClipboardPasteRow { RowOffset = rowOffset };

                for (int i = 0; i < cells.Length && (startIndex + i) < AllowedColumns.Length; i++)
                {
                    row.ValuesByColumn[AllowedColumns[startIndex + i]] = cells[i] ?? string.Empty;
                }

                if (row.ValuesByColumn.Count > 0)
                    plan.Rows.Add(row);
            }

            if (plan.Rows.Count == 0)
            {
                plan.ErrorMessage = "No se detectaron celdas válidas para pegar.";
                return plan;
            }

            plan.IsValid = true;
            return plan;
        }

        /// <summary>
        /// Strict, opt-in parser for atomic multi-column paste. The supplied columns
        /// are the user-visible destination order; every input row must be rectangular
        /// and fit wholly within the remaining destination range.
        /// </summary>
        public static BudgetClipboardPastePlan BuildStrictPlan(
            string? startColumnInternalName,
            string? clipboardText,
            IReadOnlyList<string> allowedColumnOrder)
        {
            ArgumentNullException.ThrowIfNull(allowedColumnOrder);
            var plan = new BudgetClipboardPastePlan();
            var columns = allowedColumnOrder.ToList();
            if (columns.Count == 0 || columns.Any(string.IsNullOrWhiteSpace)
                || columns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Count)
            {
                plan.ErrorMessage = "El rango de columnas permitido no es válido.";
                return plan;
            }

            int startIndex = columns.FindIndex(c =>
                string.Equals(c, startColumnInternalName, StringComparison.OrdinalIgnoreCase));
            if (startIndex < 0)
            {
                plan.ErrorMessage = "La columna inicial no pertenece al rango permitido.";
                return plan;
            }

            if (string.IsNullOrWhiteSpace(clipboardText))
            {
                plan.ErrorMessage = "El portapapeles no contiene texto para pegar.";
                return plan;
            }

            string[] lines = clipboardText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 1 && lines[^1].Length == 0)
                lines = lines[..^1]; // Un único salto final es terminador, no una fila.
            if (lines.Length == 0 || lines.Any(line => line.Length == 0))
            {
                plan.ErrorMessage = "El bloque contiene una fila vacía; elimínela o incluya valores en esa fila.";
                return plan;
            }

            int? width = null;
            for (int rowIndex = 0; rowIndex < lines.Length; rowIndex++)
            {
                string[] cells = lines[rowIndex].Split('\t');
                if (width.HasValue && cells.Length != width.Value)
                {
                    plan.Rows.Clear();
                    plan.ErrorMessage = "El bloque debe ser rectangular: todas las filas deben tener el mismo número de columnas.";
                    return plan;
                }
                width = cells.Length;
                if (cells.Length > columns.Count - startIndex)
                {
                    plan.Rows.Clear();
                    plan.ErrorMessage = "El bloque excede el rango de columnas permitido; no se truncó ninguna celda.";
                    return plan;
                }

                var row = new BudgetClipboardPasteRow { RowOffset = rowIndex };
                for (int i = 0; i < cells.Length; i++)
                    row.ValuesByColumn[columns[startIndex + i]] = cells[i];
                plan.Rows.Add(row);
            }

            plan.IsValid = true;
            return plan;
        }

        /// <summary>
        /// Strict operation builder: unlike the legacy builder, any disallowed or
        /// invalid participating cell rejects the complete batch.
        /// </summary>
        public static BudgetClipboardPasteOperationPlan BuildStrictOperations(
            BudgetClipboardPastePlan plan,
            int startRowIndex,
            IReadOnlyDictionary<int, BudgetClipboardPasteTarget?> targets,
            IReadOnlyList<string> allowedColumnOrder,
            CultureInfo quantityCulture)
        {
            ArgumentNullException.ThrowIfNull(plan);
            ArgumentNullException.ThrowIfNull(targets);
            ArgumentNullException.ThrowIfNull(allowedColumnOrder);
            ArgumentNullException.ThrowIfNull(quantityCulture);
            var failed = new BudgetClipboardPasteOperationPlan();
            if (!plan.IsValid)
            {
                failed.ErrorMessage = plan.ErrorMessage;
                return failed;
            }
            if (startRowIndex < 0)
            {
                failed.ErrorMessage = "Seleccione una celda válida para pegar.";
                return failed;
            }

            var rows = plan.Rows.OrderBy(r => r.RowOffset).ToList();
            var operations = new List<BudgetClipboardPasteOperation>(rows.Count);
            foreach (var row in rows)
            {
                int rowIndex = startRowIndex + row.RowOffset;
                if (!targets.TryGetValue(rowIndex, out var target)
                    || target?.Concept is not { Id: > 0 } || string.IsNullOrWhiteSpace(target.Tipo))
                {
                    failed.ErrorMessage = $"La fila {rowIndex + 1} no es un destino guardado compatible. No se modificó nada.";
                    return failed;
                }

                var operation = new BudgetClipboardPasteOperation
                {
                    RowIndex = rowIndex, Tipo = target.Tipo, Target = target
                };
                bool hasKey = !string.IsNullOrWhiteSpace(target.CurrentKey);
                bool rowWillHaveKeyAfterPaste = hasKey || row.ValuesByColumn.ContainsKey("Clave");
                foreach (string column in allowedColumnOrder)
                {
                    if (!row.ValuesByColumn.TryGetValue(column, out string? raw))
                        continue;
                    if (!CanPasteIntoColumn(target.Tipo, column, hasKey, rowWillHaveKeyAfterPaste))
                    {
                        failed.ErrorMessage = $"El valor de la columna {column} en la fila {rowIndex + 1} no es válido para el destino. No se modificó nada.";
                        return failed;
                    }
                    if (column.Equals("Cantidad", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!TryParseStrictQuantity(raw, quantityCulture, out decimal quantity) || quantity <= 0m)
                        {
                            failed.ErrorMessage = $"La cantidad de la fila {rowIndex + 1} debe ser un número positivo inequívoco para {quantityCulture.Name}. No se modificó nada.";
                            return failed;
                        }
                        operation.Cantidad = quantity;
                    }
                    else if (column.Equals("Clave", StringComparison.OrdinalIgnoreCase))
                    {
                        operation.Clave = raw;
                        hasKey = !string.IsNullOrWhiteSpace(raw);
                        rowWillHaveKeyAfterPaste = hasKey;
                    }
                    else if (column.Equals("Descripcion", StringComparison.OrdinalIgnoreCase))
                        operation.Descripcion = raw;
                    else if (column.Equals("Unidad", StringComparison.OrdinalIgnoreCase))
                        operation.Unidad = raw;
                    else
                    {
                        failed.ErrorMessage = $"La columna {column} no admite pegado.";
                        return failed;
                    }
                }
                operations.Add(operation);
            }
            failed.IsValid = true;
            failed.Operations = operations;
            return failed;
        }

        private static bool TryParseStrictQuantity(string? raw, CultureInfo culture, out decimal quantity)
        {
            quantity = 0m;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            NumberFormatInfo format = culture.NumberFormat;
            string value = raw.Trim();
            string sign = string.Empty;
            if (value.StartsWith(format.NegativeSign, StringComparison.Ordinal))
            {
                sign = format.NegativeSign;
                value = value[format.NegativeSign.Length..];
            }
            else if (value.StartsWith(format.PositiveSign, StringComparison.Ordinal))
            {
                sign = format.PositiveSign;
                value = value[format.PositiveSign.Length..];
            }

            string[] decimalParts = value.Split(new[] { format.NumberDecimalSeparator }, StringSplitOptions.None);
            if (decimalParts.Length > 2)
                return false;

            string integerPart = decimalParts[0];
            string fractionalPart = decimalParts.Length == 2 ? decimalParts[1] : string.Empty;
            if (fractionalPart.Length > 0 && !fractionalPart.All(char.IsDigit))
                return false;

            string groupSeparator = format.NumberGroupSeparator;
            if (!string.IsNullOrEmpty(groupSeparator)
                && integerPart.Contains(groupSeparator, StringComparison.Ordinal))
            {
                if (!HasValidGrouping(integerPart, groupSeparator, format.NumberGroupSizes))
                    return false;
                integerPart = integerPart.Replace(groupSeparator, string.Empty, StringComparison.Ordinal);
            }

            if (integerPart.Length > 0 && !integerPart.All(char.IsDigit))
                return false;
            if (integerPart.Length == 0 && fractionalPart.Length == 0)
                return false;

            string normalized = sign + integerPart
                + (decimalParts.Length == 2 ? format.NumberDecimalSeparator + fractionalPart : string.Empty);
            return decimal.TryParse(
                normalized,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                format,
                out quantity);
        }

        private static bool HasValidGrouping(string integerPart, string groupSeparator, int[] groupSizes)
        {
            if (groupSizes.Length == 0 || groupSizes[0] <= 0)
                return false;

            string[] groups = integerPart.Split(new[] { groupSeparator }, StringSplitOptions.None);
            if (groups.Length < 2 || groups.Any(group => group.Length == 0 || !group.All(char.IsDigit)))
                return false;

            int sizeIndex = 0;
            for (int index = groups.Length - 1; index > 0; index--)
            {
                int expectedSize = groupSizes[Math.Min(sizeIndex, groupSizes.Length - 1)];
                if (expectedSize <= 0 || groups[index].Length != expectedSize)
                    return false;

                if (sizeIndex < groupSizes.Length - 1)
                {
                    int nextSize = groupSizes[sizeIndex + 1];
                    if (nextSize == 0)
                        return index == 1 && groups[0].Length > 0;
                    sizeIndex++;
                }
            }

            int leftmostSize = groupSizes[Math.Min(sizeIndex, groupSizes.Length - 1)];
            return leftmostSize > 0 && groups[0].Length <= leftmostSize;
        }

        public static bool CanPasteIntoColumn(string? tipo, string? columnInternalName, bool hasKey, bool rowWillHaveKeyAfterPaste)
        {
            if (string.IsNullOrWhiteSpace(columnInternalName)) return false;
            if (!AllowedColumns.Any(c => string.Equals(c, columnInternalName, StringComparison.OrdinalIgnoreCase))) return false;
            if (string.IsNullOrWhiteSpace(tipo)) return false;

            if (IsAggregatorType(tipo))
            {
                return string.Equals(columnInternalName, "Clave", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(columnInternalName, "Descripcion", StringComparison.OrdinalIgnoreCase);
            }

            if (!string.Equals(tipo, "Concepto", StringComparison.OrdinalIgnoreCase))
                return false;

            if (string.Equals(columnInternalName, "Clave", StringComparison.OrdinalIgnoreCase))
                return true;

            return hasKey || rowWillHaveKeyAfterPaste;
        }

        public static bool TryNormalizeValue(string? columnInternalName, string? rawValue, out string normalizedValue)
        {
            normalizedValue = string.Empty;
            var value = rawValue ?? string.Empty;

            if (string.Equals(columnInternalName, "Cantidad", StringComparison.OrdinalIgnoreCase))
            {
                if (!TryParseDecimal(value, out var quantity) || quantity <= 0m)
                    return false;

                normalizedValue = quantity.ToString(CultureInfo.CurrentCulture);
                return true;
            }

            if (string.Equals(columnInternalName, "Clave", StringComparison.OrdinalIgnoreCase)
                || string.Equals(columnInternalName, "Unidad", StringComparison.OrdinalIgnoreCase))
            {
                normalizedValue = value.Trim();
                return true;
            }

            normalizedValue = value.TrimEnd();
            return true;
        }

        public static IReadOnlyList<string> GetColumnOrder() => AllowedColumns;

        /// <summary>
        /// Simula el pegado sobre las filas de destino SIN tocar la vista: valida que
        /// cada fila del bloque apunte a una fila persistida con Tipo, recorre las
        /// columnas en el orden aceptado (Clave → Descripción → Unidad → Cantidad),
        /// aplica las mismas restricciones por tipo y normaliza los valores. Las celdas
        /// inválidas se omiten como en la ruta heredada; una fila sin ningún valor
        /// aceptado no se representa como operación (evita comandos vacíos que solo
        /// sellarían FechaModificacion). Si alguna fila de destino no es representable,
        /// el lote completo se rechaza con un mensaje accionable antes de cualquier
        /// diálogo o escritura.
        /// </summary>
        public static BudgetClipboardPasteOperationPlan BuildOperations(
            BudgetClipboardPastePlan plan,
            int startRowIndex,
            IReadOnlyDictionary<int, BudgetClipboardPasteTarget?> targets)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (targets == null) throw new ArgumentNullException(nameof(targets));

            var resultado = new BudgetClipboardPasteOperationPlan();

            if (!plan.IsValid)
            {
                resultado.ErrorMessage = plan.ErrorMessage;
                return resultado;
            }

            if (startRowIndex < 0)
            {
                resultado.ErrorMessage = "Seleccione una celda válida para pegar.";
                return resultado;
            }

            var filas = plan.Rows.OrderBy(r => r.RowOffset).ToList();
            var destinosInvalidos = new List<string>();

            foreach (var pasteRow in filas)
            {
                int rowIndex = startRowIndex + pasteRow.RowOffset;
                targets.TryGetValue(rowIndex, out var target);

                if (target?.Concept is not { Id: > 0 } || string.IsNullOrWhiteSpace(target.Tipo))
                {
                    destinosInvalidos.Add(
                        $"fila {rowIndex + 1} del presupuesto (posición {pasteRow.RowOffset + 1} del bloque)");
                }
            }

            if (destinosInvalidos.Count > 0)
            {
                resultado.ErrorMessage =
                    "El pegado solo se permite sobre filas ya guardadas con Tipo asignado. " +
                    "No se modificó nada. Revise " + string.Join(", ", destinosInvalidos) +
                    "; guarde el presupuesto o quite esas filas del bloque antes de pegar.";
                return resultado;
            }

            var operaciones = new List<BudgetClipboardPasteOperation>(filas.Count);

            foreach (var pasteRow in filas)
            {
                int rowIndex = startRowIndex + pasteRow.RowOffset;
                var target = targets[rowIndex]!;
                var operacion = new BudgetClipboardPasteOperation
                {
                    RowIndex = rowIndex,
                    Tipo = target.Tipo,
                    Target = target
                };

                bool hasKey = !string.IsNullOrWhiteSpace(target.CurrentKey);
                bool rowWillHaveKeyAfterPaste = hasKey || pasteRow.ValuesByColumn.ContainsKey("Clave");

                foreach (var columnName in AllowedColumns)
                {
                    if (!pasteRow.ValuesByColumn.TryGetValue(columnName, out var rawValue))
                        continue;

                    if (!CanPasteIntoColumn(target.Tipo, columnName, hasKey, rowWillHaveKeyAfterPaste))
                    {
                        resultado.SkippedCells++;
                        continue;
                    }

                    if (!TryNormalizeValue(columnName, rawValue, out var normalizedValue))
                    {
                        resultado.SkippedCells++;
                        continue;
                    }

                    if (string.Equals(columnName, "Cantidad", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!TryParseNormalizedQuantity(normalizedValue, out decimal cantidad))
                        {
                            resultado.SkippedCells++;
                            continue;
                        }

                        operacion.Cantidad = cantidad;
                    }
                    else if (string.Equals(columnName, "Clave", StringComparison.OrdinalIgnoreCase))
                    {
                        operacion.Clave = normalizedValue;
                        hasKey = !string.IsNullOrWhiteSpace(normalizedValue);
                        rowWillHaveKeyAfterPaste = hasKey;
                    }
                    else if (string.Equals(columnName, "Descripcion", StringComparison.OrdinalIgnoreCase))
                    {
                        operacion.Descripcion = normalizedValue;
                    }
                    else
                    {
                        operacion.Unidad = normalizedValue;
                    }
                }

                if (operacion.HasValues)
                    operaciones.Add(operacion);
            }

            resultado.IsValid = true;
            resultado.Operations = operaciones;
            return resultado;
        }

        private static bool TryParseNormalizedQuantity(string normalizedValue, out decimal cantidad)
        {
            return decimal.TryParse(normalizedValue, NumberStyles.Any, CultureInfo.CurrentCulture, out cantidad)
                || decimal.TryParse(normalizedValue, NumberStyles.Any, CultureInfo.InvariantCulture, out cantidad);
        }

        private static bool IsAggregatorType(string tipo)
        {
            return string.Equals(tipo, "Capitulo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipo, "Subcapitulo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipo, "Nivel 1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipo, "Nivel 2", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tipo, "Nivel 3", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseDecimal(string? rawValue, out decimal value)
        {
            var clean = (rawValue ?? string.Empty)
                .Replace("$", string.Empty)
                .Replace(",", string.Empty)
                .Trim();

            return decimal.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                || decimal.TryParse(clean, NumberStyles.Any, CultureInfo.CurrentCulture, out value);
        }
    }
}
