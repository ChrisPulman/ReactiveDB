// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves column selections once against an ordered input schema.</summary>
/// <param name="Visible">Visible input names in wildcard order.</param>
/// <param name="All">All available bindings, including source qualifiers.</param>
/// <param name="Joined">Whether visible names include join qualifiers.</param>
internal readonly record struct SqlStar(IEnumerable<string> Visible, IEnumerable<string> All, bool Joined = false)
{
    /// <summary>Start of a wildcard projection.</summary>
    private static readonly Regex Star = new(
        @"\A(?<prefix>\w+\.)?\*",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Start of a column modifier.</summary>
    private static readonly Regex Modifier = new(
        @"\A(?<kind>EXCLUDE|EXCEPT|REPLACE|RENAME)\b\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Single unparenthesized exclusion or rename.</summary>
    private static readonly Regex Single = new(
        @"\A\w+(?:\.\w+)?(?:\s+AS\s+\w+)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Selector predicate over column names and optional one-based indexes.</summary>
    private static readonly Regex Lambda = new(
        @"\A(?:lambda\s+(?<name>\w+)(?:\s*,\s*(?<index>\w+))?\s*:|(?<name>\w+)\s*->)\s*(?<body>[\s\S]+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Applies modifiers from left to right.</summary>
    /// <param name="fields">Current fields.</param>
    /// <param name="text">Remaining clauses.</param>
    internal static void Modify(List<SqlField> fields, string text)
    {
        while (text.Length > 0)
        {
            var modifier = Modifier.Match(text);
            if (!modifier.Success)
            {
                SqlColumnPattern.Filter(fields, text);
                return;
            }

            var kind = modifier.Groups["kind"].Value.ToUpperInvariant();
            text = text[modifier.Length..];
            var items = ReadItems(ref text);
            foreach (var item in items)
            {
                Apply(fields, kind, item);
            }
        }
    }

    /// <summary>Expands a star or COLUMNS selector.</summary>
    /// <param name="selector">Selection within the current schema.</param>
    /// <returns>Selected expressions.</returns>
    /// <exception cref="FormatException">No matching columns.</exception>
    internal List<SqlField> Select(string selector)
    {
        var star = Star.Match(selector);
        var fields = Collect(star.Groups["prefix"].Value);
        if (star.Success)
        {
            Modify(fields, selector[star.Length..].TrimStart());
        }
        else
        {
            fields = SelectNames(fields, selector);
        }

        return fields.Count != 0 ? fields : throw new FormatException("No columns matched the selector.");
    }

    /// <summary>Resolves a quoted name list, pattern or predicate.</summary>
    /// <param name="fields">Visible schema.</param>
    /// <param name="selector">Column expression.</param>
    /// <returns>Selected fields.</returns>
    /// <exception cref="FormatException">Unsupported expression.</exception>
    private static List<SqlField> SelectNames(List<SqlField> fields, string selector)
    {
        if (selector.StartsWith('[') && selector.EndsWith(']'))
        {
            var ordered = new List<SqlField>();
            foreach (var item in SqlGrammar.Split(selector[1..^1]))
            {
                ordered.Add(fields[Find(fields, Literal(item))]);
            }

            return ordered;
        }

        if (selector.StartsWith('\''))
        {
            SqlColumnPattern.Apply(fields, new(Literal(selector), false, false), false);
            return fields;
        }

        var lambda = Lambda.Match(selector);
        if (!lambda.Success)
        {
            throw new FormatException("Expected a star, name list, pattern or lambda inside COLUMNS.");
        }

        var columns = new Dictionary<string, Func<int, object?>>(StringComparer.OrdinalIgnoreCase);
        columns.Add(lambda.Groups["name"].Value, index => fields[index].Label);
        if (lambda.Groups["index"].Success)
        {
            columns.Add(lambda.Groups["index"].Value, static index => index + 1);
        }

        var test = new SqlPredicate<int>(lambda.Groups["body"].Value, columns, SqlComparison.Values).Bind();
        var result = new List<SqlField>();
        for (var i = 0; i < fields.Count; i++)
        {
            if (test(i) == true)
            {
                result.Add(fields[i]);
            }
        }

        return result;
    }

    /// <summary>Reads a quoted SQL string.</summary>
    /// <param name="text">Value token.</param>
    /// <returns>Unescaped value.</returns>
    /// <exception cref="FormatException">Missing string literal.</exception>
    private static string Literal(string text) =>
        text.StartsWith('\'') && SqlGrammar.ScalarLiteral.IsMatch(text) ? (string)SqlConstants.ConvertLiteral(text)! : throw new FormatException("Expected a quoted column name.");

    /// <summary>Reads a balanced field list or a single name.</summary>
    /// <param name="text">Operand and remaining clauses.</param>
    /// <returns>Modifier operands.</returns>
    /// <exception cref="FormatException">Missing argument.</exception>
    private static string[] ReadItems(ref string text)
    {
        if (text.StartsWith('('))
        {
            var close = SqlNesting.Close(text, 1);
            var items = SqlGrammar.Split(text[1..close]);
            text = text[(close + 1)..].TrimStart();
            return items;
        }

        var single = Single.Match(text);
        if (!single.Success)
        {
            throw new FormatException("Expected column names after wildcard modifier.");
        }

        text = text[single.Length..].TrimStart();
        return [single.Value];
    }

    /// <summary>Edits the appropriate output slot.</summary>
    /// <param name="fields">Selected fields.</param>
    /// <param name="kind">Modifier keyword.</param>
    /// <param name="item">Column or alias.</param>
    /// <exception cref="ArgumentException">Unknown exclusion.</exception>
    /// <exception cref="FormatException">Missing alias.</exception>
    private static void Apply(List<SqlField> fields, string kind, string item)
    {
        if (kind is "EXCLUDE" or "EXCEPT")
        {
            if (fields.RemoveAll(field => field.Matches(item)) == 0)
            {
                throw new ArgumentException($"Unknown excluded column '{SqlQuotedNames.Decode(item)}'.", nameof(item));
            }

            return;
        }

        var alias = SqlGrammar.ColumnAlias.Match(item);
        if (!alias.Success)
        {
            throw new FormatException("REPLACE and RENAME require an AS alias.");
        }

        var input = alias.Groups["input"].Value;
        var output = SqlIdentifier.Decode(alias.Groups["output"].Value);
        var rename = kind == "RENAME";
        var index = Find(fields, rename ? SqlIdentifier.Decode(input) : output);
        var current = fields[index];
        fields[index] = rename ? current with { Name = output } : current with { Value = input };
    }

    /// <summary>Resolves one unambiguous field.</summary>
    /// <param name="fields">Available columns.</param>
    /// <param name="name">Column reference.</param>
    /// <returns>Selected index.</returns>
    /// <exception cref="ArgumentException">Missing or ambiguous field.</exception>
    private static int Find(List<SqlField> fields, string name)
    {
        var index = -1;
        for (var i = 0; i < fields.Count; i++)
        {
            if (!fields[i].Matches(name))
            {
                continue;
            }

            if (index >= 0)
            {
                throw new ArgumentException($"Ambiguous column '{SqlQuotedNames.Decode(name)}'.", nameof(name));
            }

            index = i;
        }

        return index >= 0 ? index : throw new ArgumentException($"Unknown field '{SqlQuotedNames.Decode(name)}'.", nameof(name));
    }

    /// <summary>Collects only visible names or one qualified source.</summary>
    /// <param name="prefix">Source qualifier including the period.</param>
    /// <returns>Original fields.</returns>
    private List<SqlField> Collect(string prefix)
    {
        var fields = new List<SqlField>();
        foreach (var name in prefix.Length == 0 ? Visible : All)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                fields.Add(Joined || prefix.Length != 0 ? SqlField.From(name) : new(name, name, name));
            }
        }

        return fields;
    }
}
