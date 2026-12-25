// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes ORC data.</summary>
public static partial class OrcFile
{
    /// <summary>Maximum number of physical fields below the implicit root.</summary>
    internal const int MaximumExportFields = 1024;

    /// <summary>Captures an ordered group of fields and assigns depth-first type identifiers.</summary>
    /// <param name="columns">Field declarations.</param>
    /// <param name="budget">File column count and stripe limits.</param>
    /// <param name="depth">Depth below the root.</param>
    /// <param name="named">Whether names identify structure fields.</param>
    /// <returns>Encoders isolated from changes to the input schema.</returns>
    /// <exception cref="ArgumentException">The shape or field count is invalid.</exception>
    private static OrcWriterColumn[] ExportSchema(IReadOnlyList<OrcColumn> columns, OrcWriteBudget budget, int depth = 1, bool named = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns.Count, MaximumExportFields);
        if (depth > MaximumFieldDepth)
        {
            throw new ArgumentException("ORC schema exceeds its depth or field limit.", nameof(columns));
        }

        var names = named ? new HashSet<string>(StringComparer.Ordinal) : null;
        var result = new OrcWriterColumn[columns.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var field = columns[i];
            ValidateExportField(field, names);
            var id = budget.ReserveColumn();
            var children = field.Children.Count == 0 ? [] : ExportSchema(field.Children, budget, depth + 1, field.Kind == OrcColumnKind.Struct);
            result[i] = new(field, budget, id, children);
        }

        return result;
    }

    /// <summary>Checks common field constraints before allocating streams.</summary>
    /// <param name="field">Requested column.</param>
    /// <param name="names">Names of siblings for structures.</param>
    /// <exception cref="ArgumentException">A declaration is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The physical kind is unknown.</exception>
    private static void ValidateExportField(OrcColumn field, HashSet<string>? names)
    {
        const int maximumNameBytes = 4096;
        const int maximumPrecision = 38;
        ArgumentNullException.ThrowIfNull(field);
        ArgumentException.ThrowIfNullOrWhiteSpace(field.Name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(OrcWriteBudget.Utf8.GetByteCount(field.Name), maximumNameBytes);
        if (field.Name.Contains('\0') || names?.Add(field.Name) == false)
        {
            throw new ArgumentException("Invalid or duplicate ORC field name.", nameof(field));
        }

        if (!Enum.IsDefined(field.Kind))
        {
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        if (field.Kind == OrcColumnKind.Decimal)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(field.Precision);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(field.Precision, maximumPrecision);
            ArgumentOutOfRangeException.ThrowIfNegative(field.Scale);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(field.Scale, field.Precision);
        }

        ArgumentNullException.ThrowIfNull(field.Children);
        if (!ValidChildCount(field.Kind, field.Children.Count))
        {
            throw new ArgumentException("Invalid number of ORC child types.", nameof(field));
        }
    }

    /// <summary>Checks the number of children representable by the ORC kind.</summary>
    /// <param name="kind">Physical kind.</param>
    /// <param name="count">Child count.</param>
    /// <returns>Whether the count is valid.</returns>
    private static bool ValidChildCount(OrcColumnKind kind, int count)
    {
        const int pair = 2;
        const int tagCount = 256;
        return kind switch
        {
            OrcColumnKind.List => count == 1,
            OrcColumnKind.Map => count == pair,
            OrcColumnKind.Struct => count > 0,
            OrcColumnKind.Union => count is > 0 and <= tagCount,
            _ => count == 0,
        };
    }
}
