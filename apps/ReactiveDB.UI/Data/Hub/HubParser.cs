// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Finds the combined tables that a statement reads, and which of their columns it can need.</summary>
internal sealed class HubParser
{
    /// <summary>Tokens of a qualified name before its last part.</summary>
    private const int Qualifier = 2;

    /// <summary>Symbol that selects all columns.</summary>
    private const string Star = "*";

    /// <summary>Symbol between a schema and a name.</summary>
    private const string Dot = ".";

    /// <summary>Symbol between list entries.</summary>
    private const string Comma = ",";

    /// <summary>Word before another name of a relation.</summary>
    private const string As = "AS";

    /// <summary>Words that can follow a relation and are not another name of it.</summary>
    private static readonly FrozenSet<string> Followers = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        ("ON WHERE JOIN LEFT RIGHT INNER FULL CROSS NATURAL ASOF POSITIONAL SEMI ANTI GROUP ORDER HAVING LIMIT OFFSET UNION EXCEPT INTERSECT USING TABLESAMPLE SAMPLE QUALIFY "
        + "WINDOW PIVOT UNPIVOT SET FETCH FOR RETURNING SELECT FROM WHEN AND OR").Split(' '));

    /// <summary>Words that can follow a selected star.</summary>
    private static readonly FrozenSet<string> StarFollowers = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "FROM", "EXCLUDE", "REPLACE");

    /// <summary>Words that can stand before a selected star.</summary>
    private static readonly FrozenSet<string> StarLeaders = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "SELECT", "DISTINCT", "ALL");

    /// <summary>Words that end the conditions of a SELECT.</summary>
    private static readonly FrozenSet<string> Endings =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "GROUP", "HAVING", "ORDER", "LIMIT", "OFFSET", "QUALIFY", "WINDOW", "FETCH", "RETURNING");

    /// <summary>Words that start another SELECT beside the current one.</summary>
    private static readonly FrozenSet<string> Combinations = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "UNION", "INTERSECT", "EXCEPT");

    /// <summary>Words that use columns without naming them.</summary>
    private static readonly FrozenSet<string> Unnamed = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "NATURAL", "COLUMNS", "PIVOT", "UNPIVOT");

    /// <summary>Words that select rows by their position or their neighbors, so that every row counts.</summary>
    private static readonly FrozenSet<string> Positions = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "ASOF", "POSITIONAL", "TABLESAMPLE", "SAMPLE");

    /// <summary>Functions whose arguments contain the word FROM.</summary>
    private static readonly FrozenSet<string> FromFunctions = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "EXTRACT", "TRIM", "SUBSTRING", "OVERLAY");

    /// <summary>Words that start a query where a relation could stand.</summary>
    private static readonly FrozenSet<string> Queries = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "SELECT", "WITH", "VALUES", "FROM", "LATERAL", "ONLY");

    /// <summary>Finds a combined table by name.</summary>
    private readonly Func<string, HubTable?> _find;

    /// <summary>SELECTs around the current token.</summary>
    private readonly Stack<HubScope> _open = new();

    /// <summary>Names that the statement defines itself, with the tokens between which they hide a combined table.</summary>
    private readonly List<(string Name, int From, int Until)> _defined = [];

    /// <summary>Every name in the statement.</summary>
    private readonly HashSet<string> _names = NativeWords.Set();

    /// <summary>Relations of which all columns are selected.</summary>
    private readonly HashSet<string> _starred = NativeWords.Set();

    /// <summary>Places that read combined tables.</summary>
    private readonly List<HubUse> _uses = [];

    /// <summary>Whether columns are used without being named.</summary>
    private bool _usesUnnamed;

    /// <summary>Whether a definition can read itself.</summary>
    private bool _isRecursive;

    /// <summary>Initializes a new instance of the <see cref="HubParser"/> class.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="find">Finds a combined table by name.</param>
    private HubParser(List<StoredToken> tokens, Func<string, HubTable?> find)
    {
        Tokens = tokens;
        _find = find;
    }

    /// <summary>Gets the statement.</summary>
    internal IReadOnlyList<StoredToken> Tokens { get; }

    /// <summary>Gets the places that read combined tables, in order.</summary>
    internal IReadOnlyList<HubUse> Uses => _uses;

    /// <summary>Gets a value indicating whether the result depends on rows that the conditions leave out.</summary>
    internal bool NeedsEveryRow { get; private set; }

    /// <summary>Reads a statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="find">Finds a combined table by name.</param>
    /// <returns>What was found.</returns>
    internal static HubParser Read(string sql, Func<string, HubTable?> find)
    {
        var parser = new HubParser(StoredToken.Read(sql), find);
        parser.FindNames();
        var root = new HubScope(string.Empty) { ExpectsRelation = HubGuard.DescribesRelation(parser.Tokens, out var start) };
        parser._open.Push(root);
        for (var index = start; index < parser.Tokens.Count; index++)
        {
            index = parser.Step(index);
        }

        foreach (var scope in parser._open)
        {
            scope.End(parser.Tokens.Count);
        }

        return parser;
    }

    /// <summary>Selects the columns that a query can need. Columns that it does not need can be included.</summary>
    /// <param name="use">Place that reads a table.</param>
    /// <returns>At least one column.</returns>
    internal IReadOnlyList<HubColumn> Columns(HubUse use)
    {
        var table = use.Table;
        if (_usesUnnamed || !use.Scope.HasSelect || use.Scope.HasStar || _starred.Contains(use.Alias) || IsUsedAlone(use))
        {
            return table.Columns;
        }

        var columns = new List<HubColumn>();
        foreach (var column in table.Columns)
        {
            if (_names.Contains(column.Name))
            {
                columns.Add(column);
            }
        }

        // Counting rows needs a column too.
        return columns.Count == 0 ? [table.Columns[0]] : columns;
    }

    /// <summary>Reports whether a token is a word of a set.</summary>
    /// <param name="token">Token.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether it is one of them.</returns>
    private static bool IsOne(StoredToken token, FrozenSet<string> words) => token.Kind is StoredTokenKind.Word && words.Contains(token.Text);

    /// <summary>Collects the names of the statement, and those that it defines itself.</summary>
    private void FindNames()
    {
        for (var index = 0; index < Tokens.Count; index++)
        {
            var token = Tokens[index];
            if (!token.IsName)
            {
                continue;
            }

            _ = _names.Add(token.Text);
            _usesUnnamed |= IsOne(token, Unnamed);
            _isRecursive |= token.Is("RECURSIVE");
            NeedsEveryRow |= IsOne(token, Positions);
            if (index > 0 && (Tokens[index - 1].Is("WITH") || Tokens[index - 1].Is("RECURSIVE") || Tokens[index - 1].IsSymbol(Comma)) && FindDefinition(index + 1) is { } query)
            {
                // A definition that is not recursive reads the table of the same name.
                _defined.Add((token.Text, _isRecursive ? index : StoredToken.Closing(Tokens, query), EndOfScope(index)));
            }
        }
    }

    /// <summary>Finds the end of the parentheses around a definition.</summary>
    /// <param name="index">Name of the definition.</param>
    /// <returns>Position of the closing parenthesis, or the end of the statement.</returns>
    private int EndOfScope(int index)
    {
        while (index < Tokens.Count && !Tokens[index].IsSymbol(StoredToken.Close))
        {
            index = Tokens[index].IsSymbol(StoredToken.Open) ? StoredToken.Closing(Tokens, index) + 1 : index + 1;
        }

        return index;
    }

    /// <summary>Finds the query in parentheses that defines a name.</summary>
    /// <param name="index">Token after the name.</param>
    /// <returns>Position of the opening parenthesis, or null when the statement does not define the name.</returns>
    private int? FindDefinition(int index)
    {
        if (index < Tokens.Count && Tokens[index].IsSymbol(StoredToken.Open))
        {
            index = StoredToken.Closing(Tokens, index) + 1;
        }

        if (index >= Tokens.Count || !Tokens[index].Is(As))
        {
            return null;
        }

        do
        {
            index++;
        }
        while (index < Tokens.Count && (Tokens[index].Is("NOT") || Tokens[index].Is("MATERIALIZED")));
        return index < Tokens.Count && Tokens[index].IsSymbol(StoredToken.Open) ? index : null;
    }

    /// <summary>Reads one token, or a complete relation.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Last token that was read.</returns>
    private int Step(int index)
    {
        var token = Tokens[index];
        var scope = _open.Peek();
        if (token.Kind is StoredTokenKind.Symbol)
        {
            ReadSymbol(token, index, scope);
            return index;
        }

        if (scope.ExpectsRelation && token.IsName)
        {
            if (!IsOne(token, Queries))
            {
                scope.ExpectsRelation = false;
                scope.Relations++;
                return ReadRelation(index, scope);
            }

            scope.ExpectsRelation = token.Is("LATERAL") || token.Is("ONLY");
        }

        if (token.Kind is StoredTokenKind.Word)
        {
            ReadWord(token, index, scope);
        }

        return index;
    }

    /// <summary>Follows parentheses, lists and stars.</summary>
    /// <param name="token">Symbol.</param>
    /// <param name="index">Its position.</param>
    /// <param name="scope">Current SELECT.</param>
    private void ReadSymbol(StoredToken token, int index, HubScope scope)
    {
        if (token.IsSymbol(StoredToken.Open))
        {
            var previous = index == 0 ? string.Empty : Tokens[index - 1].Text;
            _open.Push(new(previous) { ExpectsRelation = scope.ExpectsRelation });
            scope.Relations += scope.ExpectsRelation ? 1 : 0;
            scope.ExpectsRelation = false;
        }
        else if (token.IsSymbol(StoredToken.Close) && _open.Count > 1)
        {
            _open.Pop().End(index);
        }
        else if (token.IsSymbol(Comma))
        {
            scope.ExpectsRelation = scope.IsInFrom;
        }
        else if (token.IsSymbol(Star))
        {
            ReadStar(index, scope);
        }
    }

    /// <summary>Tells a star that selects columns from a multiplication and from <c>count(*)</c>.</summary>
    /// <param name="index">Position of the star.</param>
    /// <param name="scope">Current SELECT.</param>
    private void ReadStar(int index, HubScope scope)
    {
        if (index == 0)
        {
            return;
        }

        var before = Tokens[index - 1];
        if (index >= Qualifier && before.IsSymbol(Dot))
        {
            _ = _starred.Add(Tokens[index - Qualifier].Text);
            return;
        }

        var isLast = index + 1 == Tokens.Count || Tokens[index + 1].IsSymbol(Comma) || IsOne(Tokens[index + 1], StarFollowers);
        scope.HasStar |= IsOne(before, StarLeaders) || before.IsSymbol(Comma) || (before.IsSymbol(StoredToken.Close) && isLast);
    }

    /// <summary>Follows the clauses of a SELECT.</summary>
    /// <param name="token">Word.</param>
    /// <param name="index">Its position.</param>
    /// <param name="scope">Current SELECT.</param>
    private void ReadWord(StoredToken token, int index, HubScope scope)
    {
        if (token.Is("SELECT"))
        {
            scope.HasSelect = true;
        }
        else if (token.Is("FROM"))
        {
            // IS DISTINCT FROM compares values.
            scope.IsInFrom = !FromFunctions.Contains(scope.Opener) && (index == 0 || !Tokens[index - 1].Is("DISTINCT"));
            scope.ExpectsRelation = scope.IsInFrom;
        }
        else if (token.Is("JOIN"))
        {
            scope.ExpectsRelation = true;
        }
        else if (token.Is("WHERE"))
        {
            scope.IsInFrom = false;
            scope.ConditionStart = index + 1;
        }
        else if (IsOne(token, Endings))
        {
            scope.End(index);
        }
        else if (IsOne(token, Combinations) && !Tokens[index - 1].IsSymbol(Star))
        {
            _open.Pop().End(index);
            _open.Push(new(scope.Opener));
        }
    }

    /// <summary>Reads the name of a relation and its alias.</summary>
    /// <param name="first">First token of the name.</param>
    /// <param name="scope">Current SELECT.</param>
    /// <returns>Last token that was read.</returns>
    private int ReadRelation(int first, HubScope scope)
    {
        var last = first;
        while (last + Qualifier < Tokens.Count && Tokens[last + 1].IsSymbol(Dot) && Tokens[last + Qualifier].IsName)
        {
            last += Qualifier;
        }

        var isCall = last + 1 < Tokens.Count && Tokens[last + 1].IsSymbol(StoredToken.Open);
        if (isCall || !IsLocal(first, last) || _find(Tokens[last].Text) is not { } table)
        {
            return last;
        }

        var end = AliasEnd(last);
        _uses.Add(new(table, scope, Tokens[first].Start, Tokens[last].End, Tokens[end].Text, end != last, first, end));
        return end;
    }

    /// <summary>Reports whether a name can be the name of a combined table.</summary>
    /// <param name="first">First token of the name.</param>
    /// <param name="last">Last token of the name.</param>
    /// <returns>Whether the statement does not define the name, and it belongs to no other database.</returns>
    private bool IsLocal(int first, int last) => last == first
        ? !_defined.Exists(definition => first > definition.From && first < definition.Until && definition.Name.Equals(Tokens[first].Text, StringComparison.OrdinalIgnoreCase))
        : last == first + Qualifier && Tokens[first].Text.Equals(Schema.NativeNames.DefaultSchema, StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds the end of another name of a relation.</summary>
    /// <param name="last">Last token of the relation.</param>
    /// <returns>Last token of the other name, or of the relation when there is none.</returns>
    private int AliasEnd(int last)
    {
        if (last + 1 == Tokens.Count || !Tokens[last + 1].IsName || IsOne(Tokens[last + 1], Followers))
        {
            return last;
        }

        return Tokens[last + 1].Is(As) ? Math.Min(last + Qualifier, Tokens.Count - 1) : last + 1;
    }

    /// <summary>Reports whether the name of a relation stands where a column is expected, which returns the complete row.</summary>
    /// <param name="use">Place that reads the relation.</param>
    /// <returns>Whether all columns are needed.</returns>
    private bool IsUsedAlone(HubUse use)
    {
        for (var index = 0; index < Tokens.Count; index++)
        {
            var isDeclared = index >= use.FirstToken && index <= use.LastToken;
            if (!isDeclared
                && Tokens[index].IsName
                && Tokens[index].Text.Equals(use.Alias, StringComparison.OrdinalIgnoreCase)
                && (index + 1 == Tokens.Count || !Tokens[index + 1].IsSymbol(Dot)))
            {
                return true;
            }
        }

        return false;
    }
}
