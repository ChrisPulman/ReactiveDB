// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves positional tuples and named union declarations.</summary>
internal static class SqlTaggedType
{
    /// <summary>Recognizes a named tuple or union column.</summary>
    private static readonly Regex Prefix = new(@"\A\w+\s+(?<type>TUPLE|UNION)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Extracts tagged composite types while preserving column suffixes.</summary>
    /// <param name="text">Column declaration to normalize.</param>
    /// <param name="depth">Enclosing composite depth.</param>
    /// <param name="align">Whether nested structures allow missing fields.</param>
    /// <returns>The declared converter, or null for another type.</returns>
    /// <exception cref="FormatException">Invalid members or excessive nesting.</exception>
    internal static Func<object, object?>? Take(ref string text, int depth, bool align)
    {
        if (!text.Contains('('))
        {
            return null;
        }

        var prefix = Prefix.Match(text);
        if (!prefix.Success)
        {
            return null;
        }

        var end = SqlNesting.Close(text, prefix.Length);
        var suffix = text.AsSpan(end + 1);
        var length = suffix.Length - suffix.TrimStart("[]0123456789 ".AsSpan()).Length;
        var childDepth = depth + 1 + suffix[..length].Count('[');
        if (depth >= SqlListType.MaximumDepth || childDepth > SqlListType.MaximumDepth)
        {
            throw new FormatException("Composite type nesting exceeds the supported depth.");
        }

        var parts = SqlGrammar.Split(text[prefix.Length..end]);
        var tuple = prefix.Groups["type"].Value.Equals("TUPLE", StringComparison.OrdinalIgnoreCase);
        var fields = new SqlColumn[parts.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            if (parts[i].Length == 0)
            {
                throw new FormatException("Composite members cannot be empty.");
            }

            var checks = new List<string>();
            var references = new List<SqlReference>();
            var declaration = tuple ? $"item{i.ToString(CultureInfo.InvariantCulture)} {parts[i]}" : parts[i];
            var field = new SqlColumn(declaration, checks, references, childDepth, align);
            if (Constrained(field, checks, references))
            {
                throw new FormatException("Composite members cannot declare constraints.");
            }

            fields[i] = field;
        }

        text = string.Concat(text.AsSpan(0, prefix.Groups["type"].Index), "VARCHAR", suffix);
        return tuple ? new SqlTupleType(fields).Convert : new SqlUnionType(fields).Convert;

        static bool Constrained(SqlColumn field, List<string> checks, List<SqlReference> references) =>
            field.Primary || field.Required || field.Unique || field.DefaultLiteral is not null || checks.Count != 0 || references.Count != 0;
    }
}
