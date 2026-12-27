// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Splits a WHERE clause into top-level conjuncts that an index may narrow without changing results or errors.</summary>
internal static class SqlPredicateTerms
{
    /// <summary>Capture naming the constrained column.</summary>
    private const string ColumnGroup = "column";

    /// <summary>Capture of a constant.</summary>
    private const string LiteralGroup = "literal";

    /// <summary>Regex group of a table qualifier.</summary>
    private const string QualifierGroup = "qualifier";

    /// <summary>Column compared with a constant.</summary>
    private static readonly Regex Comparison = new(
        @"\A\s*(?:(?<qualifier>\w+)\.)?(?<column>\w+)\s*(?<operator><>|!=|<=|>=|<|>|=)\s*(?<literal>'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Exact equality of a supported text transformation and a quoted string.</summary>
    private static readonly Regex TextComparison = new(
        @"\A" + SqlIndexText.Pattern + @"\s*=\s*(?<literal>'(?:[^']|'')*')\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Equality with an explicit collation on either operand.</summary>
    private static readonly Regex CollatedComparison = new(
        @"\A(?:(?<qualifier>\w+)\.)?(?<column>\w+)(?:\s+COLLATE\s+(?<collation>\w+(?:\.\w+)*)\s*=\s*(?<literal>'(?:[^']|'')*')|\s*=\s*(?<literal>'(?:[^']|'')*')\s+COLLATE\s+(?<collation>\w+(?:\.\w+)*))\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Column null test.</summary>
    private static readonly Regex NullTest = new(
        @"\A\s*(?:(?<qualifier>\w+)\.)?(?<column>\w+)\s+IS\s+(?<not>NOT\s+)?NULL\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Column constant-list membership.</summary>
    private static readonly Regex ListPredicate = new(
        @"\A\s*(?:(?<qualifier>\w+)\.)?(?<column>\w+)\s+IN\s*\(\s*(?<list>(?:(?:'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL)\s*,\s*)*(?:'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL))\s*\)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>One list constant.</summary>
    private static readonly Regex ListLiteral = new(
        @"'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|TRUE|FALSE|NULL",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes a predicate made only of failure-free column conjuncts.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="text">WHERE clause.</param>
    /// <returns>Terms in source order, or null when any conjunct is unrecognized or the clause is not a pure conjunction.</returns>
    internal static SqlPredicateTerm[]? Bind(SqlLayout layout, string source, string text)
    {
        if (Split(text) is not { } parts)
        {
            return null;
        }

        var terms = new SqlPredicateTerm[parts.Count];
        for (var index = 0; index < terms.Length; index++)
        {
            if (Classify(layout, source, parts[index]) is not { } term)
            {
                return null;
            }

            terms[index] = term;
        }

        return terms;
    }

    /// <summary>Splits on top-level AND outside literals and parentheses.</summary>
    /// <param name="text">WHERE clause.</param>
    /// <returns>Conjunct texts, or null when a top-level OR, BETWEEN or CASE makes AND ambiguous.</returns>
    internal static List<string>? Split(string text)
    {
        List<string> parts = [];
        var depth = 0;
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (current is '\'' or '"')
            {
                index = Close(text, index);
                continue;
            }

            depth += current switch
            {
                '(' => 1,
                ')' => -1,
                _ => 0,
            };

            // Words are consumed whole, so a letter here starts a word unless an underscore or digit led it.
            // Such a misread fragment cannot classify as a recognized conjunct, so it only disables index use.
            if (depth != 0 || !char.IsLetter(current))
            {
                continue;
            }

            var end = WordEnd(text, index);
            var separator = Separator(text.AsSpan(index, end - index));
            if (separator < 0)
            {
                return null;
            }

            if (separator > 0)
            {
                parts.Add(text[start..index]);
                start = end;
            }

            index = end - 1;
        }

        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Names the comparison of a collated index.</summary>
    /// <param name="collation">Comparison policy.</param>
    /// <returns>Function key that no index function uses.</returns>
    internal static string Collated(SqlCollation collation) => $"COLLATE {collation.Name}";

    /// <summary>Classifies a top-level keyword.</summary>
    /// <param name="word">Word outside literals and parentheses.</param>
    /// <returns>One for AND, minus one for a keyword that makes AND ambiguous, otherwise zero.</returns>
    private static int Separator(ReadOnlySpan<char> word)
    {
        if (word.Equals("AND", StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        return word.Equals("OR", StringComparison.OrdinalIgnoreCase)
            || word.Equals("BETWEEN", StringComparison.OrdinalIgnoreCase)
            || word.Equals("CASE", StringComparison.OrdinalIgnoreCase) ? -1 : 0;
    }

    /// <summary>Finds the end of a quoted literal or identifier, honoring doubled quotes.</summary>
    /// <param name="text">Clause text.</param>
    /// <param name="open">Opening quote position.</param>
    /// <returns>Closing quote position, or the final position for an unterminated quote.</returns>
    private static int Close(string text, int open)
    {
        var quote = text[open];
        var index = open + 1;
        while (index < text.Length)
        {
            if (text[index] == quote)
            {
                if (index + 1 == text.Length || text[index + 1] != quote)
                {
                    return index;
                }

                index++;
            }

            index++;
        }

        return index;
    }

    /// <summary>Finds the end of the word starting at a position.</summary>
    /// <param name="text">Clause text.</param>
    /// <param name="start">First letter.</param>
    /// <returns>Position after the word.</returns>
    private static int WordEnd(string text, int start)
    {
        var end = start;
        while (end < text.Length && IsWord(text[end]))
        {
            end++;
        }

        return end;
    }

    /// <summary>Checks identifier characters.</summary>
    /// <param name="value">Character.</param>
    /// <returns>Whether the character continues a word.</returns>
    private static bool IsWord(char value) => char.IsLetterOrDigit(value) || value == '_';

    /// <summary>Recognizes one conjunct whose evaluation is total for every stored row.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="text">Conjunct.</param>
    /// <returns>Recognized term or null.</returns>
    private static SqlPredicateTerm? Classify(SqlLayout layout, string source, string text)
    {
        var trimmed = text.Trim();
        var match = Comparison.Match(trimmed);
        if (match.Success)
        {
            return Compare(layout, Offset(layout, source, match), trimmed, match);
        }

        match = TextComparison.Match(trimmed);
        if (match.Success)
        {
            return TextEquality(layout, trimmed, match);
        }

        match = CollatedComparison.Match(trimmed);
        if (match.Success)
        {
            return CollatedEquality(layout, Offset(layout, source, match), trimmed, match);
        }

        match = NullTest.Match(trimmed);
        if (match.Success)
        {
            var offset = Offset(layout, source, match);
            return offset < 0 ? null : new(trimmed, match.Groups["not"].Success ? SqlPredicateKind.IsNotNull : SqlPredicateKind.IsNull, offset);
        }

        match = ListPredicate.Match(trimmed);
        if (!match.Success)
        {
            return null;
        }

        var column = Offset(layout, source, match);
        return column >= 0 && Keys(layout.Columns[column], match.Groups["list"].Value) is { } keys ? new(trimmed, SqlPredicateKind.List, column, Keys: keys) : null;
    }

    /// <summary>Resolves a column whose qualifier, if any, names the scanned table.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="match">Column captures.</param>
    /// <returns>Column position, or a negative number for a struct field, an outer column or an unknown name.</returns>
    private static int Offset(SqlLayout layout, string source, Match match)
    {
        var qualifier = match.Groups[QualifierGroup];
        return qualifier.Success && !qualifier.Value.Equals(source, StringComparison.OrdinalIgnoreCase)
            ? -1
            : layout.Selectors.IndexOf(match.Groups[ColumnGroup].Value);
    }

    /// <summary>Recognizes an equality that a collated index can answer.</summary>
    /// <param name="layout">Source columns.</param>
    /// <param name="offset">Column position, or a negative number.</param>
    /// <param name="text">Predicate text.</param>
    /// <param name="match">Collation and literal captures.</param>
    /// <returns>Bound comparison, or null for an incompatible input or an invalid collation that the filter reports.</returns>
    private static SqlPredicateTerm? CollatedEquality(SqlLayout layout, int offset, string text, Match match)
    {
        if (offset < 0 || !layout.Columns[offset].Stores("VARCHAR"))
        {
            return null;
        }

        var function = Collated(SqlCollation.Parse(match.Groups["collation"].Value));
        return new(text, SqlPredicateKind.Equality, offset, SqlConstants.ConvertLiteral(match.Groups[LiteralGroup].ValueSpan), Function: function);
    }

    /// <summary>Recognizes exact text transformations without introducing storage coercions.</summary>
    /// <param name="layout">Source columns.</param>
    /// <param name="text">Predicate text.</param>
    /// <param name="match">Function and literal captures.</param>
    /// <returns>Bound comparison or null for an incompatible input.</returns>
    private static SqlPredicateTerm? TextEquality(SqlLayout layout, string text, Match match)
    {
        var offset = layout.Selectors.IndexOf(match.Groups["operand"].Value);
        if (offset < 0 || !layout.Columns[offset].Stores("VARCHAR"))
        {
            return null;
        }

        var key = SqlConstants.ConvertLiteral(match.Groups[LiteralGroup].ValueSpan);
        return new(text, SqlPredicateKind.Equality, offset, key, Function: match.Groups["function"].Value.ToUpperInvariant());
    }

    /// <summary>Recognizes a comparison with a constant the column can represent exactly.</summary>
    /// <param name="layout">Table columns.</param>
    /// <param name="offset">Column position, or a negative number.</param>
    /// <param name="text">Conjunct.</param>
    /// <param name="match">Comparison syntax.</param>
    /// <returns>Recognized term or null.</returns>
    private static SqlPredicateTerm? Compare(SqlLayout layout, int offset, string text, Match match)
    {
        if (offset < 0 || layout.Columns[offset].Probe(SqlConstants.ConvertLiteral(match.Groups[LiteralGroup].ValueSpan)!) is not { } key)
        {
            return null;
        }

        return match.Groups["operator"].ValueSpan is "="
            ? new(text, SqlPredicateKind.Equality, offset, key)
            : new(text, SqlPredicateKind.Comparison, offset);
    }

    /// <summary>Converts non-null list constants to typed keys.</summary>
    /// <param name="column">Probed column.</param>
    /// <param name="text">Constant list.</param>
    /// <returns>Distinct keys, or null when any constant is incompatible.</returns>
    private static HashSet<object>? Keys(SqlColumn column, string text)
    {
        var keys = new HashSet<object>();
        var literals = ListLiteral.Matches(text);
        for (var index = 0; index < literals.Count; index++)
        {
            if (SqlConstants.ConvertLiteral(literals[index].ValueSpan) is not { } constant)
            {
                continue;
            }

            if (column.Probe(constant) is not { } key)
            {
                return null;
            }

            _ = keys.Add(key);
        }

        return keys;
    }
}
