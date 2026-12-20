// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Reconstructs physical nested rows from complete decoded leaf streams.</summary>
internal static class ParquetNestedRows
{
    /// <summary>Repeated field identifier.</summary>
    private const int Repeated = 2;

    /// <summary>Reconstructs rows while checking sibling presence and repeated element alignment.</summary>
    /// <param name="schema">Complete preorder schema.</param>
    /// <param name="columns">Decoded columns in physical leaf order.</param>
    /// <param name="rowCount">Declared row count.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Immutable rows, structs, and repeated sequences.</returns>
    /// <exception cref="FormatException">Decoded columns disagree with the schema or one another.</exception>
    internal static ImmutableArray<IReadOnlyDictionary<string, object?>> Create(
        IReadOnlyList<ParquetSchemaRow> schema,
        IReadOnlyList<ParquetDecodedLeaf> columns,
        int rowCount,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        var plan = ParquetNestedPlan.Create(schema, cancellationToken);
        if (columns.Count != plan.Leaves.Count)
        {
            throw new FormatException("Decoded leaf count differs from the schema.");
        }

        var boundaries = new int[columns.Count][];
        for (var ordinal = 0; ordinal < columns.Count; ordinal++)
        {
            var column = columns[ordinal];
            if (column is null || column.Values is null)
            {
                throw new FormatException("A decoded column and its values are required.");
            }

            var leaf = plan.Leaves[ordinal];
            boundaries[ordinal] = ParquetRowBoundaries.Create(column.Repetition, column.Definition, leaf.RepeatedAncestorDefinitionLevels, leaf.MaxDefinitionLevel, rowCount, cancellationToken);
            if (column.Values.Length != column.Definition.Length)
            {
                throw new FormatException("Values must align with every level pair.");
            }

            for (var entry = 0; entry < column.Values.Length; entry++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((column.Definition[entry] == leaf.MaxDefinitionLevel) != (column.Values[entry] is not null))
                {
                    throw new FormatException("Value presence differs from its definition level.");
                }
            }
        }

        var index = 0;
        var leafIndex = 0;
        var root = Plan(schema, ref index, ref leafIndex, 0, 0);
        var result = ImmutableArray.CreateBuilder<IReadOnlyDictionary<string, object?>>(rowCount);
        for (var row = 0; row < rowCount; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ranges = new Range[columns.Count];
            for (var ordinal = 0; ordinal < columns.Count; ordinal++)
            {
                ranges[ordinal] = new(boundaries[ordinal][row], boundaries[ordinal][row + 1]);
            }

            result.Add(Struct(root, columns, ranges, cancellationToken));
        }

        return result.MoveToImmutable();
    }

    /// <summary>Builds structural nodes after physical schema validation.</summary>
    /// <param name="schema">Schema rows.</param>
    /// <param name="index">Preorder cursor.</param>
    /// <param name="leaf">Physical leaf cursor.</param>
    /// <param name="definition">Parent definition level.</param>
    /// <param name="repetition">Parent repetition level.</param>
    /// <returns>A structural node.</returns>
    private static Node Plan(IReadOnlyList<ParquetSchemaRow> schema, ref int index, ref int leaf, int definition, int repetition)
    {
        var schemaIndex = index++;
        var row = schema[schemaIndex];
        definition += row.Repetition is 1 or Repeated ? 1 : 0;
        repetition += row.Repetition == Repeated ? 1 : 0;
        var firstLeaf = leaf;
        var children = new List<Node>();
        for (var child = 0; child < row.ChildCount; child++)
        {
            children.Add(Plan(schema, ref index, ref leaf, definition, repetition));
        }

        if (row.PhysicalType.HasValue)
        {
            leaf++;
        }

        return new(row, definition, repetition, firstLeaf, leaf, children, ParquetCollectionShape.Resolve(schema, schemaIndex));
    }

    /// <summary>Reads one node inside a parent occurrence.</summary>
    /// <param name="node">Structural node.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Leaf entry slices.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>A scalar, null, struct, or repeated sequence.</returns>
    private static object? Read(Node node, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var present = Presence(node, columns, ranges);
        if (node.Row.Repetition == Repeated)
        {
            return present ? Sequence(node, columns, ranges, cancellationToken) : ImmutableArray<object?>.Empty;
        }

        return present ? Value(node, columns, ranges, cancellationToken) : null;
    }

    /// <summary>Checks shared ancestor presence in every descendant stream.</summary>
    /// <param name="node">Ancestor node.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Entry slices.</param>
    /// <returns>Whether the node is present.</returns>
    /// <exception cref="FormatException">Sibling ancestor presence differs.</exception>
    private static bool Presence(Node node, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges)
    {
        var present = columns[node.FirstLeaf].Definition[ranges[node.FirstLeaf].Start.Value] >= node.Definition;
        for (var ordinal = node.FirstLeaf; ordinal < node.EndLeaf; ordinal++)
        {
            var range = ranges[ordinal];
            for (var entry = range.Start.Value; entry < range.End.Value; entry++)
            {
                if ((columns[ordinal].Definition[entry] >= node.Definition) != present)
                {
                    throw new FormatException("Sibling leaves disagree on ancestor presence.");
                }
            }
        }

        return present;
    }

    /// <summary>Partitions each descendant at the same repeated depth.</summary>
    /// <param name="node">Repeated node.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Entry slices.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Repeated values.</returns>
    /// <exception cref="FormatException">Sibling repeated counts differ.</exception>
    private static ImmutableArray<object?> Sequence(Node node, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges, CancellationToken cancellationToken)
    {
        var slice = (Range[])ranges.Clone();
        var result = ImmutableArray.CreateBuilder<object?>();
        while (slice[node.FirstLeaf].Start.Value < ranges[node.FirstLeaf].End.Value)
        {
            for (var ordinal = node.FirstLeaf; ordinal < node.EndLeaf; ordinal++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var start = slice[ordinal].Start.Value;
                var end = ranges[ordinal].End.Value;
                if (start >= end)
                {
                    throw new FormatException("Sibling repeated element counts differ.");
                }

                var entry = start + 1;
                while (Continues(columns[ordinal].Repetition, entry, end, node.Repetition))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    entry++;
                }

                slice[ordinal] = new(start, entry);
            }

            result.Add(Value(node, columns, slice, cancellationToken));
            for (var ordinal = node.FirstLeaf; ordinal < node.EndLeaf; ordinal++)
            {
                var end = slice[ordinal].End.Value;
                slice[ordinal] = new(end, end);
            }
        }

        for (var ordinal = node.FirstLeaf; ordinal < node.EndLeaf; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (slice[ordinal].Start.Value != ranges[ordinal].End.Value)
            {
                throw new FormatException("Sibling repeated element counts differ.");
            }
        }

        return result.ToImmutable();
    }

    /// <summary>Checks whether an entry continues a deeper repeated descendant.</summary>
    /// <param name="repetition">Repetition stream.</param>
    /// <param name="entry">Candidate entry.</param>
    /// <param name="end">Slice end.</param>
    /// <param name="depth">Current repeated depth.</param>
    /// <returns>Whether the entry belongs to the current occurrence.</returns>
    private static bool Continues(uint[] repetition, int entry, int end, int depth) => entry < end && repetition[entry] > depth;

    /// <summary>Reads one present occurrence.</summary>
    /// <param name="node">Present node.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Entry slices.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>A scalar or struct.</returns>
    private static object? Value(Node node, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges, CancellationToken cancellationToken)
    {
        if (!node.Row.PhysicalType.HasValue)
        {
            return node.Shape is { } shape ? Collection(node, shape, columns, ranges, cancellationToken) : Struct(node, columns, ranges, cancellationToken);
        }

        var range = ranges[node.FirstLeaf];
        return columns[node.FirstLeaf].Values[range.Start.Value];
    }

    /// <summary>Removes collection wrappers and preserves map iteration order.</summary>
    /// <param name="node">Annotated collection.</param>
    /// <param name="shape">Validated logical shape.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Entry slices.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>A list or ordered SQL map.</returns>
    private static object Collection(Node node, ParquetCollectionShape shape, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges, CancellationToken cancellationToken)
    {
        var repeated = node.Children[0];
        var items = (ImmutableArray<object?>)Read(repeated, columns, ranges, cancellationToken)!;
        if (shape.Kind == "list" || !shape.ValueIndex.HasValue)
        {
            var result = shape.ElementIndex == shape.RepeatedIndex ? items : items.Select(item => ((IReadOnlyDictionary<string, object?>)item!)[repeated.Children[0].Row.Name]).ToImmutableArray();
            ParquetFiniteVectorRows.Validate(node.Row, result);

            return result;
        }

        var keys = new List<object?>();
        var values = new List<object?>();
        foreach (var item in items)
        {
            var fields = (IReadOnlyDictionary<string, object?>)item!;
            keys.Add(fields[repeated.Children[0].Row.Name]);
            values.Add(fields[repeated.Children[1].Row.Name]);
        }

        return SqlMap.Create(keys, values)!;
    }

    /// <summary>Materializes an immutable struct with exact field names.</summary>
    /// <param name="node">Struct node.</param>
    /// <param name="columns">Decoded columns.</param>
    /// <param name="ranges">Entry slices.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Named child values.</returns>
    private static SqlStructValue Struct(Node node, IReadOnlyList<ParquetDecodedLeaf> columns, Range[] ranges, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var child in node.Children)
        {
            result.Add(child.Row.Name, Read(child, columns, ranges, cancellationToken));
        }

        if (node.Row.LogicalType == ParquetFileReference.LogicalType)
        {
            ParquetFileReference.Validate(result);
        }

        return new(result);
    }

    /// <summary>A validated physical subtree and its leaf interval.</summary>
    /// <param name="Row">Schema row.</param>
    /// <param name="Definition">Presence threshold.</param>
    /// <param name="Repetition">Repeated depth.</param>
    /// <param name="FirstLeaf">First descendant ordinal.</param>
    /// <param name="EndLeaf">Exclusive descendant end.</param>
    /// <param name="Children">Immediate child nodes.</param>
    /// <param name="Shape">Optional logical collection shape.</param>
    [System.Diagnostics.DebuggerDisplay("Name = {Row.Name}")]
    private sealed record Node(ParquetSchemaRow Row, int Definition, int Repetition, int FirstLeaf, int EndLeaf, IReadOnlyList<Node> Children, ParquetCollectionShape? Shape);
}
