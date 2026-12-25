// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the column attributes and options of a CREATE TABLE statement that a table model does not hold. SQLite and SQL Server need it, whose brackets always hold a name.</summary>
internal sealed class SqlDefinition
{
    /// <summary>Words that start a table constraint instead of a column.</summary>
    private static readonly HashSet<string> ConstraintWords = new(
        ["CONSTRAINT", "PRIMARY", "UNIQUE", "CHECK", "FOREIGN", "KEY", "INDEX", "FULLTEXT", "SPATIAL", "EXCLUDE", "PERIOD"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Parts of each column definition, with every parenthesized group as one part.</summary>
#if NET11_0_OR_GREATER
    private readonly Dictionary<string, List<string>> _columns = [with(StringComparer.OrdinalIgnoreCase)];
#else
    private readonly Dictionary<string, List<string>> _columns = new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Parts after the closing parenthesis.</summary>
    private readonly List<string> _options = [];

    /// <summary>Number of times each unquoted word occurs.</summary>
#if NET11_0_OR_GREATER
    private readonly Dictionary<string, int> _words = [with(StringComparer.OrdinalIgnoreCase)];
#else
    private readonly Dictionary<string, int> _words = new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Initializes a new instance of the <see cref="SqlDefinition"/> class.</summary>
    /// <param name="sql">CREATE TABLE statement, or null.</param>
    internal SqlDefinition(string? sql)
    {
        var tokens = new SqlTokens(sql) { HasLists = false };
        while (tokens.MoveNext() && !(tokens.Depth == 0 && tokens.Is("(")))
        {
            CountWord(ref tokens);
        }

        var hasItem = true;
        while (hasItem)
        {
            hasItem = ReadItem(ref tokens, sql);
        }

        while (tokens.MoveNext())
        {
            CountWord(ref tokens);
            _options.Add(tokens.Current.ToString());
        }
    }

    /// <summary>Reports whether a column definition contains a word.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="word">Word.</param>
    /// <returns>Whether it is present.</returns>
    internal bool Has(string column, string word) => After(column, word) is not null;

    /// <summary>Reads the part after consecutive words of a column definition.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="words">Words separated by spaces.</param>
    /// <returns>The next part, an empty string at the end of the definition, or null when the words are absent.</returns>
    internal string? After(string column, string words)
    {
        if (!_columns.TryGetValue(column, out var parts))
        {
            return null;
        }

        var expected = words.Split(' ');
        for (var index = 0; index <= parts.Count - expected.Length; index++)
        {
            if (SqlList.Same(parts.GetRange(index, expected.Length), expected, StringComparer.OrdinalIgnoreCase))
            {
                return Value(parts, index + expected.Length);
            }
        }

        return null;
    }

    /// <summary>Reports whether the table options contain a word.</summary>
    /// <param name="word">Word.</param>
    /// <returns>Whether it is present.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool HasOption(string word) => SqlList.Contains(_options, word, StringComparer.OrdinalIgnoreCase);

    /// <summary>Counts an unquoted word in the complete statement.</summary>
    /// <param name="word">Word.</param>
    /// <returns>The number of occurrences.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Count(string word) => _words.GetValueOrDefault(word);

    /// <summary>Reads one part together with its arguments.</summary>
    /// <param name="parts">Parts of a column definition.</param>
    /// <param name="index">Position.</param>
    /// <returns>The part, or an empty string at the end.</returns>
    private static string Value(List<string> parts, int index)
    {
        if (index == parts.Count)
        {
            return string.Empty;
        }

        var hasArguments = index + 1 < parts.Count && parts[index + 1].StartsWith('(');
        return hasArguments ? parts[index] + parts[index + 1] : parts[index];
    }

    /// <summary>Reads one column or table constraint.</summary>
    /// <param name="tokens">Definition, positioned before the item.</param>
    /// <param name="sql">Source text.</param>
    /// <returns>Whether another item follows.</returns>
    private bool ReadItem(ref SqlTokens tokens, string? sql)
    {
        if (!tokens.MoveNext())
        {
            return false;
        }

        CountWord(ref tokens);
        var parts = new List<string>();
        if (tokens.Kind is not SqlTokenKind.Word || !ConstraintWords.Contains(tokens.Name))
        {
            _columns[tokens.Name] = parts;
        }

        while (tokens.MoveNext() && tokens.Depth != 0 && !(tokens.Depth == 1 && tokens.Is(",")))
        {
            parts.Add(ReadPart(ref tokens, sql));
        }

        return tokens.Is(",");
    }

    /// <summary>Reads one part, or a complete parenthesized group.</summary>
    /// <param name="tokens">Definition, positioned on the part.</param>
    /// <param name="sql">Source text.</param>
    /// <returns>The text of the part.</returns>
    private string ReadPart(ref SqlTokens tokens, string? sql)
    {
        CountWord(ref tokens);
        if (!tokens.Is("("))
        {
            return tokens.Current.ToString();
        }

        var (start, depth) = (tokens.Start, tokens.Depth);
        while (tokens.MoveNext() && tokens.Depth != depth)
        {
            CountWord(ref tokens);
        }

        return sql![start..tokens.End];
    }

    /// <summary>Counts the current part when it is an unquoted word.</summary>
    /// <param name="tokens">Definition.</param>
    private void CountWord(ref SqlTokens tokens)
    {
        if (tokens.Kind is SqlTokenKind.Word)
        {
            _words[tokens.Name] = Count(tokens.Name) + 1;
        }
    }
}
