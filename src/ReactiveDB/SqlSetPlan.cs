// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves common set column types without reading either stream.</summary>
internal sealed class SqlSetPlan
{
    /// <summary>Initializes a new instance of the <see cref="SqlSetPlan"/> class.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="names">Combined output labels.</param>
    /// <param name="byName">Whether columns match by label.</param>
    /// <param name="token">Enumeration cancellation.</param>
    internal SqlSetPlan(SqlResult left, SqlResult right, string[] names, bool byName, CancellationToken token)
    {
        var first = Types(left);
        var second = Types(right);
        var types = new string?[names.Length];
        ISqlStruct?[]? structs = null;
        Func<object, object?>?[]? a = null;
        Func<object, object?>?[]? b = null;
        SqlCollation?[]? collations = null;
        for (var index = 0; index < names.Length; index++)
        {
            var leftPolicy = Policy(left, names[index], index, byName);
            var rightPolicy = Policy(right, names[index], index, byName);
            if (leftPolicy is not null || rightPolicy is not null)
            {
                collations ??= new SqlCollation?[names.Length];
                collations[index] = SqlCollation.Resolve(leftPolicy, rightPolicy);
            }

            var x = byName ? Lookup(left.Names, first, names[index]) : first[index];
            var y = byName ? Lookup(right.Names, second, names[index]) : second[index];
            var common = SqlSetType.Common(x, y);
            if (common is null)
            {
                continue;
            }

            types[index] = common;
            SqlColumn? record = null;
            if (SqlSetStruct.IsStruct(common))
            {
                record = new($"item {SqlOrigin.Resolve(common)}", [], [], 0, true);
                structs ??= new ISqlStruct?[names.Length];
                structs[index] = record.Structure;
            }

            Assign(ref a, index, names.Length, x, common, record);
            Assign(ref b, index, names.Length, y, common, record);
        }

        Origin = new(null, Match.Empty, types, structs) { Collations = collations };
        First = Align(left, names, byName, a, token);
        Second = Align(right, names, byName, b, token);
    }

    /// <summary>Gets the propagated set declarations.</summary>
    internal SqlOrigin Origin { get; }

    /// <summary>Gets the converted first operand.</summary>
    internal IAsyncEnumerable<Row> First { get; }

    /// <summary>Gets the converted second operand.</summary>
    internal IAsyncEnumerable<Row> Second { get; }

    /// <summary>Converts a non-null field when its domain changes.</summary>
    /// <param name="value">Projected value.</param>
    /// <param name="convert">Optional target conversion.</param>
    /// <returns>Promoted value.</returns>
    /// <exception cref="OverflowException">The target cannot represent the input.</exception>
    internal static object? ConvertCell(object? value, Func<object, object?>? convert) =>
        value is not null && convert is not null ? convert(value) ?? throw new OverflowException("Set value exceeds the common SQL type.") : value;

    /// <summary>Finds explicit input policy by the same alignment used for values.</summary>
    /// <param name="input">Input projection.</param>
    /// <param name="name">Output label.</param>
    /// <param name="index">Output ordinal.</param>
    /// <param name="byName">Whether labels determine alignment.</param>
    /// <returns>The explicit policy, or null for an unannotated or missing column.</returns>
    private static SqlCollation? Policy(SqlResult input, string name, int index, bool byName)
    {
        if (input.Origin?.Collations is not { } policies)
        {
            return null;
        }

        if (!byName)
        {
            return policies[index];
        }

        for (var ordinal = 0; ordinal < input.Names.Length; ordinal++)
        {
            if (input.Names[ordinal].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return policies[ordinal];
            }
        }

        return null;
    }

    /// <summary>Reserves conversion storage only for changed input types.</summary>
    /// <param name="slots">Conversions for this operand.</param>
    /// <param name="index">Result ordinal.</param>
    /// <param name="width">Result width.</param>
    /// <param name="source">Source declaration.</param>
    /// <param name="target">Shared declaration.</param>
    /// <param name="record">Optional shared struct converter.</param>
    private static void Assign(ref Func<object, object?>?[]? slots, int index, int width, string? source, string target, SqlColumn? record)
    {
        if (source == target || source == "NULL")
        {
            return;
        }

        slots ??= new Func<object, object?>?[width];
        slots[index] = record is null ? SqlSetType.Converter(target) : record.ConvertValue;
    }

    /// <summary>Collects declarations from explicit casts and table projections.</summary>
    /// <param name="source">Bound operand.</param>
    /// <returns>Input declarations.</returns>
    private static string?[] Types(SqlResult source)
    {
        var types = SqlTableSource.DeclaredTypes(source.Names.Length, source.Origin);
        if (source.Origin?.CastTypes is { } casts)
        {
            for (var index = 0; index < types.Length; index++)
            {
                types[index] = casts[index] ?? types[index];
            }
        }

        return types;
    }

    /// <summary>Finds the declaration for a named column, including null padding.</summary>
    /// <param name="names">Input labels.</param>
    /// <param name="types">Input declarations.</param>
    /// <param name="name">Output label.</param>
    /// <returns>Matched type or null padding marker.</returns>
    private static string? Lookup(string[] names, string?[] types, string name)
    {
        for (var index = 0; index < names.Length; index++)
        {
            if (names[index].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return types[index];
            }
        }

        return "NULL";
    }

    /// <summary>Preserves the original stream when no conversion is required.</summary>
    /// <param name="input">Source result.</param>
    /// <param name="names">Output names.</param>
    /// <param name="byName">Whether to use labels.</param>
    /// <param name="conversions">Conversions by ordinal.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Aligned stream.</returns>
    private static IAsyncEnumerable<Row> Align(SqlResult input, string[] names, bool byName, Func<object, object?>?[]? conversions, CancellationToken token)
    {
        if (conversions is null)
        {
            return SqlSet.Align(input, names, byName, token);
        }

        return input.Rows is ISqlSetProjection projection && input.Names.AsSpan().SequenceEqual(names)
            ? projection.Promote(conversions)
            : ConvertRows(input.Rows, names, byName ? names : input.Names, conversions, token);
    }

    /// <summary>Renames, pads and promotes each row in one pass with shared result ordinals.</summary>
    /// <param name="rows">Input stream.</param>
    /// <param name="names">Output labels.</param>
    /// <param name="lookup">Input labels in result order.</param>
    /// <param name="conversions">Bound conversions.</param>
    /// <param name="token">Combined cancellation.</param>
    /// <returns>Promoted rows.</returns>
    /// <exception cref="OverflowException">A value exceeds the target decimal domain.</exception>
    private static async IAsyncEnumerable<Row> ConvertRows(
        IAsyncEnumerable<Row> rows,
        string[] names,
        string[] lookup,
        Func<object, object?>?[] conversions,
        [EnumeratorCancellation] CancellationToken token)
    {
        var positions = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var label in names)
        {
            positions.Add(label, positions.Count);
        }

        await using var cursor = rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var cells = new object?[names.Length];
            for (var index = 0; index < names.Length; index++)
            {
                _ = cursor.Current.TryGetValue(lookup[index], out var value);
                cells[index] = ConvertCell(value, conversions[index]);
            }

            yield return new SqlOutputRow(positions, cells);
        }
    }
}
