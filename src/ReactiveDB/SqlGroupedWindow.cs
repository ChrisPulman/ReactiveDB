// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Composes grouping and window evaluation without exposing intermediate columns.</summary>
/// <typeparam name="T">Input row type.</typeparam>
internal sealed class SqlGroupedWindow<T>
{
    /// <summary>First stage over original rows.</summary>
    private readonly SqlAggregate<T> _aggregate;

    /// <summary>Second stage over completed groups.</summary>
    private readonly SqlWindowProjection<Dictionary<string, object?>> _window;

    /// <summary>Initializes a new instance of the <see cref="SqlGroupedWindow{T}"/> class.</summary>
    /// <param name="names">Projection expressions.</param>
    /// <param name="columns">Original input scope.</param>
    /// <param name="match">Parsed statement.</param>
    /// <param name="queries">Subquery bindings.</param>
    /// <param name="distinct">Require visible ordering.</param>
    internal SqlGroupedWindow(string[] names, Dictionary<string, Func<T, object?>> columns, Match match, SqlSubqueries? queries, bool distinct)
    {
        var binder = new Inputs((string[])names.Clone(), columns, queries);
        var group = binder.Group(match.Groups["group"].Value);
        binder.Project(names);
        var order = binder.Rewrite(match.Groups["order"].Value);
        var qualify = binder.Rewrite(match.Groups["qualify"].Value);
        var definitions = SqlWindowNames.Parse(match.Groups["windows"].Value);
        if (definitions is not null)
        {
            var rewritten = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in definitions)
            {
                rewritten.Add(pair.Key, binder.RewriteDefinition(pair.Value));
            }

            definitions = rewritten;
        }

        queries?.AddGroupOutputs(binder.Projections);
        var projected = binder.Projections.ToArray();
        _aggregate = new(projected, group, columns, string.Empty, match.Groups["having"].Value, SqlComparison.Values, queries);
        var bindings = binder.Bindings(projected, _aggregate.Declarations(), _aggregate.Collation);
        queries?.Map(bindings);
        _window = new(names, bindings, qualify, order, definitions, queries, distinct);
    }

    /// <summary>Gets final output ordering.</summary>
    internal SqlOrder[] Order => _window.Order;

    /// <summary>Gets declared window output types.</summary>
    internal string?[]? Declarations => _window.Declarations;

    /// <summary>Resolves an explicit output collation.</summary>
    /// <param name="name">Output label.</param>
    /// <returns>Explicit collation, when present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Collation(string name) => _window.Collation(name);

    /// <summary>Chooses the bounded path for the completed groups.</summary>
    /// <param name="volatileProjection">Whether the query contains volatile expressions.</param>
    /// <returns>Physical window path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string SpillPath(bool volatileProjection) => _window.SpillPath(volatileProjection);

    /// <summary>Finishes grouping into a charged buffer and then evaluates window partitions.</summary>
    /// <param name="source">Original input.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="path">Bound window path.</param>
    /// <param name="page">Requested ordering, page and the caller's combined cancellation token.</param>
    /// <returns>Completed window rows.</returns>
    /// <exception cref="InvalidOperationException">Completed groups exceed the available byte limit.</exception>
    internal async IAsyncEnumerable<Row> EvaluateSpilled(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        string path,
        (SqlOrder[] Order, int Offset, int Limit, bool WithTies, CancellationToken Token) page)
    {
        var token = page.Token;
        var resources = SqlStatementLimits.Resources!;
        var groups = new List<Dictionary<string, object?>>();
        long reserved = 0;
        void Keep(Dictionary<string, object?> row)
        {
            var charge = SqlSortEntryCodec.EstimateCharge(SqlSortEntryCodec.GetEncodedSize(new(0, [], row)));
            if (!resources.TryReserve(charge))
            {
                throw new InvalidOperationException("Completed groups exceed the query_memory_bytes limit for windows.");
            }

            reserved += charge;
            groups.Add(row);
        }

        try
        {
            _ = await _aggregate.ReduceAsync(source, filter, SqlComparison.Values, token, Keep).ConfigureAwait(false);
            await foreach (var row in _window.EvaluateSpilled(groups.ToAsyncEnumerable(), null, path, page, true).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            resources.Release(reserved);
        }
    }

    /// <summary>Finishes HAVING before evaluating window frames and QUALIFY.</summary>
    /// <param name="source">Original rows.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Window outputs over completed groups.</returns>
    internal async ValueTask<List<Dictionary<string, object?>>> EvaluateAsync(IAsyncEnumerable<T> source, Func<T, bool?>? filter, CancellationToken token)
    {
        var groups = await _aggregate.ReduceAsync(source, filter, SqlComparison.Values, token).ConfigureAwait(false);
        return await _window.EvaluateAsync(groups.ToAsyncEnumerable(), null, token).ConfigureAwait(false);
    }

    /// <summary>Allocates private aggregate operands before binding the second stage.</summary>
    /// <param name="original">Original select list.</param>
    /// <param name="columns">Input accessors.</param>
    /// <param name="queries">Dependent completed-group operands.</param>
    private sealed class Inputs(string[] original, Dictionary<string, Func<T, object?>> columns, SqlSubqueries? queries)
    {
        /// <summary>Alias capture name.</summary>
        private const string Output = "output";

        /// <summary>Expression capture name.</summary>
        private const string Input = "input";

        /// <summary>Calls outside quoted text.</summary>
        private static readonly Regex Calls = new(
            "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|\\b(?<name>\\w+)\\s*\\(",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        /// <summary>Expression to private output label.</summary>
        private readonly Dictionary<string, string> _expressions = SqlSession.CreateRegistry<string>();

        /// <summary>Grouping expressions available as completed values.</summary>
        private readonly Dictionary<string, string> _groupKeys = SqlSession.CreateRegistry<string>();

        /// <summary>Gets first-stage projection expressions.</summary>
        internal List<string> Projections { get; } = [];

        /// <summary>Normalizes aliases and ordinals before adding private operands.</summary>
        /// <param name="group">Original grouping clause.</param>
        /// <returns>Grouping sets with resolved expressions.</returns>
        internal string Group(string group)
        {
            var aliases = new SqlGroupAlias(original, columns.ContainsKey);
            if (group.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                var keys = new List<string>();
                foreach (var name in original)
                {
                    if (SqlWindowExpressions.Contains(name) || SqlGrammar.HasReduction(name))
                    {
                        continue;
                    }

                    var alias = SqlGrammar.ColumnAlias.Match(name);
                    keys.Add(alias.Success ? alias.Groups[Input].Value : name);
                }

                group = string.Join(", ", keys);
            }

            if (group.Length == 0)
            {
                return group;
            }

            var grouping = new SqlGrouping(new Dictionary<string, int>(StringComparer.Ordinal), aliases.Resolve);
            var sets = grouping.Expand(group);
            foreach (var key in grouping.Keys)
            {
                var name = Add(key);
                if (SqlTokens.Tokenize(key).Count <= 2)
                {
                    continue;
                }

                _groupKeys[key] = name;
            }

            var alternatives = new string[sets.Length];
            for (var index = 0; index < sets.Length; index++)
            {
                var keys = Array.ConvertAll(sets[index], position => grouping.Keys[position]);
                alternatives[index] = $"({string.Join(", ", keys)})";
            }

            return $"GROUPING SETS ({string.Join(", ", alternatives)})";
        }

        /// <summary>Rewrites select expressions while preserving their public labels.</summary>
        /// <param name="names">Mutable select expressions.</param>
        internal void Project(string[] names)
        {
            for (var index = 0; index < names.Length; index++)
            {
                var alias = SqlGrammar.ColumnAlias.Match(names[index]);
                var expression = alias.Success ? alias.Groups[Input].Value : names[index];
                var label = alias.Success ? alias.Groups[Output].Value : SqlIdentifier.Quote(expression);
                var window = SqlWindowExpressions.Contains(expression);
                var input = window ? Rewrite(expression) : Add(expression);
                names[index] = $"{input} AS {label}";
                if (alias.Success && !window)
                {
                    Projections.Add(original[index]);
                }
            }
        }

        /// <summary>Binds materialized outputs with their declared types.</summary>
        /// <param name="projected">Private output labels.</param>
        /// <param name="types">Declared output types.</param>
        /// <param name="policy">Finds the collation of an output.</param>
        /// <returns>Scope for windows and scalar outputs.</returns>
        internal Dictionary<string, Func<Dictionary<string, object?>, object?>> Bindings(string[] projected, string?[]? types, Func<string, SqlTextPolicy> policy)
        {
            var bindings = new Dictionary<string, Func<Dictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < projected.Length; index++)
            {
                var key = projected[index];
                bindings.Add(key, SqlCollatedReader<Dictionary<string, object?>>.Attach(SqlDeclaredReader<Dictionary<string, object?>>.Bind(row => row[key], types?[index]), policy(key)));
            }

            foreach (var pair in _expressions)
            {
                _ = bindings.TryAdd(pair.Key, bindings[pair.Value]);
            }

            return bindings;
        }

        /// <summary>Replaces reductions while retaining outer window calls.</summary>
        /// <param name="text">Expression or window specification.</param>
        /// <returns>Expression over grouped outputs.</returns>
        internal string Rewrite(string text)
        {
            if (queries is not null)
            {
                text = new SqlGroupWindowInputs(queries, Add).Rewrite(text);
            }

            var windows = SqlWindowExpressions.Find(text);
            var result = new StringBuilder();
            var consumed = 0;
            foreach (var call in Calls.EnumerateMatches(text))
            {
                var start = call.Index;
                var match = Calls.Match(text, start);
                if (call.Index < consumed || !match.Groups["name"].Success || !SqlGrammar.Reductions.Contains(match.Groups["name"].Value)
                    || windows.Exists(window => window.Start == start))
                {
                    continue;
                }

                var end = SqlNesting.Close(text, call.Index + call.Length) + 1;
                if (text.AsSpan(end).TrimStart().StartsWith("FILTER", StringComparison.OrdinalIgnoreCase))
                {
                    end = SqlNesting.Close(text, text.IndexOf('(', end) + 1) + 1;
                }

                _ = result.Append(text.AsSpan(consumed, call.Index - consumed));
                _ = result.Append(SqlIdentifier.Quote(Add(text[call.Index..end])));
                consumed = end;
            }

            _ = result.Append(text.AsSpan(consumed));
            return RewriteKeys(result.ToString());
        }

        /// <summary>Captures dependent inputs before rewriting a named window specification.</summary>
        /// <param name="text">Named window body.</param>
        /// <returns>Window definition over materialized group scalars.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal string RewriteDefinition(string text) =>
            Rewrite(queries is null ? text : new SqlGroupWindowInputs(queries, Add).Specification(text));

        /// <summary>Matches whole lexical elements while ignoring inter-token whitespace.</summary>
        /// <param name="text">Clause text.</param>
        /// <param name="tokens">Clause tokens.</param>
        /// <param name="start">Candidate first token.</param>
        /// <param name="key">Grouping expression.</param>
        /// <returns>Matched token count, or zero.</returns>
        private static int MatchKey(string text, List<SqlToken> tokens, int start, string key)
        {
            var pattern = SqlTokens.Tokenize(key);
            var length = pattern.Count - 1;
            if (start + length >= tokens.Count)
            {
                return 0;
            }

            for (var index = 0; index < length; index++)
            {
                var candidate = tokens[start + index];
                var expected = pattern[index];
                var comparison = expected.Kind == SqlTokenKind.Text ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                if (candidate.Kind != expected.Kind || !text.AsSpan(candidate.Start, candidate.Length).Equals(key.AsSpan(expected.Start, expected.Length), comparison))
                {
                    return 0;
                }
            }

            return length;
        }

        /// <summary>Replaces complete grouped expressions with their materialized operands.</summary>
        /// <param name="text">Expression after reduction rewriting.</param>
        /// <returns>Expression over completed group keys.</returns>
        private string RewriteKeys(string text)
        {
            var tokens = SqlTokens.Tokenize(text);
            var edits = new List<SqlEdit>();
            for (var index = 0; index < tokens.Count - 1; index++)
            {
                var length = 0;
                string? name = null;
                foreach (var pair in _groupKeys)
                {
                    var matched = MatchKey(text, tokens, index, pair.Key);
                    if (matched <= length)
                    {
                        continue;
                    }

                    length = matched;
                    name = pair.Value;
                }

                if (name is null)
                {
                    continue;
                }

                var start = tokens[index].Start;
                var last = tokens[index + length - 1];
                edits.Add(new(start, last.Start + last.Length - start, SqlIdentifier.Quote(name)));
                index += length - 1;
            }

            return SqlTokens.Apply(text, edits);
        }

        /// <summary>Allocates or reuses a grouped expression.</summary>
        /// <param name="expression">Group expression.</param>
        /// <returns>Private output label.</returns>
        private string Add(string expression)
        {
            ref var name = ref CollectionsMarshal.GetValueRefOrAddDefault(_expressions, expression, out var exists);
            if (!exists)
            {
                name = $"${int.MaxValue - Projections.Count}$";
                Projections.Add($"{expression} AS {SqlIdentifier.Quote(name)}");
            }

            return name!;
        }
    }
}
