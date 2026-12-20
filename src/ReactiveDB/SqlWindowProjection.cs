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

    /// <summary>Scalar expressions evaluated after window operands.</summary>
    private readonly Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> _expressions = [];

    /// <summary>Private window operand labels.</summary>
    private readonly List<string> _hidden = [];

    /// <summary>Non-window accessors.</summary>
    private readonly Func<T, object?>?[] _readers;

    /// <summary>Distinct orderings.</summary>
    private readonly Dictionary<string, SqlWindow<T>> _windows = [];

    /// <summary>Hidden-key ordering.</summary>
    private readonly SqlWindowSort<T>? _sort;

    /// <summary>Optional post-window predicate.</summary>
    private readonly Func<Dictionary<string, object?>, bool?>? _qualify;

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
        Declarations = Declare(names);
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

            if (BindScalar(input, name, columns, outer, definitions))
            {
                continue;
            }

            _readers[index] = new SqlExpression<T>(input, columns) { Outer = outer, OutputAlias = alias.Success ? name : null }.Bind();
        }

        (Order, _sort) = BindOrder(order, names, outputs, columns, outer, distinct, Collation);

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

    /// <summary>Gets declared result types by output position, independent of observed rows.</summary>
    internal string?[]? Declarations { get; }

    /// <summary>Finds the explicit collation of a projected scalar.</summary>
    /// <param name="name">Output label.</param>
    /// <returns>Explicit collation, if any.</returns>
    internal SqlCollation? Collation(string name)
    {
        for (var position = 0; position < _names.Length; position++)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(_names[position], name))
            {
                return SqlCollatedReader<T>.Policy(_readers[position]);
            }
        }

        return null;
    }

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

        results = _sort?.Apply(rows, results, token) ?? results;

        if (_qualify is not null)
        {
            Qualify(results, _qualify, token);
        }

        return results;
    }

    /// <summary>Retains qualifying outputs in order, observing cancellation before each predicate.</summary>
    /// <param name="results">Mutable outputs.</param>
    /// <param name="qualify">Post-window predicate.</param>
    /// <param name="token">Query cancellation.</param>
    private static void Qualify(List<Dictionary<string, object?>> results, Func<Dictionary<string, object?>, bool?> qualify, CancellationToken token)
    {
        var kept = 0;
        for (var index = 0; index < results.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var row = results[index];
            if (qualify(row) != true)
            {
                continue;
            }

            results[kept] = row;
            kept++;
        }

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
            bindings.Add(pair.Key, row => pair.Value(row.Source));
        }

        return bindings;
    }

    /// <summary>Binds visible or hidden final ordering.</summary>
    /// <param name="order">Order clause.</param>
    /// <param name="names">Visible output labels.</param>
    /// <param name="outputs">Output accessors.</param>
    /// <param name="columns">Input scope.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="distinct">Require projected keys.</param>
    /// <param name="collation">Resolution of explicit collation on each output.</param>
    /// <returns>Visible ordering and optional hidden sorter.</returns>
    /// <exception cref="FormatException">Hidden key with DISTINCT.</exception>
    private static (SqlOrder[] Order, SqlWindowSort<T>? Sort) BindOrder(
        string order,
        string[] names,
        Dictionary<string, Func<Dictionary<string, object?>, object?>> outputs,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        bool distinct,
        Func<string, SqlCollation?> collation)
    {
        var terms = SqlOrder.Bind(order, names);
        for (var i = 0; i < terms.Length; i++)
        {
            terms[i] = terms[i].WithCollation(collation(terms[i].Name));
        }

        if (!Array.Exists(terms, term => !outputs.ContainsKey(term.Name)))
        {
            return (terms, null);
        }

        if (distinct)
        {
            throw new FormatException("Order distinct window results by projected columns.");
        }

        return ([], new(terms, new HashSet<string>(outputs.Keys, StringComparer.OrdinalIgnoreCase), columns, outer));
    }

    /// <summary>Gets the lexical scope for the query, when available.</summary>
    /// <param name="queries">Query bindings.</param>
    /// <returns>Enclosing scope.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlCorrelation? Scope(SqlSubqueries? queries) => queries?.Outer;

    /// <summary>Declares outputs that are exactly one windowed conditional count.</summary>
    /// <param name="names">Aliased output expressions.</param>
    /// <returns>Declared types by output position, or null when none are known.</returns>
    private static string?[]? Declare(string[] names)
    {
        string?[]? types = null;
        for (var index = 0; index < names.Length; index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[index]);
            var input = alias.Success ? alias.Groups["input"].Value : names[index];
            if (SqlWindowExpressions.Find(input) is [var operand] && operand.Start == 0 && operand.Length == input.Length
                && WindowDeclaration(SqlGrammar.WindowCall.Match(input).Groups["function"].Value) is { } declaration)
            {
                (types ??= new string?[names.Length])[index] = declaration;
            }
        }

        return types;
    }

    /// <summary>Returns declarations that are independent of input values and frames.</summary>
    /// <param name="name">Window function name.</param>
    /// <returns>Known declaration, if any.</returns>
    private static string? WindowDeclaration(string name)
    {
        if (SqlCountIf.Supports(name))
        {
            return SqlCountIf.Declaration;
        }

        return name.Equals("SEM", StringComparison.OrdinalIgnoreCase) ? "DOUBLE" : null;
    }

    /// <summary>Binds composed scalar outputs.</summary>
    /// <param name="input">Expression.</param>
    /// <param name="name">Output.</param>
    /// <param name="columns">Source columns.</param>
    /// <param name="outer">Outer scope.</param>
    /// <param name="definitions">Named windows.</param>
    /// <returns>Whether composition was bound.</returns>
    private bool BindScalar(string input, string name, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer, Dictionary<string, string>? definitions)
    {
        var outputAlias = name.Equals(input, StringComparison.Ordinal) ? null : name;
        var operands = SqlWindowExpressions.Find(input);
        if (operands.Count == 0)
        {
            return false;
        }

        if (operands.Count == 1 && operands[0].Start == 0 && operands[0].Length == input.Length)
        {
            BindOperand(input, name, columns, outer, definitions);
            return true;
        }

        var bindings = SourceBindings(columns);
        for (var operand = operands.Count - 1; operand >= 0; operand--)
        {
            var (start, length) = operands[operand];
            var hidden = HiddenName(input, bindings, _hidden);
            _hidden.Add(hidden);
            BindOperand(input[start..(start + length)], hidden, columns, outer, definitions);
            bindings.Add(hidden, row => row.Result[hidden]);
            input = string.Concat(input.AsSpan(0, start), hidden, input.AsSpan(start + length));
        }

        _expressions.Add(name, new SqlExpression<(T Source, Dictionary<string, object?> Result)>(input, bindings) { Outer = outer, OutputAlias = outputAlias }.Bind());
        return true;
    }

    /// <summary>Binds one complete window operand.</summary>
    /// <param name="input">Window call.</param>
    /// <param name="name">Result label.</param>
    /// <param name="columns">Source scope.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="definitions">Named windows.</param>
    private void BindOperand(string input, string name, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer, Dictionary<string, string>? definitions)
    {
        var call = SqlGrammar.WindowCall.Match(input);
        var specification = SqlWindowNames.Resolve(call, definitions);
        ref var bound = ref CollectionsMarshal.GetValueRefOrAddDefault(_windows, specification, out _);
        bound ??= new(specification, columns, outer);
        var condition = call.Groups["predicate"];
        bound.Bind(name, call.Groups["function"].Value, call.Groups["args"].Value.Trim(), condition.Success ? condition.Value : null, columns);
    }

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
