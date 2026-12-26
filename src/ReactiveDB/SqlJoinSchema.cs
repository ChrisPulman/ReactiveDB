// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Tracks column ownership for join predicates and visible projections.</summary>
internal sealed class SqlJoinSchema
{
    /// <summary>Equality between two source columns.</summary>
    internal static readonly Regex Equality = new(
        @"\A(?:(?<a>\w+)\.)?(?<x>\w+)\s*(?:=|(?<safe>IS\s+NOT\s+DISTINCT\s+FROM)\s+)\s*(?:(?<b>\w+)\.)?(?<y>\w+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Left binding name.</summary>
    private readonly string _left;

    /// <summary>Right binding name.</summary>
    private readonly string _right;

    /// <summary>Whether the left input has already been joined.</summary>
    private readonly bool _chained;

    /// <summary>Initializes a new instance of the <see cref="SqlJoinSchema"/> class.</summary>
    /// <param name="statement">Parsed query.</param>
    /// <param name="left">Left output names.</param>
    /// <param name="right">Right output names.</param>
    /// <param name="shared">Keys coalesced by USING or NATURAL.</param>
    /// <param name="previous">Prior joined schema, if present.</param>
    /// <param name="lateral">Dependent right input.</param>
    /// <param name="policies">Left and right source comparison policies.</param>
    /// <exception cref="ArgumentException">Duplicate source or unknown shared key.</exception>
    internal SqlJoinSchema(
        Match statement,
        string[] left,
        string[] right,
        string[] shared,
        SqlJoinSchema? previous,
        SqlLateral? lateral,
        (SqlCollation?[]? Left, SqlCollation?[]? Right) policies = default)
    {
        _chained = previous is not null;
        _left = SqlProjection.Source(statement, false);
        _right = SqlProjection.Source(statement, true);
        if (_left.Equals(_right, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Give each join input a distinct alias.", nameof(statement));
        }

        var kind = statement.Groups["kind"].Value;
        var existence = kind.Equals("SEMI", StringComparison.OrdinalIgnoreCase) || kind.Equals("ANTI", StringComparison.OrdinalIgnoreCase);
        var columns = BindLeft(left, previous);
        if (previous is null)
        {
            ApplyPolicies(columns, left, _left, policies.Left);
        }

        lateral?.Bind(statement, columns);
        var names = LeftNames(left, previous, existence ? [] : shared);
        Columns = existence ? new(columns, StringComparer.OrdinalIgnoreCase) : columns;
        Visible = existence ? [.. names] : [];
        BindRight(left, right, shared, columns, names, policies.Right);
        Scope = columns;
        if (!existence)
        {
            Visible = [.. names];
        }
    }

    /// <summary>Gets all bindings available within the join condition.</summary>
    internal Dictionary<string, Func<SqlJoinPair, object?>> Scope { get; }

    /// <summary>Gets the output bindings.</summary>
    internal Dictionary<string, Func<SqlJoinPair, object?>> Columns { get; }

    /// <summary>Gets the wildcard projection.</summary>
    internal string[] Visible { get; }

    /// <summary>Finds common columns or validates an explicit key list.</summary>
    /// <param name="statement">Parsed join.</param>
    /// <param name="left">Left names.</param>
    /// <param name="right">Right names.</param>
    /// <returns>Keys in declaration order.</returns>
    /// <exception cref="FormatException">Missing or conflicting join constraints.</exception>
    internal static string[] Shared(Match statement, string[] left, string[] right)
    {
        var natural = statement.Groups["natural"].Success;
        var cross = Unconstrained(statement);
        var key = statement.Groups["key"].Value;
        var constrained = key.Length != 0 || statement.Groups["condition"].Success;
        if ((natural || cross) == constrained || (natural && cross))
        {
            throw new FormatException("Expected exactly one of ON, USING, NATURAL or CROSS.");
        }

        if (natural)
        {
            var available = new HashSet<string>(right, StringComparer.OrdinalIgnoreCase);
            var common = Array.FindAll(left, available.Contains);
            return common.Length != 0 ? common : throw new FormatException("NATURAL JOIN requires a common column.");
        }

        var names = key.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length > 1 && new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Repeated USING column.");
        }

        return names;
    }

    /// <summary>Propagates source declarations and validates shared key compatibility.</summary>
    /// <param name="left">Left labels.</param>
    /// <param name="leftTypes">Left declarations.</param>
    /// <param name="right">Right labels.</param>
    /// <param name="rightTypes">Right declarations.</param>
    /// <param name="shared">Shared key names.</param>
    /// <param name="previous">Previous join scope.</param>
    /// <exception cref="ArgumentException">Shared key declarations are incompatible.</exception>
    internal void Declare(string[] left, string?[] leftTypes, string[] right, string?[] rightTypes, string[] shared, SqlJoinSchema? previous)
    {
        for (var index = 0; index < left.Length; index++)
        {
            var name = previous is null ? $"{_left}.{left[index]}" : previous.Visible[index];
            var type = previous is null ? leftTypes[index] : SqlTypeInspection.Declaration(previous.Columns[name]);
            DeclarePair(name, left[index], type);
        }

        for (var index = 0; index < right.Length; index++)
        {
            var name = right[index];
            var type = rightTypes[index];
            if (SharedContains(shared, name))
            {
                DeclareColumn($"{_right}.{name}", type);
                var first = SqlTypeInspection.Declaration(Scope[name]);
                var common = SqlSetType.Common(first, type) ?? SqlVariantTypes.Either(first, type);
                if (first is not null && type is not null && common is null)
                {
                    throw new ArgumentException("USING requires compatible column types.", nameof(shared));
                }

                DeclareColumn(name, common);
            }
            else
            {
                DeclarePair($"{_right}.{name}", name, type);
            }
        }
    }

    /// <summary>Resolves a validated scalar column to its input side.</summary>
    /// <param name="symbol">Qualified or unambiguous column.</param>
    /// <returns>Whether the right input owns the column.</returns>
    internal bool Right(string symbol)
    {
        var dot = symbol.IndexOf('.');
        return dot < 0 ? Scope.ContainsKey($"{_right}.{symbol}") : symbol.AsSpan(0, dot).Equals(_right, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Recognizes a direct equality between distinct sides in either operand order.</summary>
    /// <param name="condition">ON expression.</param>
    /// <returns>Column names in source order or null for a general predicate.</returns>
    internal (string Left, string Right, bool NullSafe)? Keys(string condition)
    {
        var match = Equality.Match(condition);
        if (!match.Success)
        {
            return null;
        }

        var safe = match.Groups["safe"].Success;
        var x = match.Groups["x"].Value;
        var y = match.Groups["y"].Value;
        var first = Owner(match.Groups["a"].Value, x);
        var second = Owner(match.Groups["b"].Value, y);
        if (IsLeft(first) && second.Equals(_right, StringComparison.OrdinalIgnoreCase))
        {
            return (LeftKey(match.Groups["a"].Value, x), y, safe);
        }

        return first.Equals(_right, StringComparison.OrdinalIgnoreCase) && IsLeft(second) ? (LeftKey(match.Groups["b"].Value, y), x, safe) : null;
    }

    /// <summary>Resolves each indexed key independently of unrelated projected columns.</summary>
    /// <param name="shared">Coalesced USING or NATURAL columns.</param>
    /// <param name="names">Direct key names and SQL null policy.</param>
    /// <returns>Hash and equality rules in key order.</returns>
    internal SqlJoinKeys Comparer(string[] shared, (string Left, string Right, bool NullSafe) names)
    {
        SqlCollation?[]? policies = null;
        if (shared.Length == 0)
        {
            var left = SqlCollatedReader<SqlJoinPair>.Policy(Scope[_chained ? names.Left : $"{_left}.{names.Left}"]);
            var right = SqlCollatedReader<SqlJoinPair>.Policy(Scope[$"{_right}.{names.Right}"]);
            if (left is not null || right is not null)
            {
                policies = [SqlCollation.Resolve(left, right)];
            }
        }
        else
        {
            policies = SharedPolicies(shared);
        }

        return new(shared, names.NullSafe, policies);
    }

    /// <summary>Gets the resolved policies in USING or NATURAL key order.</summary>
    /// <param name="shared">Shared column names.</param>
    /// <returns>Policies by key position or null when all keys use default equality.</returns>
    internal SqlCollation?[]? SharedPolicies(string[] shared)
    {
        SqlCollation?[]? policies = null;
        for (var index = 0; index < shared.Length; index++)
        {
            if (SqlCollatedReader<SqlJoinPair>.Policy(Scope[shared[index]]) is not { } policy)
            {
                continue;
            }

            policies ??= new SqlCollation?[shared.Length];
            policies[index] = policy;
        }

        return policies;
    }

    /// <summary>Attaches source policies to their qualified and unqualified readers.</summary>
    /// <param name="columns">Join accessors.</param>
    /// <param name="names">Source labels.</param>
    /// <param name="alias">Source qualifier.</param>
    /// <param name="policies">Source comparison policies.</param>
    private static void ApplyPolicies(Dictionary<string, Func<SqlJoinPair, object?>> columns, string[] names, string alias, SqlCollation?[]? policies)
    {
        for (var index = 0; index < names.Length; index++)
        {
            if (policies?[index] is not { } policy)
            {
                continue;
            }

            var name = names[index];
            var reader = SqlCollatedReader<SqlJoinPair>.Attach(columns[name], policy);
            columns[$"{alias}.{name}"] = reader;
            columns[name] = reader;
        }
    }

    /// <summary>Checks for join modifiers that preclude a predicate.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <returns>Whether the join has no condition.</returns>
    /// <exception cref="FormatException">An ordered join needs an inequality.</exception>
    private static bool Unconstrained(Match statement)
    {
        var kind = statement.Groups["kind"].Value.ToUpperInvariant();
        var cross = kind is "CROSS" or "POSITIONAL";
        return cross && statement.Groups["asof"].Success ? throw new FormatException("ASOF requires an ordered comparison.") : cross;
    }

    /// <summary>Finds a shared key without allocating a predicate closure.</summary>
    /// <param name="shared">Shared keys.</param>
    /// <param name="name">Candidate key.</param>
    /// <returns>Whether the key is shared.</returns>
    private static bool SharedContains(string[] shared, string name)
    {
        foreach (var key in shared)
        {
            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Annotates a visible reader while retaining its comparison policy.</summary>
    /// <param name="name">Bound column name.</param>
    /// <param name="type">Optional declaration.</param>
    private void DeclareColumn(string name, string? type)
    {
        if (type is null || !Scope.TryGetValue(name, out var reader))
        {
            return;
        }

        if ((reader.Target is SqlDeclaredReader<SqlJoinPair> declaredReader && declaredReader.Declaration == type)
            || (reader.Target is SqlCollatedReader<SqlJoinPair> && type == "VARCHAR"))
        {
            return;
        }

        var declared = SqlCollatedReader<SqlJoinPair>.Attach(SqlDeclaredReader<SqlJoinPair>.Bind(reader, type), SqlCollatedReader<SqlJoinPair>.Policy(reader));
        SetReader(name, declared);
    }

    /// <summary>Reuses an annotated accessor when qualified and bare names refer to the same input.</summary>
    /// <param name="qualified">Qualified source name.</param>
    /// <param name="bare">Unqualified source name.</param>
    /// <param name="type">Optional declaration.</param>
    private void DeclarePair(string qualified, string bare, string? type)
    {
        if (type is null)
        {
            return;
        }

        var same = Scope.TryGetValue(qualified, out var first)
            && Scope.TryGetValue(bare, out var second) && ReferenceEquals(first, second);
        DeclareColumn(qualified, type);
        if (same)
        {
            SetReader(bare, Scope[qualified]);
        }
        else
        {
            DeclareColumn(bare, type);
        }
    }

    /// <summary>Updates the condition scope and any separately retained output scope.</summary>
    /// <param name="name">Bound name.</param>
    /// <param name="reader">Annotated accessor.</param>
    private void SetReader(string name, Func<SqlJoinPair, object?> reader)
    {
        Scope[name] = reader;
        if (!ReferenceEquals(Columns, Scope) && Columns.ContainsKey(name))
        {
            Columns[name] = reader;
        }
    }

    /// <summary>Adds right-hand columns and coalesces shared keys.</summary>
    /// <param name="left">Prior labels.</param>
    /// <param name="right">Right columns.</param>
    /// <param name="shared">Shared keys.</param>
    /// <param name="columns">Join condition bindings.</param>
    /// <param name="names">Wildcard labels.</param>
    /// <param name="policies">Right comparison policies.</param>
    /// <exception cref="ArgumentException">A key is missing or ambiguous.</exception>
    private void BindRight(string[] left, string[] right, string[] shared, Dictionary<string, Func<SqlJoinPair, object?>> columns, List<string> names, SqlCollation?[]? policies)
    {
        for (var index = 0; index < right.Length; index++)
        {
            var name = right[index];
            var qualified = $"{_right}.{name}";
            var read = SqlCollatedReader<SqlJoinPair>.Attach(pair => pair.Right?[name], policies?[index]);
            columns.Add(qualified, read);
            if (SharedContains(shared, name))
            {
                continue;
            }

            if (Array.Exists(left, item => name.Equals(item, StringComparison.OrdinalIgnoreCase)))
            {
                _ = columns.Remove(name);
            }
            else
            {
                columns.Add(name, read);
            }

            names.Add(qualified);
        }

        foreach (var key in shared)
        {
            if (!columns.TryGetValue(key, out var leftRead) || !columns.TryGetValue($"{_right}.{key}", out var rightRead))
            {
                throw new ArgumentException("USING requires a column present on both sides.", nameof(shared));
            }

            var leftPolicy = SqlCollatedReader<SqlJoinPair>.Policy(leftRead);
            var rightPolicy = SqlCollatedReader<SqlJoinPair>.Policy(rightRead);
            var policy = leftPolicy is null && rightPolicy is null ? null : SqlCollation.Resolve(leftPolicy, rightPolicy);
            columns[key] = SqlCollatedReader<SqlJoinPair>.Attach(pair => SqlJoinLink.Read(pair.Left ?? pair.Right, key), policy);
        }
    }

    /// <summary>Builds accessors for all previously visible sources.</summary>
    /// <param name="left">Source names.</param>
    /// <param name="previous">Previous stage.</param>
    /// <returns>Left binding scope.</returns>
    private Dictionary<string, Func<SqlJoinPair, object?>> BindLeft(string[] left, SqlJoinSchema? previous)
    {
        var columns = new Dictionary<string, Func<SqlJoinPair, object?>>(StringComparer.OrdinalIgnoreCase);
        if (previous is not null)
        {
            foreach (var name in previous.Columns.Keys)
            {
                columns.Add(name, SqlCollatedReader<SqlJoinPair>.Attach(pair => SqlJoinLink.Read(pair.Left, name), SqlCollatedReader<SqlJoinPair>.Policy(previous.Columns[name])));
            }

            return columns;
        }

        foreach (var name in left)
        {
            Func<SqlJoinPair, object?> read = pair => SqlJoinLink.Read(pair.Left, name);
            columns.Add($"{_left}.{name}", read);
            columns.Add(name, read);
        }

        return columns;
    }

    /// <summary>Preserves existing wildcard order and coalesces shared keys.</summary>
    /// <param name="left">Bare left labels.</param>
    /// <param name="previous">Prior stage.</param>
    /// <param name="shared">Coalesced keys.</param>
    /// <returns>Left wildcard names.</returns>
    private List<string> LeftNames(string[] left, SqlJoinSchema? previous, string[] shared)
    {
        var names = new List<string>(left.Length);
        for (var index = 0; index < left.Length; index++)
        {
            var name = left[index];
            var qualified = previous is null ? $"{_left}.{name}" : previous.Visible[index];
            names.Add(SharedContains(shared, name) ? name : qualified);
        }

        return names;
    }

    /// <summary>Checks whether a validated source belongs to the left side.</summary>
    /// <param name="source">Qualifier or empty literal marker.</param>
    /// <returns>Whether the key is from a prior input.</returns>
    private bool IsLeft(string source) => source.Length != 0 && !source.Equals(_right, StringComparison.OrdinalIgnoreCase);

    /// <summary>Retains qualification for a linked input.</summary>
    /// <param name="alias">Explicit qualifier.</param>
    /// <param name="name">Bare key.</param>
    /// <returns>Key in the left row.</returns>
    private string LeftKey(string alias, string name) => _chained && alias.Length != 0 ? $"{alias}.{name}" : name;

    /// <summary>Resolves unambiguous unqualified key references after predicate validation.</summary>
    /// <param name="source">Optional qualifier.</param>
    /// <param name="name">Column token.</param>
    /// <returns>Source name, or an empty string for a literal.</returns>
    private string Owner(string source, string name)
    {
        if (source.Length != 0)
        {
            // Leave correlated references to the predicate binder. Only local rows supply hash keys.
            return Scope.ContainsKey($"{source}.{name}") ? source : string.Empty;
        }

        if (!Scope.ContainsKey(name))
        {
            return string.Empty;
        }

        return Scope.ContainsKey($"{_right}.{name}") ? _right : _left;
    }
}
