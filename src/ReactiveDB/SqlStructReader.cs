// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Pairs a scalar struct expression with its individual field selectors.</summary>
/// <typeparam name="T">Source row.</typeparam>
/// <param name="names">Field names.</param>
/// <param name="readers">Field expressions.</param>
/// <param name="read">Complete struct expression.</param>
internal sealed class SqlStructReader<T>(List<string> names, List<Func<T, object?>> readers, Func<T, object?> read) : ISqlStruct
{
    /// <summary>Preserves field schemas across lazy conditional alternatives.</summary>
    /// <param name="alternatives">Possible branch readers.</param>
    /// <param name="select">Lazy branch selection.</param>
    /// <returns>Reader retaining known field metadata.</returns>
    internal static Func<T, object?> Choice(IEnumerable<Func<T, object?>?> alternatives, Func<T, object?> select)
    {
        Dictionary<string, List<Func<T, object?>>>? fields = null;
        foreach (var alternative in alternatives)
        {
            if (alternative?.Target is not SqlStructReader<T> schema)
            {
                continue;
            }

#if NET11_0_OR_GREATER
            fields ??= [with(StringComparer.OrdinalIgnoreCase)];
#else
            fields ??= new(StringComparer.OrdinalIgnoreCase);
#endif
            var labels = new List<string>();
            var values = new List<Func<T, object?>>();
            schema.Append(labels, values);
            for (var i = 0; i < labels.Count; i++)
            {
                ref var known = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(fields, labels[i], out _);
                known ??= [];

                known.Add(values[i]);
            }
        }

        if (fields is null)
        {
            return select;
        }

        var names = new List<string>(fields.Count);
        var readers = new List<Func<T, object?>>(fields.Count);
        foreach (var field in fields)
        {
            var name = field.Key;
            object? ReadField(T row) => select(row) is { } value ? ReadConditionalField(value, name) : null;

            names.Add(name);
            readers.Add(Choice(field.Value, ReadField));
        }

        return new SqlStructReader<T>(names, readers, select).Read;
    }

    /// <summary>Resolves a field path after checking for an exact column binding.</summary>
    /// <param name="columns">Input bindings.</param>
    /// <param name="symbol">Qualified field name.</param>
    /// <returns>Field selector when the struct schema is known.</returns>
    internal static Func<T, object?>? Resolve(IReadOnlyDictionary<string, Func<T, object?>> columns, string symbol)
    {
        if (columns.TryGetValue(symbol, out var read))
        {
            return read;
        }

        var separator = symbol.IndexOf('.');
        if (separator < 0)
        {
            return null;
        }

        var second = symbol.IndexOf('.', separator + 1);
        if (second >= 0 && columns.TryGetValue(symbol[..second], out read))
        {
            separator = second;
        }
        else
        {
            read = columns.GetValueOrDefault(symbol[..separator]);
        }

        var path = symbol.AsSpan(separator + 1);
        foreach (var part in path.Split('.'))
        {
            if (read?.Target is not SqlStructReader<T> reader)
            {
                return null;
            }

            read = reader.Field(path[part]);
        }

        return read;
    }

    /// <inheritdoc/>
    Func<Row, object?> ISqlStruct.Rebind(Func<Row, object?> readColumn)
    {
        var bound = new List<Func<Row, object?>>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var key = names[i];
            object? Field(Row row) =>
                readColumn(row) is { } value ? ReadConditionalField(value, key) : null;
            bound.Add(readers[i].Target is ISqlStruct nested ? nested.Rebind(Field) : Field);
        }

        return new SqlStructReader<Row>(names, bound, readColumn).Read;
    }

    /// <summary>Appends bound fields in declaration order.</summary>
    /// <param name="fields">Destination labels.</param>
    /// <param name="selectors">Destination readers.</param>
    internal void Append(List<string> fields, List<Func<T, object?>> selectors)
    {
        fields.AddRange(names);
        selectors.AddRange(readers);
    }

    /// <summary>Evaluates the original expression when requested as one column.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Struct value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object? Read(T row) => read(row);

    /// <summary>Exposes fields without constructing an intermediate dictionary.</summary>
    /// <param name="depth">Remaining expansion depth.</param>
    /// <param name="mapping">Binding scope.</param>
    /// <param name="output">Projection expressions.</param>
    internal void Expand(int depth, Dictionary<string, Func<T, object?>> mapping, List<string> output)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (depth > 1 && readers[i].Target is SqlStructReader<T> nested)
            {
                nested.Expand(depth - 1, mapping, output);
                continue;
            }

            var symbol = $"@field{mapping.Count}$";
            mapping.Add(symbol, readers[i]);
            output.Add($"{symbol} AS {names[i]}");
        }
    }

    /// <summary>Reads an optional field from a selected conditional struct.</summary>
    /// <param name="value">Selected value.</param>
    /// <param name="key">Field label.</param>
    /// <returns>Field value or null.</returns>
    /// <exception cref="FormatException">Selected value is scalar.</exception>
    private static object? ReadConditionalField(object value, string key) =>
        value is Row fields ? fields.GetValueOrDefault(key) : throw new FormatException("Conditional result must be a struct.");

    /// <summary>Looks up a declared field once when binding an expression.</summary>
    /// <param name="field">Field label.</param>
    /// <returns>Matching field selector, if present.</returns>
    private Func<T, object?>? Field(ReadOnlySpan<char> field)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (field.Equals(names[i], StringComparison.OrdinalIgnoreCase))
            {
                return readers[i];
            }
        }

        return null;
    }
}
