// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves bounded named records through ordinary column conversions.</summary>
/// <param name="columns">Validated fields in declared order.</param>
/// <param name="align">Whether absent set fields produce nulls.</param>
internal sealed class SqlStructType(SqlColumn[] columns, bool align) : ISqlStruct
{
    /// <summary>Recognizes the start of a named composite field.</summary>
    private static readonly Regex Prefix = new(@"\A\w+\s+(?<type>STRUCT)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Extracts a structure from a named declaration while retaining outer constraints.</summary>
    /// <param name="text">Declaration to normalize for the scalar grammar.</param>
    /// <param name="depth">Enclosing composite depth.</param>
    /// <param name="align">Whether this is a set conversion.</param>
    /// <returns>Record converter or null.</returns>
    /// <exception cref="FormatException">Invalid fields or excessive depth.</exception>
    internal static Func<object, object?>? Take(ref string text, int depth, bool align)
    {
        var prefix = Prefix.Match(text);
        if (!prefix.Success)
        {
            return null;
        }

        if (depth >= SqlListType.MaximumDepth)
        {
            throw new FormatException("Composite type nesting exceeds the supported depth.");
        }

        var open = prefix.Length - 1;
        var end = SqlNesting.Close(text, open + 1);
        var suffix = text.AsSpan(end + 1);
        var length = suffix.Length - suffix.TrimStart("[]0123456789 ".AsSpan()).Length;
        var childDepth = depth + 1 + suffix[..length].Count('[');
        var parts = SqlGrammar.Split(text[(open + 1)..end]);
        var fields = new SqlColumn[parts.Length];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < fields.Length; i++)
        {
            var checks = new List<string>();
            var references = new List<SqlReference>();
            var field = new SqlColumn(parts[i], checks, references, childDepth, align);
            if (!names.Add(field.Name) || Constrained(field, checks, references))
            {
                throw new FormatException("Structure fields require unique names and unconstrained types.");
            }

            fields[i] = field;
        }

        text = string.Concat(text.AsSpan(0, prefix.Groups["type"].Index), "VARCHAR", suffix);
        return new SqlStructType(fields, align).Convert;

        static bool Constrained(SqlColumn field, List<string> checks, List<SqlReference> references) =>
            field.Primary || field.Required || field.Unique || field.DefaultLiteral is not null || checks.Count != 0 || references.Count != 0;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    Func<Row, object?> ISqlStruct.Rebind(Func<Row, object?> readColumn) => Bind(readColumn);

    /// <summary>Exposes named fields without enumerating stored rows.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="read">Cell reader.</param>
    /// <param name="conditional">Whether siblings share a lazy branch selection.</param>
    /// <param name="namedType">Optional persistent name.</param>
    /// <returns>Expandable cell selector.</returns>
    internal Func<T, object?> Bind<T>(Func<T, object?> read, bool conditional = false, string? namedType = null)
    {
        var names = new List<string>(columns.Length);
        var selectors = new List<Func<T, object?>>(columns.Length);
        foreach (var column in columns)
        {
            names.Add(column.Name);
            object? Field(T row) => ((SqlStructValue?)read(row))?[column.Name];
            var selector = conditional
                ? new SqlStructReader<T>.ChoiceField(read, column.Name, column.TypeName).Read
                : SqlDeclaredReader<T>.Bind(Field, column.TypeName);
            selectors.Add(column.Structure is { } nested ? nested.Bind(selector, conditional) : selector);
        }

        return new SqlStructReader<T>(names, selectors, read, namedType: namedType).Read;
    }

    /// <summary>Binds direct struct construction for an ordered prefix of the target fields.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="names">Constructor names in evaluation order.</param>
    /// <param name="readers">Constructor expressions.</param>
    /// <returns>One-pass constructor or null for reordered fields.</returns>
    internal Func<T, object?>? Constructor<T>(List<string> names, List<Func<T, object?>> readers)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (!columns[i].Name.Equals(names[i], StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return row =>
        {
            var result = new Dictionary<string, object?>(columns.Length, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columns.Length; i++)
            {
                var field = columns[i];
                result.Add(field.Name, i < readers.Count ? ConvertField(field, readers[i](row)) : null);
            }

            return new SqlStructValue(result);
        };
    }

    /// <summary>Converts a field while preserving its recursive failure path.</summary>
    /// <param name="field">Declared field.</param>
    /// <param name="value">Field value.</param>
    /// <returns>Converted field value.</returns>
    private static object? ConvertField(SqlColumn field, object? value)
    {
        try
        {
            return field.ConvertValue(value);
        }
        catch (FormatException error)
        {
            throw SqlConversionPath.Field(field.Name, error);
        }
    }

    /// <summary>Copies exactly the declared fields in their schema order.</summary>
    /// <param name="value">Input record.</param>
    /// <returns>Owned record.</returns>
    /// <exception cref="FormatException">The input has an incompatible structure shape.</exception>
    private SqlStructValue Convert(object value)
    {
        if (value is not IReadOnlyDictionary<string, object?> source)
        {
            throw SqlConversionPath.Shape("Expected a structure.");
        }

        if (!align && source.Count > columns.Length)
        {
            throw SqlConversionPath.Shape("Unexpected structure fields.");
        }

        if (source is SqlStructValue)
        {
            return Copy(source);
        }

        var lookup = new Dictionary<string, object?>(source.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var field in source)
        {
            if (!lookup.TryAdd(field.Key, field.Value))
            {
                throw SqlConversionPath.Shape("Duplicate structure field.");
            }
        }

        return Copy(lookup);
    }

    /// <summary>Validates and converts each field in declaration order.</summary>
    /// <param name="lookup">Case-insensitive fields.</param>
    /// <returns>Owned struct with converted fields.</returns>
    private SqlStructValue Copy(IReadOnlyDictionary<string, object?> lookup)
    {
        var fields = columns;
        var result = new Dictionary<string, object?>(fields.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (!lookup.TryGetValue(field.Name, out var item) && !align)
            {
                throw SqlConversionPath.Field(field.Name, new("Missing structure field."));
            }

            result.Add(field.Name, ConvertField(field, item));
        }

        return new(result);
    }
}
