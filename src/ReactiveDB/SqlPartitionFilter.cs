// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Selects the files whose partition values prove that no row can pass the WHERE clause.</summary>
internal sealed class SqlPartitionFilter
{
    /// <summary>Tokens from the FROM keyword to the word after the first source.</summary>
    private const int AliasOffset = 2;

    /// <summary>Set operations, samples and reshapes that see rows before or outside the WHERE clause.</summary>
    private static readonly FrozenSet<string> Unsupported = FrozenSet.ToFrozenSet(
        ["UNION", "INTERSECT", "EXCEPT", "SAMPLE", "TABLESAMPLE", "ORDINALITY", "PIVOT", "PIVOT_WIDER", "UNPIVOT"],
        StringComparer.Ordinal);

    /// <summary>Joins that can return a row because a file row is missing.</summary>
    private static readonly FrozenSet<string> Dependent = FrozenSet.ToFrozenSet(["RIGHT", "FULL", "ASOF", "POSITIONAL", "NATURAL"], StringComparer.Ordinal);

    /// <summary>Joins that filter or extend each row of the first source independently.</summary>
    private static readonly FrozenSet<string> Preserving = FrozenSet.ToFrozenSet(["LEFT", "SEMI", "ANTI"], StringComparer.Ordinal);

    /// <summary>Separators between two sources.</summary>
    private static readonly FrozenSet<string> Joins = FrozenSet.ToFrozenSet(["JOIN", ","], StringComparer.Ordinal);

    /// <summary>Words that end the WHERE clause.</summary>
    private static readonly FrozenSet<string> Ends = FrozenSet.ToFrozenSet(
        ["GROUP", "HAVING", "WINDOW", "QUALIFY", "ORDER", "LIMIT", "OFFSET", "FETCH", ";"],
        StringComparer.Ordinal);

    /// <summary>Statement text.</summary>
    private readonly string _sql;

    /// <summary>Statement tokens followed by the end marker.</summary>
    private readonly List<SqlToken> _tokens;

    /// <summary>Name that qualifies the columns of the file source.</summary>
    private readonly string _alias;

    /// <summary>Whether another source can own an unqualified name.</summary>
    private readonly bool _joined;

    /// <summary>First token and end of the WHERE clause.</summary>
    private readonly (int Start, int End) _condition;

    /// <summary>Initializes a new instance of the <see cref="SqlPartitionFilter"/> class.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <param name="alias">Source qualifier.</param>
    /// <param name="joined">Whether the statement has more than one source.</param>
    /// <param name="condition">WHERE clause range.</param>
    private SqlPartitionFilter(string sql, List<SqlToken> tokens, string alias, bool joined, (int Start, int End) condition)
    {
        _sql = sql;
        _tokens = tokens;
        _alias = alias;
        _joined = joined;
        _condition = condition;
    }

    /// <summary>Finds the WHERE clause that filters every row of a file source.</summary>
    /// <param name="sql">Statement after macro expansion, with a private name for the file source.</param>
    /// <param name="source">Private source name.</param>
    /// <returns>The filter, or null when the statement shape does not permit skipping files.</returns>
    internal static SqlPartitionFilter? Create(string sql, string source)
    {
        var tokens = SqlTokens.Tokenize(sql);
        var words = OuterWords(sql, tokens);
        var from = Array.IndexOf(words, "FROM");
        var where = Array.IndexOf(words, "WHERE", from + 1);
        if (words[0] != "SELECT" || where < 0 || Array.Exists(words, Unsupported.Contains))
        {
            return null;
        }

        var sources = words[(from + 1)..where];
        var position = Array.IndexOf(sources, source.ToUpperInvariant());
        if (position < 0 || !IsIndependent(sources, position))
        {
            return null;
        }

        var alias = from + position + AliasOffset;
        if (words[alias] == "AS")
        {
            alias++;
        }

        if (tokens[alias].Kind != SqlTokenKind.Word || tokens[alias + 1].Kind == SqlTokenKind.Open)
        {
            // A column list renames the partition columns.
            return null;
        }

        var end = Array.FindIndex(words, where, Ends.Contains);
        return new(sql, tokens, SqlTokens.Text(sql, tokens[alias]), Array.Exists(sources, Joins.Contains), (where + 1, end < 0 ? tokens.Count - 1 : end));
    }

    /// <summary>Decides which files can be skipped.</summary>
    /// <param name="files">Partition values of each file.</param>
    /// <param name="types">Declared partition types.</param>
    /// <returns>Whether each file cannot contribute a row.</returns>
    internal bool[] Skip(Row[] files, Dictionary<string, SqlColumn>? types)
    {
        var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in files[0].Keys)
        {
            // Another file can store this name as an ordinary column.
            if (!Array.TrueForAll(files, file => file.ContainsKey(name)))
            {
                continue;
            }

            var read = SqlDeclaredReader<Row>.Bind(row => row[name], SqlFilePartitions.Declaration(name, types));
            columns[$"{_alias}.{name}"] = read;
            if (!_joined)
            {
                columns[name] = read;
            }
        }

        var test = new SqlPartitionPredicate(_sql, _tokens, columns).Bind(_condition.Start, _condition.End);
        return Array.ConvertAll(files, file => (test(file) & SqlPartitionPredicate.Truth.True) == 0);
    }

    /// <summary>Checks that a missing file row cannot change another result row.</summary>
    /// <param name="sources">Words of the FROM clause.</param>
    /// <param name="position">File source position.</param>
    /// <returns>Whether each joined row depends on one row of the file source.</returns>
    private static bool IsIndependent(string[] sources, int position) =>
        !Array.Exists(sources, Dependent.Contains) && (position == 0 || !Array.Exists(sources, Preserving.Contains));

    /// <summary>Reads the words outside parentheses and lists.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="tokens">Statement tokens.</param>
    /// <returns>Upper-case words, commas and semicolons by token position. Other positions are empty.</returns>
    private static string[] OuterWords(string sql, List<SqlToken> tokens)
    {
        var words = new string[tokens.Count];
        var depth = 0;
        for (var index = 0; index < words.Length; index++)
        {
            var token = tokens[index];
            depth += SqlPartitionPredicate.Nesting(sql, token);
            words[index] = depth == 0 && token.Kind is SqlTokenKind.Word or SqlTokenKind.Comma or SqlTokenKind.Other ? SqlTokens.Upper(sql, token) : string.Empty;
        }

        return words;
    }
}
