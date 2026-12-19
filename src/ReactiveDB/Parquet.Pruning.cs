// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Conservative integer row group elimination.</summary>
public static partial class Parquet
{
    /// <summary>Accepts only a single unqualified integer comparison and a simple projection.</summary>
    private static readonly Regex PruningQuery = new(
        @"\ASELECT\s+(?:\*|[A-Za-z_][A-Za-z_0-9]*)\s+FROM\s+input\s+WHERE\s+([A-Za-z_][A-Za-z_0-9]*)\s*(=|!=|<>|<=|>=|<|>)\s*(-?[0-9]+)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Chooses an exclusion predicate without changing residual SQL evaluation.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="rows">Unoptimized rows.</param>
    /// <param name="metadata">Footer.</param>
    /// <param name="schema">Flat schema.</param>
    /// <param name="sql">Bound query.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows requiring residual evaluation.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadPrunedRows(
        Stream source,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        Dictionary<int, object> metadata,
        List<object> schema,
        string sql,
        CancellationToken cancellationToken)
    {
        var match = PruningQuery.Match(sql);
        if (!match.Success || !long.TryParse(match.Groups[ReadValue3].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            return rows;
        }

        var column = PruningColumn(schema, match.Groups[1].Value);
        if (column < 0 || !PruningOrder(metadata, column, schema.Count - 1))
        {
            return rows;
        }

        var physical = ReadNumber(ReadStruct(schema[column + 1]), 1);
        return ReadRowsAsync(source, cancellationToken, group => PruningExcludes(group, column, physical, match.Groups[1].Value, value, match.Groups[ReadValue2].Value));
    }

    /// <summary>Finds one unambiguous signed primitive column.</summary>
    /// <param name="schema">Schema.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Column index or minus one.</returns>
    private static int PruningColumn(List<object> schema, string name)
    {
        var column = -1;
        for (var index = 1; index < schema.Count; index++)
        {
            var field = ReadStruct(schema[index]);
            if (!ReadText(field, ReadValue4).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (column >= 0 || !PruningField(field))
            {
                return -1;
            }

            column = index - 1;
        }

        return column;
    }

    /// <summary>Requires flat unannotated signed storage.</summary>
    /// <param name="field">Schema element.</param>
    /// <returns>Whether statistics have signed integer semantics.</returns>
    private static bool PruningField(Dictionary<int, object> field) =>
        !field.ContainsKey(ReadValue6) && !field.ContainsKey(ReadLogicalTypeField)
        && ReadNumber(field, 1) is 1 or ReadValue2;

    /// <summary>Requires a type-defined column order.</summary>
    /// <param name="metadata">Footer.</param>
    /// <param name="column">Column index.</param>
    /// <param name="count">Column count.</param>
    /// <returns>Whether the modern bounds have known ordering.</returns>
    private static bool PruningOrder(Dictionary<int, object> metadata, int column, int count) =>
        metadata.GetValueOrDefault(ReadValue7) is List<object> orders && orders.Count == count
        && orders[column] is Dictionary<int, object> { Count: 1 } order
        && order.GetValueOrDefault(1) is Dictionary<int, object> { Count: 0 };

    /// <summary>Rejects a group only with matching metadata and exact valid modern bounds.</summary>
    /// <param name="group">Row group.</param>
    /// <param name="column">Column index.</param>
    /// <param name="physical">Signed storage type.</param>
    /// <param name="name">Expected column name.</param>
    /// <param name="value">Comparison operand.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>Whether no row can match.</returns>
    private static bool PruningExcludes(Dictionary<int, object> group, int column, long physical, string name, long value, string operation)
    {
        var detail = PruningDetail(ReadList(group, 1)[column], physical, name);
        if (detail?.GetValueOrDefault(ReadLogicalTypeField) is not Dictionary<int, object> statistics || !PruningExact(statistics))
        {
            return false;
        }

        if (statistics.GetValueOrDefault(ReadValue5) is not byte[] maximum || statistics.GetValueOrDefault(ReadValue6) is not byte[] minimum)
        {
            return false;
        }

        return PruningBounds(minimum, maximum, physical, value, operation);
    }

    /// <summary>Compares well-formed signed bounds.</summary>
    /// <param name="minimum">Minimum bytes.</param>
    /// <param name="maximum">Maximum bytes.</param>
    /// <param name="physical">Storage.</param>
    /// <param name="value">Operand.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>Whether the comparison cannot match the bounds.</returns>
    private static bool PruningBounds(byte[] minimum, byte[] maximum, long physical, long value, string operation)
    {
        var width = physical == 1 ? sizeof(int) : sizeof(long);
        if (maximum.Length != width || minimum.Length != width)
        {
            return false;
        }

        var lower = physical == 1 ? BinaryPrimitives.ReadInt32LittleEndian(minimum) : BinaryPrimitives.ReadInt64LittleEndian(minimum);
        var upper = physical == 1 ? BinaryPrimitives.ReadInt32LittleEndian(maximum) : BinaryPrimitives.ReadInt64LittleEndian(maximum);
        return lower <= upper && PruningComparison(lower, upper, value, operation);
    }

    /// <summary>Tests whether a comparison excludes a valid signed interval.</summary>
    /// <param name="lower">Inclusive minimum.</param>
    /// <param name="upper">Inclusive maximum.</param>
    /// <param name="value">Comparison literal.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>Whether no non-null value can match.</returns>
    private static bool PruningComparison(long lower, long upper, long value, string operation) =>
        operation switch
        {
            "<" => lower >= value,
            "<=" => lower > value,
            ">" => upper <= value,
            ">=" => upper < value,
            "!=" or "<>" => lower == value && upper == value,
            _ => value < lower || value > upper,
        };

    /// <summary>Checks exactness flags.</summary>
    /// <param name="statistics">Statistics.</param>
    /// <returns>Whether both bounds are exact.</returns>
    private static bool PruningExact(Dictionary<int, object> statistics) =>
        statistics.GetValueOrDefault(ReadValue7) is true && statistics.GetValueOrDefault(ReadValue8) is true;

    /// <summary>Finds matching inline column metadata.</summary>
    /// <param name="value">Chunk.</param>
    /// <param name="physical">Storage type.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Matching metadata or null.</returns>
    private static Dictionary<int, object>? PruningDetail(object value, long physical, string name)
    {
        if (value is not Dictionary<int, object> chunk || chunk.ContainsKey(1)
            || chunk.GetValueOrDefault(ReadValue3) is not Dictionary<int, object> detail)
        {
            return null;
        }

        return PruningPath(detail, physical, name) ? detail : null;
    }

    /// <summary>Checks physical type and one-element path.</summary>
    /// <param name="detail">Column metadata.</param>
    /// <param name="physical">Storage.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether the path matches exactly.</returns>
    private static bool PruningPath(Dictionary<int, object> detail, long physical, string name) =>
        detail.GetValueOrDefault(1) is int type && type == physical
        && detail.GetValueOrDefault(ReadValue3) is List<object> { Count: 1 } path
        && path[0] is byte[] pathName && pathName.AsSpan().SequenceEqual(System.Text.Encoding.UTF8.GetBytes(name));
}
