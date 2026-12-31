// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Shared SELECT syntax for catalog and stream queries.</summary>
internal static class SqlGrammar
{
    /// <summary>Binding strength of bitwise and shift operators.</summary>
    internal const int Bitwise = 2;

    /// <summary>Binding strength of addition and subtraction.</summary>
    internal const int Additive = Bitwise + 1;

    /// <summary>Binding strength of products, quotients and remainders.</summary>
    internal const int Multiplicative = Additive + 1;

    /// <summary>Binding strength of exponentiation.</summary>
    internal const int Exponentiation = Multiplicative + 1;

    /// <summary>Supported functions shared by the projection detector and aggregate binder.</summary>
    internal const string ReductionNames = "variant_group_array|variant_group_object|"
        + "json_group_structure|json_group_array|json_group_object|histogram_exact|histogram|approx_top_k|approx_count_distinct|"
        + "decimal_average|entropy|fsum|sumkahan|kahan_sum|favg|geomean|geometric_mean|countif|count_if|count|sum|sum_no_overflow|"
        + "avg|mean|product|min|max|median|mad|mode|first|arbitrary|last|any_value|"
        + "lttb|list|array_agg|bool_and|bool_or|bitstring_agg|bit_and|bit_or|bit_xor|string_agg|group_concat|listagg";

    /// <summary>Extracts a JSON value by path.</summary>
    internal const string JsonArrow = "->";

    /// <summary>Extracts a JSON value as text.</summary>
    internal const string TextArrow = "->>";

    /// <summary>Precedence of JSON extraction, the lowest of all scalar operators.</summary>
    internal const int Extraction = 0;

    /// <summary>All reductions, including sample and population statistics.</summary>
    internal const string AggregateNames = $"{ReductionNames}|var_pop|variance_pop|var_samp|var_sample|variance|stddev_pop|stddev_samp|stddev|sem|"
        + $"{SqlPairedStats.Names}|{SqlArgExtrema.Names}|quantile|"
        + "approx_quantile|reservoir_quantile|quantile_cont|quantile_disc|skewness|kurtosis|kurtosis_pop";

    /// <summary>Aggregate identifiers recognized in group filters.</summary>
    internal static readonly FrozenSet<string> Reductions = AggregateNames.Split('|').ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tokens that end a Boolean factor without a binary operator.</summary>
    internal static readonly FrozenSet<string> PredicateEnds = new[] { string.Empty, ")", ",", "AND", "OR", "AS", "THEN", "WHEN", "ELSE", "END" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Operators that can follow a projected scalar.</summary>
    internal static readonly FrozenSet<string> PredicateKeywords = new[]
    {
        "IS", "NOT", "AND", "OR", "LIKE", "GLOB", "~~~", "~~", "!~~", "~~*", "!~~*", "~", "!~", "^@", "ILIKE", "SIMILAR", "IN", "BETWEEN",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Maps comparison symbols to predicates on the sign of a comparison.</summary>
    internal static readonly FrozenDictionary<string, Func<int, bool>> Operators = new Dictionary<string, Func<int, bool>>(StringComparer.Ordinal)
    {
        ["="] = static order => order == 0,
        ["!="] = static order => order != 0,
        ["<>"] = static order => order != 0,
        [">"] = static order => order > 0,
        ["<"] = static order => order < 0,
        [">="] = static order => order >= 0,
        ["<="] = static order => order <= 0,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Scalar operators in increasing precedence order.</summary>
    internal static readonly FrozenDictionary<string, int> Precedence = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [JsonArrow] = Extraction,
        [TextArrow] = Extraction,
        ["||"] = 1,
        ["<->"] = 1,
        ["<=>"] = 1,
        ["&&"] = 1,
        ["@>"] = 1,
        ["<@"] = 1,
        ["&"] = Bitwise,
        ["|"] = Bitwise,
        ["<<"] = Bitwise,
        [">>"] = Bitwise,
        ["+"] = Additive,
        ["-"] = Additive,
        ["*"] = Multiplicative,
        ["/"] = Multiplicative,
        ["//"] = Multiplicative,
        ["%"] = Multiplicative,
        ["^"] = Exponentiation,
        ["**"] = Exponentiation,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Recognizes an explicit output alias on a column reference.</summary>
    internal static readonly Regex ColumnAlias = new(
        """\A(?<input>[\s\S]+?)\s+AS\s+(?<output>\w+|"(?:[^"]|"")*")\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Order expression with optional direction and null placement.</summary>
    internal static readonly Regex OrderTerm = new(
        @"\A(?<key>[\s\S]+?)(?:\s+(?<direction>ASC|DESC))?(?:\s+NULLS\s+(?<nulls>FIRST|LAST))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Ordered reductions emitted by the expression reader.</summary>
    internal static readonly Regex OrderedCall = new(
        @"\A(?<function>percentile_cont|percentile_disc|mode)\((?<parameter>(?:[^']|'(?:[^']|'')*')*?)\) WITHIN GROUP \(ORDER BY (?<order>[\s\S]+)\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Recognizes single-argument reductions in group expressions.</summary>
    internal static readonly Regex AggregateCall = new(
        @"\A(?<function>" + AggregateNames + @")\s*\(\s*(?:(?<distinct>DISTINCT\s+)|(?<all>ALL\s+))?(?<argument>\S[\s\S]*?)\s*\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Matches a window projection including an optional alias.</summary>
    internal static readonly Regex WindowCall = new(
        """\A(?<function>\w+)\s*\((?<args>(?:[^']|'(?:[^']|'')*')*?)\)(?:\s*FILTER\s*\(\s*(?:WHERE\s+)?(?<predicate>(?:[^']|'(?:[^']|'')*')*?)\))?\s*OVER(?:\s*\((?<spec>[\s\S]*)\)|\s+(?<named>\w+))(?:\s+AS\s+(?:\w+|"(?:[^"]|"")*"))?\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Matches an entire scalar constant.</summary>
    internal static readonly Regex ScalarLiteral = new(
        @"\A(?:\$[1-9]\d*\b|" + SqlStringLiteral.Pattern + @"|(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|NULL|TRUE|FALSE)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Matches a single scalar token, leaving unary signs to the parser.</summary>
    internal static readonly Regex ScalarToken = new(
        """\A(?:"(?:[^"]|"")*"|[$@]\d+\$|\$[1-9]\d*\b|""" + SqlStringLiteral.Pattern
        + """|(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?|\w+(?:\.\w+)*|::|<<|>>|->>|->|<->|<=>|&&|@>|<@|~~~|!~~\*|!~~|~~\*|~~|!~|\*\*|//|\|\||<>|!=|>=|<=|\S)""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Recognizes boundaries following a parenthesized Boolean expression.</summary>
    internal static readonly Regex GroupEnd = new(
        @"\A\s*(?:\z|[),]|(?:AND|OR|AS|THEN|WHEN|ELSE|END)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Bounded, linear-time grammar shared by all row types.</summary>
    internal static readonly Regex Statement = new(
        """\A\s*SELECT\s+(?<unique>DISTINCT\s+)?(?<select>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?)"""
        + @"\s+FROM\s+(?<table>(?:(?:information_schema|recurring)\.)?\w+)(?:\s*\((?<args>" + SourceArguments
        + @")\))?(?:\s+WITH\s+ORDINALITY(?<ordinality>))?(?:\s+(?:AS\s+)?(?<alias>\w+)(?:\s*\(\s*(?<column>\w+(?:\s*,\s*\w+)*)\s*\))?)??"
        + @"(?:\s+TABLESAMPLE\b\s*(?<leftSample>" + SqlSampling.Relation + "))?"
        + @"(?:\s+(?:(?<natural>NATURAL\s+)|(?<asof>ASOF\s+))?(?:(?:(?<kind>INNER|SEMI|ANTI|CROSS|POSITIONAL)|(?<kind>LEFT|RIGHT|FULL)(?:\s+OUTER)?)\s+)?JOIN\s+"
        + @"(?<right>(?:(?:information_schema|recurring)\.)?\w+)"
        + @"(?:\s*\((?<rightArgs>" + SourceArguments
        + @")\))?(?:\s+WITH\s+ORDINALITY(?<rightOrdinality>))?(?:\s+(?:AS\s+)?(?<rightAlias>\w+)(?:\s*\(\s*(?<rightColumn>\w+(?:\s*,\s*\w+)*)\s*\))?)??"
        + @"(?:\s+TABLESAMPLE\b\s*(?<rightSample>" + SqlSampling.Relation + "))?"
        + """(?:\s+USING\s*\(\s*(?<key>\w+(?:\s*,\s*\w+)*)\s*\)|\s+ON\s+(?<condition>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?))?)?"""
        + """(?:\s+WHERE\s+(?<filter>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?))?"""
        + """(?:\s+GROUP\s+BY\s+(?<group>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?))?"""
        + """(?:\s+HAVING\s+(?<having>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?))?"""
        + """(?:\s+WINDOW\s+(?<windows>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?\)))?"""
        + """(?:\s+QUALIFY\s+(?<qualify>(?:[^'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")+?))?"""
        + @"(?:\s+USING\s+SAMPLE\b\s*(?<sample>[\w.,()%\s]+?))?"
        + """(?:\s+ORDER\s+BY\s+(?<order>(?:"(?:[^"]|"")*"|[-\w\s,.+*/%<>=:]|\[[^\[\]"';]*\]|\((?:[^()';]|'(?:[^']|'')*'|\([^()]*\))*\))+?))?"""
        + @"(?:\s+LIMIT\s+(?<limit>ALL|\d+|(?:\d+(?:\.\d*)?|\.\d+)\s*%)(?<approximate>\s+APPROXIMATE)?)?(?:\s+OFFSET\s+(?<offset>\d+)(?:\s+ROWS?)?)?(?:\s+FETCH\s+(?:FIRST|NEXT)\s+(?<fetch>\d+)\s+ROWS?\s+(?<fetchmode>ONLY|WITH\s+TIES))?\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Quoted fields and nested calls in a table argument list.</summary>
    private const string SourceToken = """(?:[^()'";]|'(?:[^']|'')*'|"(?:[^"]|"")*")""";

    /// <summary>Allows nested casts with parameterized declarations in either join input.</summary>
    private const string SourceArguments = "(?:" + SourceToken + @"|\((?:" + SourceToken + @"|\(" + SourceToken + @"*\))*\))*";

    /// <summary>Opening of a DISTINCT ON list.</summary>
    private static readonly Regex DistinctOn = new(
        @"\AON\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Top-level keywords and protected regions.</summary>
    private static readonly Regex Clauses = new(
        """(?:"(?:[^"]|"")*")|'(?:[^']|'')*'|[()]|\b(?:PIVOT_WIDER|PIVOT|UNPIVOT|FROM|ON|INTO|IN|USING|GROUP|ORDER|LIMIT|OFFSET|FOR)\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Ordering keyword outside string constants and nested calls.</summary>
    private static readonly Regex OrderTokens = new(
        """(?:"(?:[^"]|"")*")|'(?:[^']|'')*'|[()]|\bORDER\s+BY\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Prefix of a null-safe comparison immediately before FROM.</summary>
    private static readonly Regex DistinctPrefix = new(
        @"\bIS\s+(?:NOT\s+)?DISTINCT\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Reuses the aggregate registry for allocation-free lookups of function names in projections.</summary>
    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> ReductionLookup = Reductions.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Characters that can begin a quoted region or separate nested SQL fields.</summary>
    private static readonly SearchValues<char> Delimiters = SearchValues.Create("'\"()[]{},");

    /// <summary>Looks for a keyword outside strings and parenthesized expressions.</summary>
    /// <param name="text">SQL fragment.</param>
    /// <param name="keyword">Clause name.</param>
    /// <returns>Token position or minus one.</returns>
    internal static int FindClause(string text, string keyword)
    {
        var depth = 0;
        foreach (var match in Clauses.EnumerateMatches(text))
        {
            switch (text[match.Index])
            {
                case '(':
                {
                    depth++;
                    break;
                }

                case ')':
                {
                    depth--;
                    break;
                }

                default:
                {
                    if (depth == 0 && text.AsSpan(match.Index, match.Length).Equals(keyword, StringComparison.OrdinalIgnoreCase))
                    {
                        return match.Index;
                    }

                    break;
                }
            }
        }

        return -1;
    }

    /// <summary>Identifies the comparison operator preceding a possible source clause.</summary>
    /// <param name="prefix">SQL preceding the possible source clause.</param>
    /// <returns>Whether the clause belongs to a comparison.</returns>
    internal static bool IsDistinctPrefix(ReadOnlySpan<char> prefix)
    {
        prefix = prefix.TrimEnd();
        return prefix.EndsWith("DISTINCT", StringComparison.OrdinalIgnoreCase) && DistinctPrefix.IsMatch(prefix);
    }

    /// <summary>Separates duplicate elimination keys from projected columns.</summary>
    /// <param name="statement">Parsed SELECT.</param>
    /// <param name="distinct">Null for ALL, empty for DISTINCT or explicit ON expressions.</param>
    /// <returns>Projection list.</returns>
    /// <exception cref="FormatException">Missing key or projection.</exception>
    internal static string Projection(Match statement, out string[]? distinct)
    {
        var selected = statement.Groups["select"].Value.Trim();
        distinct = null;
        if (!statement.Groups["unique"].Success)
        {
            return selected;
        }

        distinct = [];
        var header = DistinctOn.Match(selected);
        if (!header.Success)
        {
            return selected;
        }

        var close = SqlNesting.Close(selected, header.Length);
        distinct = Split(selected[header.Length..close]);
        var projection = selected[(close + 1)..].TrimStart();
        if (projection.Length == 0 || Array.Exists(distinct, static key => key.Length == 0))
        {
            throw new FormatException("DISTINCT ON requires keys and a projection.");
        }

        return projection;
    }

    /// <summary>Checks for a reduction anywhere in the expression outside string constants.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Whether a group binding is needed.</returns>
    internal static bool HasReduction(string expression)
    {
        var text = expression.AsSpan();
        while (true)
        {
            var next = text.IndexOfAny('(', '\'', '"');
            if (next < 0)
            {
                return false;
            }

            var marker = text[next];
            var prefix = text[..next];
            text = text[(next + 1)..];
            if (marker != '(')
            {
                // Consecutive escaped quotes end one pair and immediately start the next.
                var end = text.IndexOf(marker);
                text = text[(end + 1)..];
            }
            else if (SqlColumnCalls.IsReductionName(prefix.TrimEnd(), ReductionLookup))
            {
                return true;
            }
        }
    }

    /// <summary>Validates an integer parameter before enumeration.</summary>
    /// <param name="text">Literal.</param>
    /// <param name="minimum">Smallest permitted value.</param>
    /// <returns>Parsed number.</returns>
    /// <exception cref="FormatException">Invalid parameter.</exception>
    internal static int WindowNumber(string text, int minimum) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= minimum
            ? value
            : throw new FormatException("Invalid window function integer parameter.");

    /// <summary>Separates a local order clause from the argument list.</summary>
    /// <param name="arguments">Arguments with the ordering suffix removed on return.</param>
    /// <returns>Sort expressions or null when no clause is present.</returns>
    internal static string? SplitOrdering(ref string arguments)
    {
        var depth = 0;
        foreach (var token in OrderTokens.EnumerateMatches(arguments))
        {
            switch (char.ToUpperInvariant(arguments[token.Index]))
            {
                case '(':
                {
                    depth++;
                    break;
                }

                case ')':
                {
                    depth--;
                    break;
                }

                case 'O' when depth == 0:
                {
                    var order = arguments[(token.Index + token.Length)..].Trim();
                    arguments = arguments[..token.Index].TrimEnd();
                    return order;
                }
            }
        }

        return null;
    }

    /// <summary>Finds the end of a row field without splitting nested expressions or strings.</summary>
    /// <param name="text">Input beginning at a field.</param>
    /// <param name="listDepth">Number of enclosing list literals.</param>
    /// <returns>Offset of the enclosing delimiter or end of input.</returns>
    /// <exception cref="FormatException">List nesting is too deep.</exception>
    internal static int FieldLength(ReadOnlySpan<char> text, int listDepth)
    {
        var depth = 0;
        for (var index = NextDelimiter(text, 0); index < text.Length; index = NextDelimiter(text, index + 1))
        {
            switch (text[index])
            {
                case var opening when "({".Contains(opening):
                {
                    depth++;
                    break;
                }

                case '[':
                {
                    listDepth++;
                    if (listDepth > SqlConstants.MaximumListDepth)
                    {
                        throw new FormatException("List nesting limit exceeded.");
                    }

                    depth++;
                    break;
                }

                case var closing when ")]}".Contains(closing):
                {
                    if (depth == 0)
                    {
                        return index;
                    }

                    depth--;
                    if (text[index] == ']')
                    {
                        listDepth--;
                    }

                    break;
                }

                case ',' when depth == 0:
                {
                    return index;
                }
            }
        }

        return text.Length;
    }

    /// <summary>Separates projections without splitting nested function arguments.</summary>
    /// <param name="text">Select list.</param>
    /// <returns>Expressions in projection order.</returns>
    internal static string[] Split(string text)
    {
        List<string>? fields = null;
        string? first = null;
        var offset = 0;
        var depth = 0;
        for (var index = NextDelimiter(text, 0); index < text.Length; index = NextDelimiter(text, index + 1))
        {
            switch (text[index])
            {
                case var opening when "([{".Contains(opening):
                {
                    depth++;
                    break;
                }

                case var closing when ")]}".Contains(closing):
                {
                    depth--;
                    break;
                }

                case ',' when depth == 0:
                {
                    var field = text.AsSpan(offset, index - offset).Trim().ToString();
                    if (first is null)
                    {
                        first = field;
                    }
                    else
                    {
                        (fields ??= [first]).Add(field);
                    }

                    offset = index + 1;
                    break;
                }
            }
        }

        if (first is null)
        {
            return [text.Trim()];
        }

        var last = text.AsSpan(offset).Trim().ToString();
        if (fields is null)
        {
            return [first, last];
        }

        fields.Add(last);
        return fields.ToArray();
    }

    /// <summary>Parses one statement for either a catalog or an explicit source.</summary>
    /// <param name="sql">SQL input.</param>
    /// <returns>Validated clauses.</returns>
    /// <exception cref="FormatException">Unsupported SQL grammar.</exception>
    internal static Match Parse(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        sql = SqlComments.Normalize(sql);
        var match = Match(sql);
        return match.Success ? match : throw new FormatException("Unsupported SELECT syntax.");
    }

    /// <summary>Matches one statement without the space after it, because .NET 10 loses the clauses of a text that ends with a line break.</summary>
    /// <param name="sql">SQL input without comments.</param>
    /// <returns>The clauses, or a failed match.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Match Match(string sql) => Statement.Match(sql.TrimEnd());

    /// <summary>Finds unquoted punctuation in a single forward scan, including during schema recovery.</summary>
    /// <param name="text">SQL field or expression list.</param>
    /// <param name="start">First unexamined character.</param>
    /// <returns>Absolute punctuation position or the input length.</returns>
    private static int NextDelimiter(ReadOnlySpan<char> text, int start)
    {
        while (start < text.Length)
        {
            var offset = text[start..].IndexOfAny(Delimiters);
            if (offset < 0)
            {
                break;
            }

            var index = start + offset;
            var marker = text[index];
            if (marker is not ('\'' or '"'))
            {
                return index;
            }

            // Doubled quotes close one span and immediately open its continuation.
            // An unmatched quote consumes only itself, leaving syntax checks to the caller.
            start = index + 1;
            var close = text[start..].IndexOf(marker);
            start += close + 1;
        }

        return text.Length;
    }
}
