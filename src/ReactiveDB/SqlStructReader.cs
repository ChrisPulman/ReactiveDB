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
/// <param name="packed">Whether fields can be evaluated directly in constructor order.</param>
/// <param name="namedType">Optional catalog declaration.</param>
internal sealed class SqlStructReader<T>(List<string> names, List<Func<T, object?>> readers, Func<T, object?> read, bool packed = false, string? namedType = null) : ISqlStruct
{
    /// <summary>Characters that end a field name in a declaration.</summary>
    private static readonly System.Buffers.SearchValues<char> Delimiters = System.Buffers.SearchValues.Create(" \t\r\n,()[]{}'\"");

    /// <summary>Gets the conditional source for a field that is itself a struct.</summary>
    internal ChoiceField? Conditional => read.Target as ChoiceField;

    /// <summary>Gets the marker of a struct with a collated field, so the struct is not compared without it.</summary>
    internal SqlTextPolicy Policy
    {
        get
        {
            SqlTextPolicy policy = default;
            foreach (var reader in readers)
            {
                policy = SqlTextPolicy.Combine(policy, SqlCollatedReader<T>.Of(reader).Field());
            }

            return policy;
        }
    }

    /// <summary>Preserves field schemas across lazy conditional alternatives.</summary>
    /// <param name="alternatives">Possible branch readers.</param>
    /// <param name="select">Lazy branch selection.</param>
    /// <returns>Reader retaining known field metadata.</returns>
    internal static Func<T, object?> Choice(IEnumerable<Func<T, object?>> alternatives, Func<T, object?> select)
    {
        Dictionary<string, List<Func<T, object?>>>? fields = null;
        foreach (var alternative in alternatives)
        {
            if (alternative.Target is not SqlStructReader<T> schema)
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
            var selector = new ChoiceField(select, name);

            names.Add(name);
            readers.Add(Choice(field.Value, selector.Read));
        }

        return new SqlStructReader<T>(names, readers, select).Read;
    }

    /// <summary>Resolves a field path after checking for an exact column binding.</summary>
    /// <param name="columns">Input bindings.</param>
    /// <param name="symbol">Qualified field name.</param>
    /// <returns>Field selector when the struct schema is known.</returns>
    internal static Func<T, object?>? Resolve(IReadOnlyDictionary<string, Func<T, object?>> columns, string symbol)
    {
        if (symbol is ['"', .., '"'])
        {
            return columns.GetValueOrDefault(SqlIdentifier.Decode(symbol));
        }

        if (SqlQuotedNames.TryFind(columns, symbol, out var read))
        {
            return read;
        }

        var separator = symbol.IndexOf('.');
        if (separator < 0)
        {
            return null;
        }

        var second = symbol.IndexOf('.', separator + 1);
        if (second >= 0 && SqlQuotedNames.TryFind(columns, symbol[..second], out read))
        {
            separator = second;
        }
        else
        {
            _ = SqlQuotedNames.TryFind(columns, symbol[..separator], out read);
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
            bound.Add(readers[i].Target is ISqlStruct nested
                ? nested.Rebind(Field)
                : SqlCollatedReader<Row>.Inherit(SqlDeclaredReader<Row>.Bind(Field, SqlCastReader<T>.TypeOf(readers[i].Target)), SqlCollatedReader<T>.Of(readers[i])));
        }

        return new SqlStructReader<Row>(names, bound, readColumn, namedType: namedType).Read;
    }

    /// <summary>Finds the collation of one field.</summary>
    /// <param name="field">Field label.</param>
    /// <returns>Collation of the field, or none for an unknown field.</returns>
    internal SqlTextPolicy FieldPolicy(string field) => Field(field) is { } reader ? SqlCollatedReader<T>.Of(reader) : default;

    /// <summary>Combines direct construction with set conversion when field order is preserved.</summary>
    /// <param name="target">Combined output fields.</param>
    /// <returns>Fused constructor, or null if the original expression must run.</returns>
    internal Func<T, object?>? Promote(SqlStructType target) => packed ? target.Constructor(names, readers) : null;

    /// <summary>Infers the named result type without evaluating field expressions.</summary>
    /// <returns>A declaration when all field types are known.</returns>
    internal string? Declaration() => namedType ?? StructuralDeclaration();

    /// <summary>Describes an anonymous record by its fields.</summary>
    /// <returns>Field declaration or null for unknown fields.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string? StructuralDeclaration() => Describe(static read => SqlCastReader<T>.TypeOf(read.Target));

    /// <summary>Describes the record from fields that are typed as projections.</summary>
    /// <returns>Record declaration or null for unknown fields.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string? StaticDeclaration() => Describe(SqlStaticType.Of);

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

    /// <summary>Describes an anonymous record when every field has a type and a name that a declaration can hold.</summary>
    /// <param name="type">Finds the type of a field.</param>
    /// <returns>Record declaration or null.</returns>
    private string? Describe(Func<Func<T, object?>, string?> type)
    {
        var fields = new string[names.Count];
        for (var index = 0; index < fields.Length; index++)
        {
            if (names[index].AsSpan().ContainsAny(Delimiters) || type(readers[index]) is not { } declaration)
            {
                return null;
            }

            fields[index] = $"{names[index]} {declaration}";
        }

        return $"STRUCT({string.Join(", ", fields)})";
    }

    /// <summary>Looks up a declared field once when binding an expression.</summary>
    /// <param name="field">Field label.</param>
    /// <returns>Matching field selector, if present.</returns>
    private Func<T, object?>? Field(ReadOnlySpan<char> field)
    {
        if (field.StartsWith(SqlQuotedNames.Prefix, StringComparison.Ordinal))
        {
            field = SqlQuotedNames.Decode(field.ToString());
        }

        for (var i = 0; i < names.Count; i++)
        {
            if (field.Equals(names[i], StringComparison.OrdinalIgnoreCase))
            {
                return readers[i];
            }
        }

        return null;
    }

    /// <summary>Describes a path in a single selected conditional value.</summary>
    /// <param name="select">Enclosing selector.</param>
    /// <param name="key">Field label.</param>
    /// <param name="type">Known result declaration, if available.</param>
    internal sealed class ChoiceField(Func<T, object?> select, string key, string? type = null)
    {
        /// <summary>Gets the field declaration.</summary>
        internal string? Declaration { get; } = type;

        /// <summary>Gets the root branch selector shared by sibling fields.</summary>
        internal Func<T, object?> Root { get; } = select.Target is ChoiceField parent ? parent.Root : select;

        /// <summary>Reads the field as a standalone projection.</summary>
        /// <param name="row">Input row.</param>
        /// <returns>Selected field.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal object? Read(T row) => Extract(Root(row));

        /// <summary>Reads the field from an already selected root.</summary>
        /// <param name="value">Conditional result.</param>
        /// <returns>Selected field.</returns>
        internal object? Extract(object? value)
        {
            if (select.Target is ChoiceField parent)
            {
                value = parent.Extract(value);
            }

            return value is null ? null : ReadConditionalField(value, key);
        }
    }
}
