// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves bounded named records through ordinary column conversions.</summary>
/// <param name="columns">Validated fields in declared order.</param>
internal sealed class SqlStructType(SqlColumn[] columns)
{
    /// <summary>Recognizes the start of a named composite field.</summary>
    private static readonly Regex Prefix = new(@"\A\w+\s+(?<type>STRUCT)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Extracts a structure from a named declaration while retaining outer constraints.</summary>
    /// <param name="text">Declaration to normalize for the scalar grammar.</param>
    /// <param name="depth">Enclosing composite depth.</param>
    /// <returns>Record converter or null.</returns>
    /// <exception cref="FormatException">Invalid fields or excessive depth.</exception>
    internal static Func<object, object?>? Take(ref string text, int depth)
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
            var field = new SqlColumn(parts[i], checks, references, childDepth);
            if (!names.Add(field.Name) || Constrained(field, checks, references))
            {
                throw new FormatException("Structure fields require unique names and unconstrained types.");
            }

            fields[i] = field;
        }

        text = string.Concat(text.AsSpan(0, prefix.Groups["type"].Index), "VARCHAR", suffix);
        return new SqlStructType(fields).Convert;

        static bool Constrained(SqlColumn field, List<string> checks, List<SqlReference> references) =>
            field.Primary || field.Required || field.Unique || field.DefaultLiteral is not null || checks.Count != 0 || references.Count != 0;
    }

    /// <summary>Exposes named fields without enumerating stored rows.</summary>
    /// <param name="read">Cell reader.</param>
    /// <returns>Expandable cell selector.</returns>
    internal Func<SqlRecord, object?> Bind(Func<SqlRecord, object?> read)
    {
        var names = new List<string>(columns.Length);
        var selectors = new List<Func<SqlRecord, object?>>(columns.Length);
        foreach (var column in columns)
        {
            names.Add(column.Name);
            selectors.Add(column.BindField(row => ((SqlStructValue?)read(row))?[column.Name]));
        }

        return new SqlStructReader<SqlRecord>(names, selectors, read).Read;
    }

    /// <summary>Copies exactly the declared fields in their schema order.</summary>
    /// <param name="value">Input record.</param>
    /// <returns>Owned record or null when the shape is incompatible.</returns>
    private SqlStructValue? Convert(object value)
    {
        if (value is not IReadOnlyDictionary<string, object?> source || source.Count != columns.Length)
        {
            return null;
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
                return null;
            }
        }

        return Copy(lookup);
    }

    /// <summary>Validates and converts each field in declaration order.</summary>
    /// <param name="lookup">Case-insensitive fields.</param>
    /// <returns>Owned struct, or null if a field is missing.</returns>
    private SqlStructValue? Copy(IReadOnlyDictionary<string, object?> lookup)
    {
        var fields = columns;
        var result = new Dictionary<string, object?>(fields.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (!lookup.TryGetValue(field.Name, out var item))
            {
                return null;
            }

            result.Add(field.Name, field.ConvertValue(item));
        }

        return new(result);
    }
}
