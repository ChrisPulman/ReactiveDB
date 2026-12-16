// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Bound window functions and scalar outputs.</summary>
/// <typeparam name="T">Input row.</typeparam>
internal sealed class SqlWindowProjection<T>
{
    /// <summary>Output labels.</summary>
    private readonly string[] _names;

    /// <summary>Non-window accessors.</summary>
    private readonly Func<T, object?>?[] _readers;

    /// <summary>Distinct orderings.</summary>
    private readonly Dictionary<string, SqlWindow<T>> _windows = [];

    /// <summary>Optional post-window predicate.</summary>
    private readonly Func<Dictionary<string, object?>, bool?>? _qualify;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowProjection{T}"/> class.</summary>
    /// <param name="names">Column expressions replaced by output labels.</param>
    /// <param name="columns">Input accessors.</param>
    /// <param name="qualify">Predicate on projected columns.</param>
    /// <param name="order">Final ordering.</param>
    /// <param name="definitions">Named windows in scope.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <exception cref="FormatException">Invalid output name or ordering.</exception>
    internal SqlWindowProjection(string[] names, Dictionary<string, Func<T, object?>> columns, string qualify, string order, Dictionary<string, string>? definitions, SqlSubqueries? queries)
    {
        var outer = Scope(queries);
        order = SqlProjection.OutputOrder(order, names);
        _names = names;
        _readers = new Func<T, object?>?[names.Length];
        var outputs = new Dictionary<string, Func<Dictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[index]);
            var input = alias.Success ? alias.Groups["input"].Value : names[index];
            var name = alias.Success ? alias.Groups["output"].Value : input;
            names[index] = name;
            if (!outputs.TryAdd(name, row => row[name]))
            {
                throw new FormatException("Duplicate window projection column.");
            }

            var call = SqlGrammar.WindowCall.Match(input);
            if (!call.Success)
            {
                _readers[index] = new SqlExpression<T>(input, columns) { Outer = outer }.Bind();
                continue;
            }

            var spec = SqlWindowNames.Resolve(call, definitions);
            ref var window = ref CollectionsMarshal.GetValueRefOrAddDefault(_windows, spec, out _);
            window ??= new(spec, columns, outer);
            var predicate = call.Groups["predicate"];
            window.Bind(name, call.Groups["function"].Value, call.Groups["args"].Value.Trim(), predicate.Success ? predicate.Value : null, columns);
        }

        Order = BindOrder(order, names, outputs);

        if (qualify.Length == 0)
        {
            return;
        }

        queries?.Map(outputs);
        _qualify = new SqlPredicate<Dictionary<string, object?>>(
            new SqlExpression<Dictionary<string, object?>>(qualify, outputs, true) { Outer = outer },
            SqlComparison.Values,
            false).Bind();
    }

    /// <summary>Gets final output ordering.</summary>
    internal SqlOrder[] Order { get; }

    /// <summary>Materializes filtered rows once for all orderings.</summary>
    /// <param name="source">Asynchronous source.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Qualified outputs.</returns>
    internal async ValueTask<List<Dictionary<string, object?>>> EvaluateAsync(IAsyncEnumerable<T> source, Func<T, bool?>? filter, CancellationToken token)
    {
        var rows = new List<T>();
        var results = new List<Dictionary<string, object?>>();
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (filter is not null && filter(row) != true)
            {
                continue;
            }

            rows.Add(row);
            var result = new Dictionary<string, object?>(_names.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < _names.Length; index++)
            {
                result.Add(_names[index], _readers[index]?.Invoke(row));
            }

            results.Add(result);
        }

        foreach (var window in _windows.Values)
        {
            window.Apply(rows, results, token);
        }

        if (_qualify is not null)
        {
            _ = results.RemoveAll(row => _qualify(row) != true);
        }

        return results;
    }

    /// <summary>Gets the lexical scope for the query, when available.</summary>
    /// <param name="queries">Query bindings.</param>
    /// <returns>Enclosing scope.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlCorrelation? Scope(SqlSubqueries? queries) => queries?.Outer;

    /// <summary>Validates ordering against visible columns before binding hidden inputs.</summary>
    /// <param name="order">Ordering terms.</param>
    /// <param name="names">Projected names.</param>
    /// <param name="outputs">Visible columns.</param>
    /// <returns>Bound ordering.</returns>
    /// <exception cref="FormatException">Unknown column.</exception>
    private static SqlOrder[] BindOrder(string order, string[] names, Dictionary<string, Func<Dictionary<string, object?>, object?>> outputs)
    {
        var terms = SqlOrder.Bind(order, names);
        if (Array.Exists(terms, term => !outputs.ContainsKey(term.Name)))
        {
            throw new FormatException("Order window results by a projected column.");
        }

        return terms;
    }
}
