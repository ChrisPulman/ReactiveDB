// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Bound window functions and scalar outputs.</summary>
/// <typeparam name="T">Input row.</typeparam>
internal sealed partial class SqlWindowProjection<T>
{
    /// <summary>Output labels.</summary>
    private readonly string[] _names;

    /// <summary>Scalar expressions evaluated after window operands.</summary>
    private readonly Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> _expressions = [];

    /// <summary>Private window operand labels.</summary>
    private readonly List<string> _hidden = [];

    /// <summary>Window operands retained through qualification and final ordering.</summary>
    private readonly List<string> _clauseHidden = [];

    /// <summary>Non-window accessors.</summary>
    private readonly Func<T, object?>?[] _readers;

    /// <summary>Collations of window results and composed outputs by label.</summary>
    private readonly Dictionary<string, SqlTextPolicy> _policies =
#if NET11_0_OR_GREATER
        [with(StringComparer.OrdinalIgnoreCase)];
#else
        new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Distinct orderings.</summary>
    private readonly Dictionary<string, SqlWindow<T>> _windows = [];

    /// <summary>Hidden-key ordering.</summary>
    private readonly SqlWindowSort<T>? _sort;

    /// <summary>Optional post-window predicate.</summary>
    private readonly Func<(T Source, Dictionary<string, object?> Result), bool?>? _qualify;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowProjection{T}"/> class.</summary>
    /// <param name="names">Column expressions replaced by output labels.</param>
    /// <param name="columns">Input accessors.</param>
    /// <param name="qualify">Predicate on projected columns.</param>
    /// <param name="order">Final ordering.</param>
    /// <param name="definitions">Named windows in scope.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="distinct">Require visible ordering.</param>
    /// <exception cref="FormatException">Invalid output name or ordering.</exception>
    internal SqlWindowProjection(
        string[] names,
        Dictionary<string, Func<T, object?>> columns,
        string qualify,
        string order,
        Dictionary<string, string>? definitions,
        SqlSubqueries? queries,
        bool distinct = false)
    {
        var outer = Scope(queries);
        order = SqlProjection.OutputOrder(order, names);
        var declarations = new string?[names.Length];
        Declarations = declarations;
        _names = names;
        _readers = new Func<T, object?>?[names.Length];
        var outputs = new Dictionary<string, Func<Dictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[index]);
            var input = alias.Success ? alias.Groups["input"].Value : names[index];
            var name = SqlIdentifier.Decode(alias.Success ? alias.Groups["output"].Value : input);
            names[index] = name;
            if (!outputs.TryAdd(name, row => row[name]))
            {
                throw new FormatException("Duplicate window projection column.");
            }

            if (BindScalar(input, name, columns, outer, definitions, out declarations[index]))
            {
                continue;
            }

            var output = SqlSubqueries.WrittenAlias(queries, alias.Success ? name : null);
            var reader = new SqlExpression<T>(input, columns) { Outer = outer, OutputAlias = output }.Bind();
            _readers[index] = reader;
            declarations[index] = SqlStaticType.Of(reader);
        }

        var bindings = SourceBindings(columns);
        for (var position = 0; position < names.Length; position++)
        {
            var output = outputs[names[position]];
            bindings[names[position]] = SqlCollatedReader<(T Source, Dictionary<string, object?> Result)>.Inherit(row => output(row.Result), Policy(position));
        }

        queries?.Map(bindings);
        qualify = BindClauseWindows(qualify, bindings, columns, outer, definitions);
        (Order, _sort) = BindOrder(order, outputs, bindings, columns, outer, definitions, distinct);

        if (qualify.Length == 0)
        {
            return;
        }

        _qualify = new SqlPredicate<(T Source, Dictionary<string, object?> Result)>(
            new SqlExpression<(T Source, Dictionary<string, object?> Result)>(qualify, bindings, true) { Outer = outer },
            SqlComparison.Values,
            false).Bind();
    }

    /// <summary>Gets final output ordering.</summary>
    internal SqlOrder[] Order { get; }

    /// <summary>Gets declared result types by output position, independent of observed rows.</summary>
    internal string?[]? Declarations { get; }

    /// <summary>Finds the explicit collation of a projected scalar.</summary>
    /// <param name="name">Label of an output of this projection.</param>
    /// <returns>Explicit collation, if any.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Collation(string name) =>
        Policy(Array.FindIndex(_names, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Materializes filtered rows once for all orderings.</summary>
    /// <param name="source">Asynchronous source.</param>
    /// <param name="filter">Input predicate.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Qualified outputs.</returns>
    internal async ValueTask<List<Dictionary<string, object?>>> EvaluateAsync(IAsyncEnumerable<T> source, Func<T, bool?>? filter, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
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

            limits.CheckBuffer(rows.Count + 1L);
            rows.Add(row);
            var result = new Dictionary<string, object?>(_names.Length + _hidden.Count, StringComparer.OrdinalIgnoreCase);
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

        Project(rows, results, token);

        if (_qualify is not null)
        {
            Qualify(rows, results, _qualify, token);
        }

        var sorted = _sort?.Apply(rows, results, token) ?? results;
        CleanClauseWindows(sorted);
        return sorted;
    }

    /// <summary>Retains qualifying outputs in order, observing cancellation before each predicate.</summary>
    /// <param name="rows">Source rows kept in step with the outputs.</param>
    /// <param name="results">Mutable outputs.</param>
    /// <param name="qualify">Post-window predicate.</param>
    /// <param name="token">Query cancellation.</param>
    private static void Qualify(
        List<T> rows,
        List<Dictionary<string, object?>> results,
        Func<(T Source, Dictionary<string, object?> Result), bool?> qualify,
        CancellationToken token)
    {
        var kept = 0;
        for (var index = 0; index < results.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var row = results[index];
            if (qualify((rows[index], row)) != true)
            {
                continue;
            }

            rows[kept] = rows[index];
            results[kept] = row;
            kept++;
        }

        rows.RemoveRange(kept, rows.Count - kept);
        results.RemoveRange(kept, results.Count - kept);
    }

    /// <summary>Allocates a private operand without colliding with lexical inputs.</summary>
    /// <param name="input">Original expression.</param>
    /// <param name="bindings">Source bindings.</param>
    /// <param name="hidden">Allocated private labels.</param>
    /// <returns>Private operand label.</returns>
    private static string HiddenName(string input, Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> bindings, List<string> hidden)
    {
        var index = int.MaxValue - hidden.Count;
        var name = $"${index}$";
        while (bindings.ContainsKey(name) || input.Contains(name, StringComparison.Ordinal) || hidden.Contains(name))
        {
            index--;
            name = $"${index}$";
        }

        return name;
    }

    /// <summary>Creates source accessors for window expression contexts.</summary>
    /// <param name="columns">Source columns.</param>
    /// <returns>Context bindings.</returns>
    private static Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> SourceBindings(Dictionary<string, Func<T, object?>> columns)
    {
        var bindings = new Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in columns)
        {
            Func<(T Source, Dictionary<string, object?> Result), object?> read = row => pair.Value(row.Source);
            var type = SqlCastReader<T>.TypeOf(pair.Value.Target);
            var typed = type is null
                ? SqlStaticType.Attach(read, SqlStaticType.Of(pair.Value))
                : SqlDeclaredReader<(T Source, Dictionary<string, object?> Result)>.Bind(read, type);
            bindings.Add(pair.Key, SqlCollatedReader<(T Source, Dictionary<string, object?> Result)>.Inherit(typed, SqlCollatedReader<T>.Of(pair.Value)));
        }

        return bindings;
    }

    /// <summary>Gets the lexical scope for the query, when available.</summary>
    /// <param name="queries">Query bindings.</param>
    /// <returns>Enclosing scope.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlCorrelation? Scope(SqlSubqueries? queries) => queries?.Outer;

    /// <summary>Binds visible or hidden final ordering.</summary>
    /// <param name="order">Order clause.</param>
    /// <param name="outputs">Output accessors.</param>
    /// <param name="bindings">Combined source and output scope.</param>
    /// <param name="columns">Window input scope.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="definitions">Named windows.</param>
    /// <param name="distinct">Require projected keys.</param>
    /// <returns>Visible ordering and optional hidden sorter.</returns>
    /// <exception cref="FormatException">Hidden key with DISTINCT.</exception>
    private (SqlOrder[] Order, SqlWindowSort<T>? Sort) BindOrder(
        string order,
        Dictionary<string, Func<Dictionary<string, object?>, object?>> outputs,
        Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> bindings,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        Dictionary<string, string>? definitions,
        bool distinct)
    {
        var terms = SqlOrder.Bind(order, _names, arithmetic: true);
        for (var i = 0; i < terms.Length; i++)
        {
            var term = terms[i];
            var projected = outputs.ContainsKey(term.Name);
            var name = projected ? term.Name : BindClauseWindows(term.Name, bindings, columns, outer, definitions);
            terms[i] = (projected ? term.WithCollation(Collation(term.Name)) : term) with { Name = name };
        }

        if (!Array.Exists(terms, term => !outputs.ContainsKey(term.Name)))
        {
            return (terms, null);
        }

        if (distinct)
        {
            throw new FormatException("Order distinct window results by projected columns.");
        }

        return ([], new(terms, bindings, outer));
    }

    /// <summary>Binds window calls used only by qualification or final ordering.</summary>
    /// <param name="input">Clause text.</param>
    /// <param name="bindings">Combined source and output bindings.</param>
    /// <param name="columns">Window input bindings.</param>
    /// <param name="outer">Enclosing query scope.</param>
    /// <param name="definitions">Named windows.</param>
    /// <returns>Clause with private window references.</returns>
    private string BindClauseWindows(
        string input,
        Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> bindings,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        Dictionary<string, string>? definitions)
    {
        var operands = SqlWindowExpressions.Find(input);
        for (var index = operands.Count - 1; index >= 0; index--)
        {
            var (start, length) = operands[index];
            var hidden = HiddenName(input, bindings, _hidden);
            _clauseHidden.Add(hidden);
            var declaration = BindOperand(input[start..(start + length)], hidden, columns, outer, definitions);
            bindings.Add(hidden, Hidden(hidden, declaration));
            input = string.Concat(input.AsSpan(0, start), hidden, input.AsSpan(start + length));
        }

        return input;
    }

    /// <summary>Removes operands private to post-window clauses.</summary>
    /// <param name="result">Completed visible output.</param>
    private void CleanClauseWindows(Dictionary<string, object?> result)
    {
        foreach (var hidden in _clauseHidden)
        {
            _ = result.Remove(hidden);
        }
    }

    /// <summary>Removes private post-window operands from completed rows.</summary>
    /// <param name="results">Completed outputs.</param>
    private void CleanClauseWindows(List<Dictionary<string, object?>> results)
    {
        foreach (var result in results)
        {
            CleanClauseWindows(result);
        }
    }

    /// <summary>Binds composed scalar outputs.</summary>
    /// <param name="input">Expression.</param>
    /// <param name="name">Output.</param>
    /// <param name="columns">Source columns.</param>
    /// <param name="outer">Outer scope.</param>
    /// <param name="definitions">Named windows.</param>
    /// <param name="declaration">Bound result declaration, when known.</param>
    /// <returns>Whether composition was bound.</returns>
    private bool BindScalar(string input, string name, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer, Dictionary<string, string>? definitions, out string? declaration)
    {
        declaration = null;
        var outputAlias = name.Equals(input, StringComparison.Ordinal) ? null : name;
        var operands = SqlWindowExpressions.Find(input);
        if (operands.Count == 0)
        {
            return false;
        }

        if (operands.Count == 1 && operands[0].Start == 0 && operands[0].Length == input.Length)
        {
            declaration = BindOperand(input, name, columns, outer, definitions);
            return true;
        }

        var bindings = SourceBindings(columns);
        for (var operand = operands.Count - 1; operand >= 0; operand--)
        {
            var (start, length) = operands[operand];
            var hidden = HiddenName(input, bindings, _hidden);
            _hidden.Add(hidden);
            var type = BindOperand(input[start..(start + length)], hidden, columns, outer, definitions);
            bindings.Add(hidden, Hidden(hidden, type));
            input = string.Concat(input.AsSpan(0, start), hidden, input.AsSpan(start + length));
        }

        var read = new SqlExpression<(T Source, Dictionary<string, object?> Result)>(input, bindings) { Outer = outer, OutputAlias = outputAlias }.Bind();
        _expressions.Add(name, read);
        _policies[name] = SqlCollatedReader<(T Source, Dictionary<string, object?> Result)>.Of(read);
        declaration = SqlStaticType.Of(read);
        return true;
    }

    /// <summary>Binds one complete window operand.</summary>
    /// <param name="input">Window call.</param>
    /// <param name="name">Result label.</param>
    /// <param name="columns">Source scope.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="definitions">Named windows.</param>
    /// <returns>The bound operand declaration, when known.</returns>
    private string? BindOperand(string input, string name, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer, Dictionary<string, string>? definitions)
    {
        var call = SqlGrammar.WindowCall.Match(input);
        var specification = SqlWindowNames.Resolve(call, definitions);
        ref var bound = ref CollectionsMarshal.GetValueRefOrAddDefault(_windows, specification, out _);
        bound ??= new(specification, columns, outer);
        var condition = call.Groups["predicate"];
        var declaration = bound.Bind(name, call.Groups["function"].Value, call.Groups["args"].Value.Trim(), condition.Success ? condition.Value : null, columns, out var policy);
        _policies[name] = policy;
        return declaration;
    }

    /// <summary>Finds the collation of a window, composed or ordinary output.</summary>
    /// <param name="position">Output position.</param>
    /// <returns>Collation of the output.</returns>
    private SqlTextPolicy Policy(int position) => _readers[position] is { } read ? SqlCollatedReader<T>.Of(read) : _policies.GetValueOrDefault(_names[position]);

    /// <summary>Binds a private window result with its type and collation.</summary>
    /// <param name="name">Private label.</param>
    /// <param name="type">Result declaration, when known.</param>
    /// <returns>Result reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Func<(T Source, Dictionary<string, object?> Result), object?> Hidden(string name, string? type) =>
        SqlCollatedReader<(T Source, Dictionary<string, object?> Result)>.Inherit(
            SqlDeclaredReader<(T Source, Dictionary<string, object?> Result)>.Bind(row => row.Result[name], type),
            _policies[name]);

    /// <summary>Evaluates scalar outputs after window evaluation.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="results">Window results.</param>
    /// <param name="token">Query cancellation.</param>
    private void Project(List<T> rows, List<Dictionary<string, object?>> results, CancellationToken token)
    {
        if (_expressions.Count == 0)
        {
            return;
        }

        for (var index = 0; index < results.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            foreach (var expression in _expressions)
            {
                results[index][expression.Key] = expression.Value((rows[index], results[index]));
            }

            foreach (var hidden in _hidden)
            {
                _ = results[index].Remove(hidden);
            }
        }
    }
}
