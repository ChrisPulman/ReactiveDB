// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Expands column-wise expressions into ordinary bound SQL before reading rows.</summary>
/// <param name="Schema">Visible and qualified input fields.</param>
internal readonly record struct SqlColumns(SqlStar Schema)
{
    /// <summary>Finds calls outside quoted SQL strings.</summary>
    private static readonly Regex Calls = new(
        @"'(?:[^']|'')*'|(?:\bUNPACK|\bCOLUMNS)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Matches modified stars at the start of a projection.</summary>
    private static readonly Regex Wildcard = new(
        @"\A(?:\w+\.)?\*",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Final output alias with optional capture placeholders.</summary>
    private static readonly Regex Alias = new(
        """\s+AS\s+(?<name>\w+|'[^']*'|"[^"]*")\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Capture placeholders in an output label.</summary>
    private static readonly Regex Capture = new(
        @"\\(?<number>\d+)",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Checks whether a select list needs advanced expansion.</summary>
    /// <param name="text">Projection text.</param>
    /// <returns>Whether any column operations occur.</returns>
    internal static bool Required(string text) =>
        text.Contains("COLUMNS", StringComparison.OrdinalIgnoreCase) || text.Contains("* ", StringComparison.Ordinal)
        || text.Contains("*\t", StringComparison.Ordinal) || text.Contains("*\n", StringComparison.Ordinal) || text.Contains("*\r", StringComparison.Ordinal);

    /// <summary>Expands a projection, numbering colliding generated labels.</summary>
    /// <param name="expressions">Top-level expressions.</param>
    /// <returns>Ordinary SQL expressions in output order.</returns>
    internal List<string> Project(string[] expressions)
    {
        var output = new List<string>(expressions.Length);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var expression in expressions)
        {
            if (Wildcard.IsMatch(expression))
            {
                foreach (var field in Schema.Select(expression))
                {
                    Append(output, used, field.Value, field.Name);
                }

                continue;
            }

            var text = Unpack(expression);
            var alias = Alias.Match(text);
            var body = alias.Success ? text[..alias.Index] : text;
            var expanded = Expand(body);
            if (expanded is null)
            {
                output.Add(text);
                _ = used.Add(alias.Success ? alias.Groups["name"].Value : text);
                continue;
            }

            AppendFields(output, used, expanded, alias);
        }

        return output;
    }

    /// <summary>Expands WHERE as a conjunction of predicates.</summary>
    /// <param name="text">Filter text.</param>
    /// <returns>Expanded predicate.</returns>
    internal string Filter(string text)
    {
        var unpacked = Unpack(text);
        var expanded = Expand(unpacked);
        if (expanded is null)
        {
            return unpacked;
        }

        var terms = new string[expanded.Count];
        for (var i = 0; i < terms.Length; i++)
        {
            terms[i] = $"({expanded[i].Value})";
        }

        return string.Join(" AND ", terms);
    }

    /// <summary>Expands a key or argument list without attaching aliases.</summary>
    /// <param name="terms">Expressions in declaration order.</param>
    /// <returns>Scalar expressions.</returns>
    internal string[] Keys(string[] terms)
    {
        if (!Array.Exists(terms, static term => term.Contains("COLUMNS", StringComparison.OrdinalIgnoreCase)))
        {
            return terms;
        }

        var result = new List<string>();
        foreach (var term in terms)
        {
            var fields = Expand(term);
            if (fields is null)
            {
                result.Add(term);
                continue;
            }

            foreach (var field in fields)
            {
                result.Add(field.Value);
            }
        }

        return [.. result];
    }

    /// <summary>Preserves stable labels across multiple generated projections.</summary>
    /// <param name="output">Projection list.</param>
    /// <param name="used">Labels in use.</param>
    /// <param name="value">Scalar expression.</param>
    /// <param name="name">Proposed label.</param>
    private static void Append(List<string> output, HashSet<string> used, string value, string name)
    {
        var label = name;
        var suffix = 1;
        while (!used.Add(label))
        {
            label = $"{name}_{suffix}";
            suffix++;
        }

        output.Add(value == label ? value : $"{value} AS {label}");
    }

    /// <summary>Substitutes capture references in an alias.</summary>
    /// <param name="alias">Raw alias.</param>
    /// <param name="field">Selected column.</param>
    /// <returns>Resolved label.</returns>
    /// <exception cref="FormatException">Missing capture.</exception>
    private static string Label(string alias, SqlField field)
    {
        var template = alias.Trim('\'', '"');
        return Capture.Replace(template, match =>
        {
            var index = int.Parse(match.Groups["number"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            if (index == 0)
            {
                return field.Name;
            }

            if (field.Capture is null || index >= field.Capture.Length)
            {
                throw new FormatException("Unknown column-name capture.");
            }

            return field.Capture[index];
        });
    }

    /// <summary>Distinguishes a function argument splice from multiplication.</summary>
    /// <param name="text">Expression.</param>
    /// <param name="index">COLUMNS position.</param>
    /// <returns>Star position or minus one.</returns>
    private static int Shorthand(string text, int index)
    {
        var prefix = text.AsSpan(0, index).TrimEnd();
        if (!prefix.EndsWith("*"))
        {
            return -1;
        }

        var prior = prefix[..^1].TrimEnd();
        return prior.EndsWith("(") || prior.EndsWith(",") ? prefix.Length - 1 : -1;
    }

    /// <summary>Applies a projection alias to expanded fields.</summary>
    /// <param name="output">Result list.</param>
    /// <param name="used">Previously used labels.</param>
    /// <param name="expanded">Selected fields.</param>
    /// <param name="alias">Alias template.</param>
    private static void AppendFields(List<string> output, HashSet<string> used, List<SqlField> expanded, Match alias)
    {
        foreach (var field in expanded)
        {
            var label = alias.Success ? Label(alias.Groups["name"].Value, field) : field.Name;
            Append(output, used, field.Value, label);
        }
    }

    /// <summary>Appends the next occurrence of each expression.</summary>
    /// <param name="fields">Column selections.</param>
    /// <param name="prefix">Text preceding the selector.</param>
    /// <param name="first">Whether this starts a substitution.</param>
    private static void Substitute(List<SqlField> fields, string prefix, bool first)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var value = first && field.Source != field.Value ? $"({field.Value})" : field.Source;
            var previous = first ? string.Empty : field.Value;
            fields[i] = field with { Source = value, Value = string.Concat(previous, prefix, value) };
        }
    }

    /// <summary>Expands an argument splice inside its parent function.</summary>
    /// <param name="text">Projection or filter.</param>
    /// <returns>Expanded argument list.</returns>
    /// <exception cref="FormatException">Missing column selector.</exception>
    private string Unpack(string text)
    {
        var offset = 0;
        StringBuilder? builder = null;
        foreach (var token in Calls.EnumerateMatches(text))
        {
            if (token.Index < offset || text[token.Index] == '\'')
            {
                continue;
            }

            var full = char.ToUpperInvariant(text[token.Index]) == 'U';
            var start = full ? token.Index : Shorthand(text, token.Index);
            if (start < 0)
            {
                continue;
            }

            var open = token.Index + token.Length;
            var close = SqlNesting.Close(text, open);
            var operand = full ? text[open..close].Trim() : text[token.Index..(close + 1)];
            var fields = Expand(operand) ?? throw new FormatException("UNPACK requires COLUMNS.");
            builder ??= new();
            _ = builder.Append(text, offset, start - offset);
            _ = builder.AppendJoin(',', fields.ConvertAll(static field => field.Value));
            offset = close + 1;
        }

        return builder is null ? text : builder.Append(text.AsSpan(offset)).ToString();
    }

    /// <summary>Pairs all occurrences of an identical selector by field.</summary>
    /// <param name="text">One scalar or predicate expression.</param>
    /// <returns>Substitutions, or null if no selector occurs.</returns>
    /// <exception cref="FormatException">Incompatible selectors.</exception>
    private List<SqlField>? Expand(string text)
    {
        string? selector = null;
        List<SqlField>? fields = null;
        var offset = 0;
        foreach (var token in Calls.EnumerateMatches(text))
        {
            if (token.Index < offset || text[token.Index] == '\'')
            {
                continue;
            }

            var open = token.Index + token.Length;
            var close = SqlNesting.Close(text, open);
            var current = text[open..close].Trim();
            if (selector is not null && current != selector)
            {
                throw new FormatException("Use the same COLUMNS selector throughout one expression.");
            }

            selector = current;
            fields ??= Schema.Select(current);
            Substitute(fields, text[offset..token.Index], offset == 0);
            offset = close + 1;
        }

        if (fields is not null && offset < text.Length)
        {
            for (var i = 0; i < fields.Count; i++)
            {
                var field = fields[i];
                fields[i] = field with { Value = string.Concat(field.Value, text.AsSpan(offset)) };
            }
        }

        return fields;
    }
}
