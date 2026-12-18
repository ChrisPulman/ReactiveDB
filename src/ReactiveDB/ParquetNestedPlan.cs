// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validated physical leaf planning independent of logical annotations and page decoding.</summary>
/// <param name="Leaves">Leaves in physical preorder.</param>
[System.Diagnostics.DebuggerDisplay("Leaves = {Leaves.Count}")]
internal sealed record ParquetNestedPlan(IReadOnlyList<ParquetNestedLeaf> Leaves)
{
    /// <summary>Validates schema rows and computes physical level bounds.</summary>
    /// <param name="schema">Preorder rows including the root.</param>
    /// <param name="cancellationToken">Cancels planning.</param>
    /// <returns>An immutable leaf plan.</returns>
    /// <exception cref="FormatException">The schema tree, path, repetition or depth is invalid.</exception>
    internal static ParquetNestedPlan Create(IReadOnlyList<ParquetSchemaRow> schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        if (schema.Count == 0)
        {
            throw new FormatException("Schema must contain a root group.");
        }

        var leaves = new List<ParquetNestedLeaf>();
        var index = 0;
        _ = Visit(schema, ref index, new([], 0, 0, [], -1), leaves, cancellationToken);
        if (index != schema.Count)
        {
            throw new FormatException($"Schema row {index} lies outside the root tree.");
        }

        return new(leaves.AsReadOnly());
    }

    /// <summary>Visits one bounded subtree while retaining component identity.</summary>
    /// <param name="schema">Preorder input.</param>
    /// <param name="index">Current input position.</param>
    /// <param name="parent">Parent level and path state.</param>
    /// <param name="leaves">Physical output.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The visited name.</returns>
    /// <exception cref="FormatException">The schema is malformed.</exception>
    private static string Visit(
        IReadOnlyList<ParquetSchemaRow> schema,
        ref int index,
        LevelState parent,
        List<ParquetNestedLeaf> leaves,
        CancellationToken cancellationToken)
    {
        const int repeated = 2;
        cancellationToken.ThrowIfCancellationRequested();
        var schemaIndex = index++;
        var row = GetRow(schema, schemaIndex);
        var root = schemaIndex == 0;
        string[] path = root ? [] : [.. parent.Path, row.Name];
        ValidatePath(row, path, schemaIndex);
        ValidateChildren(row, schema.Count - index, schemaIndex);
        ValidateRepetition(row, root, schemaIndex);
        var definition = parent.Definition + (!root && row.Repetition != 0 ? 1 : 0);
        var repetition = parent.Repetition;
        var thresholds = parent.Thresholds;
        if (row.Repetition == repeated)
        {
            repetition++;
            thresholds = [.. thresholds, definition];
        }

        if (row.PhysicalType.HasValue)
        {
            leaves.Add(new(leaves.Count, schemaIndex, parent.TopLevel, Array.AsReadOnly(path), definition, repetition, Array.AsReadOnly(thresholds)));
        }

        var siblings = new HashSet<string>(StringComparer.Ordinal);
        for (var child = 0; child < row.ChildCount; child++)
        {
            var state = new LevelState(path, definition, repetition, thresholds, root ? child : parent.TopLevel);
            var name = Visit(schema, ref index, state, leaves, cancellationToken);
            if (!siblings.Add(name))
            {
                throw new FormatException($"Schema row {schemaIndex} contains duplicate sibling '{name}'.");
            }
        }

        return row.Name;
    }

    /// <summary>Reads a valid named row.</summary>
    /// <param name="schema">Input rows.</param>
    /// <param name="index">Requested index.</param>
    /// <returns>The row.</returns>
    /// <exception cref="FormatException">A row is missing or invalid.</exception>
    private static ParquetSchemaRow GetRow(IReadOnlyList<ParquetSchemaRow> schema, int index)
    {
        if (index >= schema.Count)
        {
            throw new FormatException($"Schema ends at row {index} before all declared children are present.");
        }

        var row = schema[index];
        if (row is null || row.Path is null || string.IsNullOrEmpty(row.Name))
        {
            throw new FormatException($"Schema row {index} requires a name and path.");
        }

        return row;
    }

    /// <summary>Validates component paths and bounded depth.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="path">Expected path.</param>
    /// <param name="index">Input index.</param>
    /// <exception cref="FormatException">The path or depth is invalid.</exception>
    private static void ValidatePath(ParquetSchemaRow row, string[] path, int index)
    {
        const int maximumDepth = 64;
        if (path.Length > maximumDepth || row.Depth != path.Length || !row.Path.SequenceEqual(path, StringComparer.Ordinal))
        {
            throw new FormatException($"Schema row {index} has an inconsistent path or depth (maximum {maximumDepth}).");
        }
    }

    /// <summary>Validates group and leaf child declarations.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="remaining">Remaining rows.</param>
    /// <param name="index">Input index.</param>
    /// <exception cref="FormatException">The declaration is invalid.</exception>
    private static void ValidateChildren(ParquetSchemaRow row, int remaining, int index)
    {
        if (row.ChildCount < 0 || row.ChildCount > remaining || (row.PhysicalType.HasValue && row.ChildCount != 0))
        {
            throw new FormatException($"Schema row {index} has invalid group or leaf children.");
        }

        if (!row.PhysicalType.HasValue && row.ChildCount == 0 && index != 0)
        {
            throw new FormatException($"Schema row {index} requires children for a structural group.");
        }
    }

    /// <summary>Validates the root and field repetition identifiers.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="root">Whether this is the root.</param>
    /// <param name="index">Input index.</param>
    /// <exception cref="FormatException">The identifier is invalid.</exception>
    private static void ValidateRepetition(ParquetSchemaRow row, bool root, int index)
    {
        const int repeated = 2;
        if (root ? row.PhysicalType.HasValue || row.Repetition is not (null or 0) : row.Repetition is not (0 or 1 or repeated))
        {
            throw new FormatException($"Schema row {index} has invalid repetition; fields require 0, 1 or 2 and the root must be required.");
        }
    }

    /// <summary>Traversal state shared by siblings.</summary>
    /// <param name="Path">Parent path.</param>
    /// <param name="Definition">Definition level.</param>
    /// <param name="Repetition">Repetition level.</param>
    /// <param name="Thresholds">Repeated definition thresholds.</param>
    /// <param name="TopLevel">Root field ordinal.</param>
    [System.Diagnostics.DebuggerDisplay("D = {Definition}; R = {Repetition}")]
    private sealed record LevelState(string[] Path, int Definition, int Repetition, int[] Thresholds, int TopLevel);
}
