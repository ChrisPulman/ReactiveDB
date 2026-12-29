// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Captures qualified references to enclosing rows while binding a subquery.</summary>
/// <param name="token">Query cancellation.</param>
/// <param name="lateral">Whether missing bare names may belong to a preceding input.</param>
internal sealed class SqlCorrelation(CancellationToken token, bool lateral = false)
{
    /// <summary>Qualified identifiers outside string literals and numeric constants.</summary>
    private static readonly Regex References = new(
        @"'(?:[^']|'')*'|\b(?i:COLLATE)\s+[\p{L}_]\w*(?:\.\w+)*|\b[\p{L}_]\w*(?:\.\w+)+",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>An equality that can use an indexed lookup.</summary>
    private static readonly Regex Equality = new(
        @"\A\s*(?<first>\w+(?:\.\w+)?)\s*=\s*(?<second>\w+(?:\.\w+)?)\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Parameter cells shared by input predicates and result projections.</summary>
    private readonly List<Parameter> _parameters = [];

    /// <summary>Gets a value indicating whether the query depends on an enclosing row.</summary>
    internal bool Required => _parameters.Count != 0;

    /// <summary>Gets the revision of the captured outer row, including unchanged repeated keys.</summary>
    internal long Revision
    {
        get
        {
            long revision = 0;
            foreach (var parameter in _parameters)
            {
                revision = unchecked(revision + parameter.Revision);
            }

            return revision;
        }
    }

    /// <summary>Gets a value indicating whether this frame can capture unqualified lateral inputs.</summary>
    internal bool Lateral { get; } = lateral;

    /// <summary>Captures an unqualified name after resolving all local columns.</summary>
    /// <typeparam name="T">Local row.</typeparam>
    /// <param name="name">Missing local identifier.</param>
    /// <returns>Accessor for the preceding input.</returns>
    internal Func<T, object?> Capture<T>(string name)
    {
        var parameter = Get(name);
        return new SqlCorrelationReader<T>(_ => parameter.Value, () => parameter.Policy()).Read;
    }

    /// <summary>Discovers qualified names after local aliases and nested operands have been resolved.</summary>
    /// <typeparam name="T">Inner row type.</typeparam>
    /// <param name="statement">Inner selection.</param>
    /// <param name="columns">Local column bindings.</param>
    /// <exception cref="ArgumentException">A local struct has no matching field.</exception>
    internal void Discover<T>(Match statement, Dictionary<string, Func<T, object?>> columns)
    {
        var left = SqlProjection.Source(statement, false);
        var right = SqlProjection.Source(statement, true);
        foreach (var match in References.EnumerateMatches(statement.ValueSpan))
        {
            var token = statement.ValueSpan.Slice(match.Index, match.Length);
            if (token[0] == '\'' || IsCollation(token) || match.Index == statement.Groups["table"].Index || match.Index == statement.Groups[nameof(right)].Index)
            {
                continue;
            }

            var owner = token[..token.IndexOf('.')];
            if (owner.Equals(left, StringComparison.OrdinalIgnoreCase) || owner.Equals(right, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = token.ToString();
            if (IsStructField(columns, owner, name))
            {
                continue;
            }

            if (columns.ContainsKey(name))
            {
                continue;
            }

            var parameter = Get(name);
            columns.Add(name, new SqlCorrelationReader<T>(_ => parameter.Value, () => parameter.Policy()).Read);
        }
    }

    /// <summary>Replaces a repeated equality scan with an arithmetic or hash lookup.</summary>
    /// <typeparam name="T">Inner row type.</typeparam>
    /// <param name="source">Bound input.</param>
    /// <param name="filter">Inner predicate.</param>
    /// <param name="columns">Resolved references.</param>
    /// <param name="statement">Statement whose sampling must be repeated for each scan.</param>
    /// <returns>Candidate rows for the original predicate.</returns>
    internal IAsyncEnumerable<T> Optimize<T>(IAsyncEnumerable<T> source, string filter, Dictionary<string, Func<T, object?>> columns, Match statement)
    {
        if (source is SqlRecursiveRows || _parameters.Count != 1 || SqlSampling.Requested(statement)
            || statement.Groups["rightSample"].Success || Equality.Match(filter) is not { Success: true } equality)
        {
            return source;
        }

        var parameter = _parameters[0];
        var first = equality.Groups["first"].Value;
        var second = equality.Groups["second"].Value;
        var left = first.Equals(parameter.Name, StringComparison.OrdinalIgnoreCase);
        var right = second.Equals(parameter.Name, StringComparison.OrdinalIgnoreCase);
        if (left == right || !columns.TryGetValue(left ? second : first, out var key))
        {
            return source;
        }

        return source is SqlSeries series
            ? (IAsyncEnumerable<T>)series.Seek(() => parameter.Value, token)
            : new SqlCorrelationIndex<T>(source, key, () => parameter.Value, () => parameter.Policy() ?? SqlCollatedReader<T>.Policy(key));
    }

    /// <summary>Registers parameter reads without exposing them through wildcard expansion.</summary>
    /// <typeparam name="T">Inner row type.</typeparam>
    /// <param name="columns">Expression bindings.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns)
    {
        foreach (var parameter in _parameters)
        {
            _ = columns.TryAdd(parameter.Name, new SqlCorrelationReader<T>(_ => parameter.Value, () => parameter.Policy()).Read);
        }
    }

    /// <summary>Checks whether a new right candidate can change this operand.</summary>
    /// <param name="schema">Current join bindings.</param>
    /// <returns>Whether any captured column belongs to the right input.</returns>
    internal bool UsesRight(SqlJoinSchema schema)
    {
        foreach (var parameter in _parameters)
        {
            if (schema.Right(parameter.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Binds each parameter to a validated outer selector.</summary>
    /// <typeparam name="T">Outer row type.</typeparam>
    /// <param name="statement">Enclosing statement.</param>
    /// <param name="columns">Enclosing schema.</param>
    /// <param name="assignments">Assignments made before executing the inner cursor.</param>
    /// <param name="parent">Next enclosing scope for nonlocal references.</param>
    /// <exception cref="ArgumentException">Unresolved outer reference.</exception>
    internal void Bind<T>(Match statement, IReadOnlyDictionary<string, Func<T, object?>> columns, List<Action<T>> assignments, SqlCorrelation? parent = null)
    {
        var source = SqlProjection.Source(statement, false);
        foreach (var parameter in _parameters)
        {
            var name = parameter.Name;
            var dot = name.IndexOf('.');
            var key = dot >= 0 && !statement.Groups["mutation"].Success && !statement.Groups["right"].Success && name.AsSpan(0, dot).Equals(source, StringComparison.OrdinalIgnoreCase)
                ? name[(dot + 1)..]
                : name;
            var read = SqlStructReader<T>.Resolve(columns, key) ?? SqlStructReader<T>.Resolve(columns, name);
            if (read is null)
            {
                if (parent is not null && !IsLocal(statement, columns, name, dot))
                {
                    parent._parameters.Add(parameter);
                    continue;
                }

                throw new ArgumentException($"Unknown outer column '{SqlQuotedNames.Decode(name)}'.", nameof(statement));
            }

            parameter.Policy = () => SqlCollatedReader<T>.Policy(read);
            assignments.Add(row =>
            {
                parameter.Value = read(row);
                parameter.Revision = unchecked(parameter.Revision + 1);
            });
        }
    }

    /// <summary>Recognizes a collation clause consumed by the reference scanner.</summary>
    /// <param name="text">Matched token.</param>
    /// <returns>Whether the token names a comparison policy.</returns>
    private static bool IsCollation(ReadOnlySpan<char> text)
    {
        const string keyword = "COLLATE";
        return text.Length > keyword.Length && text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) && char.IsWhiteSpace(text[keyword.Length]);
    }

    /// <summary>Checks a local struct before treating a path as an outer parameter.</summary>
    /// <typeparam name="T">Inner row type.</typeparam>
    /// <param name="columns">Local input bindings.</param>
    /// <param name="owner">First path component.</param>
    /// <param name="name">Complete path.</param>
    /// <returns>Whether the path refers to a local struct.</returns>
    /// <exception cref="ArgumentException">Unknown field on the nearest struct.</exception>
    private static bool IsStructField<T>(Dictionary<string, Func<T, object?>> columns, ReadOnlySpan<char> owner, string name)
    {
        if (columns.GetValueOrDefault(owner.ToString())?.Target is not SqlStructReader<T>)
        {
            return false;
        }

        _ = SqlStructReader<T>.Resolve(columns, name) ?? throw new ArgumentException($"Unknown local struct field '{name}'.", nameof(name));
        return true;
    }

    /// <summary>Prevents a missing column on a nearer alias from falling through to an outer row.</summary>
    /// <typeparam name="T">Current row type.</typeparam>
    /// <param name="statement">Current selection.</param>
    /// <param name="columns">Includes qualified columns of earlier joins.</param>
    /// <param name="name">Requested reference.</param>
    /// <param name="dot">End of the qualifier.</param>
    /// <returns>Whether this scope declares the alias.</returns>
    private static bool IsLocal<T>(Match statement, IReadOnlyDictionary<string, Func<T, object?>> columns, string name, int dot)
    {
        if (dot < 0)
        {
            return false;
        }

        var owner = name.AsSpan(0, dot);
        if (columns.GetValueOrDefault(name[..dot])?.Target is SqlStructReader<T>
            || owner.Equals(SqlProjection.Source(statement, false), StringComparison.OrdinalIgnoreCase)
            || owner.Equals(SqlProjection.Source(statement, true), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = name.AsSpan(0, dot + 1);
        foreach (var key in columns.Keys)
        {
            if (key.AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reuses a captured cell when recursive execution rebinds its working relation.</summary>
    /// <param name="name">Qualified or lateral outer identifier.</param>
    /// <returns>The shared value cell for this lexical reference.</returns>
    private Parameter Get(string name)
    {
        foreach (var parameter in _parameters)
        {
            if (parameter.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return parameter;
            }
        }

        var added = new Parameter(name);
        _parameters.Add(added);
        return added;
    }

    /// <summary>One value in a query-local parameter frame.</summary>
    /// <param name="name">Qualified outer name.</param>
    private sealed class Parameter(string name)
    {
        /// <summary>Gets the qualified reference.</summary>
        internal string Name => name;

        /// <summary>Gets or sets the captured value for the current outer row.</summary>
        internal object? Value { get; set; }

        /// <summary>Gets or sets the number of outer row assignments.</summary>
        internal long Revision { get; set; }

        /// <summary>Gets or sets the comparison metadata resolved by the outer binder.</summary>
        internal Func<SqlCollation?> Policy { get; set; } = static () => null;
    }
}
