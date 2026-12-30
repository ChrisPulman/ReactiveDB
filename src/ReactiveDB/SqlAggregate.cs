// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Compiles grouped expressions and accumulates one state array per distinct key.</summary>
/// <typeparam name="T">Input row type.</typeparam>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Arithmetic mean reduction.</summary>
    private const string AverageOperation = "AVG";

    /// <summary>First value including nulls.</summary>
    private const string FirstOperation = "FIRST";

    /// <summary>Last value including nulls.</summary>
    private const string LastOperation = "LAST";

    /// <summary>Concatenate non-null values.</summary>
    private const string TextOperation = "STRING_AGG";

    /// <summary>Collect values including nulls.</summary>
    private const string ListOperation = "LIST";

    /// <summary>True when every present input is true.</summary>
    private const string AllOperation = "BOOL_AND";

    /// <summary>Counts accepted rows.</summary>
    private const string CountOperation = "COUNT";

    /// <summary>Most frequent non-null input.</summary>
    private const string ModeOperation = "MODE";

    /// <summary>Central non-null input.</summary>
    private const string MedianOperation = "MEDIAN";

    /// <summary>Product of non-null numeric inputs.</summary>
    private const string ProductOperation = "PRODUCT";

    /// <summary>Reductions whose result is one of the accepted argument values.</summary>
    private static readonly System.Collections.Frozen.FrozenSet<string> ValueOperations =
        System.Collections.Frozen.FrozenSet.ToFrozenSet(["MIN", "MAX", FirstOperation, LastOperation, "ANY_VALUE", ModeOperation], StringComparer.Ordinal);

    /// <summary>Unique reductions shared by the select list and group filter.</summary>
    private readonly List<Projection> _items = [];

    /// <summary>Optional filter over completed groups.</summary>
    private readonly Func<object?[], bool?>? _having;

    /// <summary>Evaluates dependent operands once for each completed group.</summary>
    private readonly Func<object?[], bool, CancellationToken, ValueTask>? _prepareGroup;

    /// <summary>Output names and selectors over completed group values.</summary>
    private readonly (string Name, Func<object?[], object?> Read)[] _outputs;

    /// <summary>Grouping columns in key order. An empty list indicates a global aggregate.</summary>
    private readonly List<Func<T, object?>> _keys = [];

    /// <summary>Source key positions retained by each explicit grouping alternative.</summary>
    private readonly int[][]? _sets;

    /// <summary>Whether a computed argument or a local predicate requires scanning the input.</summary>
    private Binder _binder;

    /// <summary>Initializes a new instance of the <see cref="SqlAggregate{T}"/> class.</summary>
    /// <param name="names">Select list expressions.</param>
    /// <param name="group">Grouping column or empty string.</param>
    /// <param name="columns">Case-insensitive input bindings.</param>
    /// <param name="order">Requested output ordering.</param>
    /// <param name="having">Group predicate.</param>
    /// <param name="compare">Compares SQL values.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <exception cref="FormatException">Invalid expression or duplicate output name.</exception>
    internal SqlAggregate(
        string[] names,
        string group,
        Dictionary<string, Func<T, object?>> columns,
        string order,
        string having,
        Comparison<object?> compare,
        SqlSubqueries? queries)
    {
        order = InitializeBinder(order, names, queries, out _binder);
        var keys = ResolveKeys(group, names, columns, out _sets);
        var bindings = BindKeys(keys, columns);
        SqlStatementBindings.Capture(columns)?.Map(bindings);
        queries?.Map(bindings);
        Dictionary<(string Arguments, string? Filter, bool Weighted), int>? pairs = null;
        var reductions = new Dictionary<(string Expression, string? Filter), Func<object?[], object?>>();
        var selected = new List<(string Name, Func<object?[], object?> Read)>(names.Length);
        var expressions = new string[names.Length];
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[index]);
            var expression = alias.Success ? alias.Groups["input"].Value : names[index];
            var name = SqlIdentifier.Decode(alias.Success ? alias.Groups["output"].Value : expression);
            if (!outputs.Add(name))
            {
                throw new FormatException("Duplicate aggregate output name.");
            }

            names[index] = name;
            expressions[index] = expression;
            selected.Add((name, Select(expression, alias, keys, bindings, BindReduction, columns, queries)));
        }

        _visible = names.Length;
        order = BindOrder(order, expressions, selected, (keys, columns, bindings), BindReduction);
        _outputs = selected.ToArray();
        (Order, _prepareGroup) = (Collate(SqlOrder.Bind(order, names), _outputs), BindOperands(queries, bindings));
        if (having.Length != 0)
        {
            _having = BindHaving(having, NameOutputs(bindings), compare, BindReduction, _binder.Outer, columns);
        }

        Func<object?[], object?> BindReduction(string expression, string? filter)
        {
            if (reductions.TryGetValue((expression, filter), out var known))
            {
                return known;
            }

            if (expression.StartsWith("GROUPING", StringComparison.OrdinalIgnoreCase))
            {
                return reductions[(expression, filter)] = SqlGrouping.Identifier(expression, keys, _sets, filter);
            }

            var item = _binder.Bind(expression, columns, filter) with { FilterSql = filter };
            var read = SqlPairedStats.Supports(item.Operation) ? BindStatistic(item, expression, filter, pairs ??= []) : BindScalar(item);
            var result = Declare(expression, item, SqlVariantAggregate.Wrap(expression, read));
            if (item.Application is not { Function.Volatility: ScalarVolatility.Volatile })
            {
                reductions[(expression, filter)] = result;
            }

            return result;
        }
    }

    /// <summary>Gets the order of visible output columns.</summary>
    internal SqlOrder[] Order { get; }

    /// <summary>Gets whether the projection must evaluate volatile expressions in source order.</summary>
    internal bool VolatileProjection { get; init; }

    /// <summary>Applies the grouped accumulator directly to list elements without creating a row stream.</summary>
    /// <param name="list">Source elements.</param>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <param name="read">Element reader.</param>
    /// <param name="separator">Delimiter for string aggregation.</param>
    /// <returns>Aggregate value for one input list.</returns>
    internal static object? ReduceList(System.Collections.IList list, string operation, Func<T, object?> read, string? separator)
    {
        var item = new Projection(operation, read, false, null, separator);
        State state = default;
        for (var i = 0; i < list.Count; i++)
        {
            state.Add(item, (T)list[i]!, SqlComparison.Values);
        }

        return Finish(item, state);
    }

    /// <summary>Finds the bound policy of an output field.</summary>
    /// <param name="name">Output label.</param>
    /// <returns>Explicit collation, if any.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTextPolicy Collation(string name) => OutputCollation(_outputs, name);

    /// <summary>Accumulates qualifying rows before projecting the result groups.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="filter">SQL predicate.</param>
    /// <param name="compare">SQL value comparison.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <param name="sink">Optional consumer of each completed output.</param>
    /// <returns>One result per group or a single global result.</returns>
    internal async ValueTask<List<Dictionary<string, object?>>> ReduceAsync(
        IAsyncEnumerable<T> source,
        Func<T, bool?>? filter,
        Comparison<object?> compare,
        CancellationToken cancellationToken,
        Action<Dictionary<string, object?>>? sink = null)
    {
        if (_sets is not null)
        {
            return await ReduceSetsAsync(source, filter, compare, sink, cancellationToken).ConfigureAwait(false);
        }

        if (filter is null && _keys.Count == 0 && _having is null && !_binder.RequiresScan && SqlSeries.Reducible(source) is { } series)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new object?[_items.Count];
            for (var index = 0; index < _items.Count; index++)
            {
                var item = _items[index];
                var operation = item.Operation;
                if (item.Terms is not null)
                {
                    operation = (operation == LastOperation) != item.Terms[0].Order.Descending ? "MAX" : "MIN";
                }

                values[index] = series.Reduce(operation, item.Quantile);
            }

            var results = new List<Dictionary<string, object?>>();
            await Publish(values, results, sink, cancellationToken).ConfigureAwait(false);
            return results;
        }

        return await ScanAsync(source, filter, compare, sink, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Finds output declarations known without reading any group.</summary>
    /// <returns>Positional declarations, or null when no output type is known.</returns>
    internal string?[]? Declarations()
    {
        string?[]? types = null;
        for (var index = 0; index < _visible; index++)
        {
            if (SqlStaticType.Of(_outputs[index].Read) is not { } type)
            {
                continue;
            }

            types ??= new string?[_visible];
            types[index] = type;
        }

        return types;
    }

    /// <summary>Initializes scope bindings and resolves output ordering.</summary>
    /// <param name="order">Unresolved ordering.</param>
    /// <param name="names">Projection names.</param>
    /// <param name="queries">Available subquery bindings.</param>
    /// <param name="binder">Initialized aggregate binder.</param>
    /// <returns>Resolved ordering.</returns>
    private static string InitializeBinder(string order, string[] names, SqlSubqueries? queries, out Binder binder)
    {
        binder = new Binder { Outer = queries?.Outer };
        return SqlProjection.OutputOrder(order, names);
    }

    /// <summary>Infers grouping columns from plain projections for GROUP BY ALL.</summary>
    /// <param name="group">Grouping clause.</param>
    /// <param name="names">Projected expressions.</param>
    /// <param name="columns">Input bindings, which take precedence over aliases.</param>
    /// <param name="sets">Expanded grouping sets, if any.</param>
    /// <returns>Ordered grouping identifiers.</returns>
    private static List<string> ResolveKeys(string group, string[] names, Dictionary<string, Func<T, object?>> columns, out int[][]? sets)
    {
        if (group.Length == 0)
        {
            sets = null;
            return [];
        }

        var aliases = new SqlGroupAlias(names, columns.ContainsKey);
        if (group.Contains('('))
        {
            var positions = new Dictionary<string, int>(names.Length, StringComparer.Ordinal);
            var grouping = new SqlGrouping(positions, aliases.Resolve);
            sets = grouping.Expand(group);
            return grouping.Keys;
        }

        sets = null;
        if (!group.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            var terms = SqlGrammar.Split(group);
            for (var index = 0; index < terms.Length; index++)
            {
                terms[index] = aliases.Resolve(terms[index]);
            }

            return [.. terms];
        }

        var service = SqlStatementBindings.Capture(columns);
        var keys = new List<string>();
        foreach (var name in names)
        {
            if (SqlGrammar.HasReduction(name) || service?.CallsAggregate(name) == true)
            {
                continue;
            }

            var alias = SqlGrammar.ColumnAlias.Match(name);
            keys.Add(alias.Success ? alias.Groups["input"].Value : name);
        }

        return keys;
    }

    /// <summary>Converts an accumulator to its SQL result, including empty input semantics.</summary>
    /// <param name="item">Bound projection.</param>
    /// <param name="state">Accumulated values.</param>
    /// <returns>Final scalar value.</returns>
    private static object? Finish(in Projection item, State state) => item.Operation == "LTTB"
        ? ((SqlLttb?)state.Selected)?.Result(item.ArgLimit, CancellationToken.None) ?? []
        : FinishValue(item, state);

    /// <summary>Finishes ordinary aggregate values.</summary>
    /// <param name="item">Projection.</param>
    /// <param name="state">State.</param>
    /// <returns>Result.</returns>
    private static object? FinishValue(in Projection item, State state) => item.Operation switch
    {
        CountOperation => state.Count,
        SqlBitStringAggregate.Name => ((SqlBitStringAggregate?)state.Selected)?.Result(),
        SqlApproxDistinct.Name => ((SqlApproxDistinct?)state.Selected)?.Result() ?? 0L,
        SqlEntropy.Name => ((SqlEntropy?)state.Selected)?.Result(state.Count, item.Distinct) ?? 0D,
        _ when SqlPairedStats.Supports(item.Operation) => SqlPairedStats.Read(state.Selected, item.Operation),
        _ when SqlArgExtrema.Supports(item.Operation) => ((SqlArgExtremaState<T>?)state.Selected)?.Result(),
        _ when state.Count == 0 => null,
        TextOperation when item.Separator is null => null,
        ModeOperation when item.Terms is not null => ((SqlOrderedValues<T>)state.Selected!).Mode(),
        SqlTopK.Name => ((TopK<object>)state.Selected!).Result(),
        SqlHistogram.Name or SqlHistogram.Exact => ((SqlHistogram)state.Selected!).Result(),
        ModeOperation => ((SqlMode)state.Selected!).Value,
        _ when item.Terms is not null && OrderedNumber(item.Operation) => ((SqlOrderedValues<T>)state.Selected!).Number(item.Operation),
        ProductOperation => ((SqlProduct)state.Selected!).Value,
        MedianOperation => ((SqlMedian)state.Selected!).Result(),
        "MAD" => ((SqlMad)state.Selected!).Result(),
        SqlDigest.Name => item.Quantile!.Estimate((SqlDigest)state.Selected!),
        _ when item.Quantile is { } quantile => quantile.Result((SqlQuantile.Sample)state.Selected!),
        _ when item.Terms is not null => ((SqlOrderedValues<T>)state.Selected!).Finish(item.Operation == ListOperation, item.Separator),
        TextOperation => state.Selected!.ToString(),
        _ when state.Selected is SqlBitAggregate bits => bits.Result,
        _ when state.Selected is SqlPreciseTotal precise => precise.Result(item.Operation, state.Count),
        _ when state.Selected is SqlDispersion statistic => statistic.Result(item.Operation, state.Count),
        _ when state.Selected is SqlMoments moments => moments.Result(item.Operation, state.Count),
        SqlDecimalAverage.Name => ((SqlDecimalAverage)state.Selected!).Result(state.Count),
        "SUM" => state.Sum.Value,
        AverageOperation => state.Sum.Average(state.Count),
        ListOperation => ((List<object?>)state.Selected!).AsReadOnly(),
        _ => state.Selected,
    };

    /// <summary>Identifies numerical reductions that depend on evaluation order.</summary>
    /// <param name="operation">Normalized name.</param>
    /// <returns>Whether to preserve an explicit local ordering.</returns>
    private static bool OrderedNumber(string operation) => operation == ProductOperation || SqlPreciseTotal.Supports(operation) || SqlMoments.Supports(operation);

    /// <summary>Applies the collation of each output to the sort keys that name it.</summary>
    /// <param name="order">Bound output ordering.</param>
    /// <param name="selectors">Bound result selectors.</param>
    /// <returns>The ordering.</returns>
    private static SqlOrder[] Collate(SqlOrder[] order, (string Name, Func<object?[], object?> Read)[] selectors)
    {
        for (var index = 0; index < order.Length; index++)
        {
            var key = order[index];
            order[index] = key.WithCollation(OutputCollation(selectors, key.Name));
        }

        return order;
    }

    /// <summary>Finds the policy carried by a projected value.</summary>
    /// <param name="selectors">Bound result selectors.</param>
    /// <param name="name">Output label, which callers have already resolved to a projected output.</param>
    /// <returns>Explicit collation, if any.</returns>
    private static SqlTextPolicy OutputCollation((string Name, Func<object?[], object?> Read)[] selectors, string name)
    {
        var index = 0;
        while (!StringComparer.OrdinalIgnoreCase.Equals(selectors[index].Name, name))
        {
            index++;
        }

        return SqlCollatedReader<object?[]>.Of(selectors[index].Read);
    }

    /// <summary>Finds a reduction's static result type, including finalized JSON documents.</summary>
    /// <param name="expression">Aggregate call.</param>
    /// <param name="item">Bound reduction.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Declaration(string expression, in Projection item)
    {
        if (SqlCountIf.IsCall(expression))
        {
            return SqlCountIf.Declaration;
        }

        if (SqlVariantAggregate.Supports(expression))
        {
            return "VARIANT";
        }

        return SqlJsonAggregate.Supports(expression) ? "JSON" : item.Declaration();
    }

    /// <summary>Attaches the result type to a bound reduction.</summary>
    /// <param name="expression">Aggregate call.</param>
    /// <param name="item">Bound reduction.</param>
    /// <param name="read">Result reader.</param>
    /// <returns>Typed reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Func<object?[], object?> Declare(string expression, in Projection item, Func<object?[], object?> read) => SqlCollatedReader<object?[]>.Inherit(
        Declaration(expression, item) is { } type ? SqlDeclaredReader<object?[]>.Bind(read, type) : SqlProjectionReader<object?[]>.Bind(read, item.StaticDeclaration()),
        item.Returned);

    /// <summary>Binds a grouped filter with lexical and local-name rules.</summary>
    /// <param name="having">Predicate text.</param>
    /// <param name="bindings">Grouped output bindings.</param>
    /// <param name="compare">SQL comparison.</param>
    /// <param name="reduce">Aggregate binder.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <param name="columns">Local input bindings.</param>
    /// <returns>Bound predicate.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Func<object?[], bool?> BindHaving(
        string having,
        Dictionary<string, Func<object?[], object?>> bindings,
        Comparison<object?> compare,
        Func<string, string?, Func<object?[], object?>> reduce,
        SqlCorrelation? outer,
        Dictionary<string, Func<T, object?>> columns) =>
        new SqlPredicate<object?[]>(new SqlExpression<object?[]>(having, bindings, true, reduce) { Outer = outer, LocalName = Local(columns) }, compare, false).Bind();

    /// <summary>Recognizes names belonging to this query before searching enclosing scopes.</summary>
    /// <param name="columns">Local input bindings.</param>
    /// <returns>Local name predicate.</returns>
    private static Func<string, bool> Local(Dictionary<string, Func<T, object?>> columns) => name =>
    {
        if (columns.ContainsKey(name))
        {
            return true;
        }

        var dot = name.IndexOf('.');
        if (dot < 0)
        {
            return false;
        }

        if (columns.TryGetValue(name[..dot], out var owner) && owner.Target is SqlStructReader<T>)
        {
            return true;
        }

        var prefix = name[..(dot + 1)];
        var found = false;
        foreach (var column in columns.Keys)
        {
            found |= column.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        return found;
    };

    /// <summary>Projects the original group key with its comparison policy.</summary>
    /// <param name="position">Key ordinal.</param>
    /// <param name="input">Bound input key.</param>
    /// <returns>Reader over completed groups.</returns>
    private static Func<object?[], object?> GroupReader(int position, Func<T, object?> input)
    {
        Func<object?[], object?> read = values => values[position];
        return SqlCollatedReader<object?[]>.Inherit(SqlStaticType.Attach(read, SqlStaticType.Of(input)), SqlCollatedReader<T>.Of(input));
    }

    /// <summary>Builds a group namespace only when there are subquery slots to bind.</summary>
    /// <param name="queries">Current query scope.</param>
    /// <param name="bindings">Completed keys.</param>
    /// <returns>Optional group operand reader.</returns>
    private Func<object?[], bool, CancellationToken, ValueTask>? BindOperands(SqlSubqueries? queries, Dictionary<string, Func<object?[], object?>> bindings) =>
        queries is { HasOperands: true } ? queries.BindGroups(NameOutputs(new(bindings, StringComparer.OrdinalIgnoreCase))) : null;

    /// <summary>Reuses exact grouping expressions and bypasses the scalar parser for simple reductions.</summary>
    /// <param name="expression">Unaliased projection.</param>
    /// <param name="alias">Projection alias match.</param>
    /// <param name="keys">Grouping expressions in slot order.</param>
    /// <param name="bindings">Column references.</param>
    /// <param name="reduce">Reduction binder.</param>
    /// <param name="columns">Names belonging to the local input.</param>
    /// <param name="queries">Original aliases for rewritten positional projections.</param>
    /// <returns>Completed group selector.</returns>
    private Func<object?[], object?> Select(
        string expression,
        System.Text.RegularExpressions.Match alias,
        List<string> keys,
        Dictionary<string, Func<object?[], object?>> bindings,
        Func<string, string?, Func<object?[], object?>> reduce,
        Dictionary<string, Func<T, object?>> columns,
        SqlSubqueries? queries)
    {
        var position = keys.IndexOf(expression);
        if (position >= 0)
        {
            return GroupReader(position, _keys[position]);
        }

        if (expression.IndexOf(')') == expression.Length - 1 && SqlGrammar.AggregateCall.IsMatch(expression))
        {
            return reduce(expression, null);
        }

        var output = SqlSubqueries.WrittenAlias(queries, alias.Success ? SqlIdentifier.Decode(alias.Groups["output"].Value) : null);
        return new SqlExpression<object?[]>(expression, bindings, true, reduce) { Outer = _binder.Outer, LocalName = Local(columns), OutputAlias = output }.Bind();
    }

    /// <summary>Resolves input keys and maps their positions in the completed group.</summary>
    /// <param name="keys">Grouping expressions.</param>
    /// <param name="columns">Input bindings.</param>
    /// <returns>Selectors for the grouping values.</returns>
    private Dictionary<string, Func<object?[], object?>> BindKeys(List<string> keys, Dictionary<string, Func<T, object?>> columns)
    {
        var bindings = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < keys.Count; index++)
        {
            var key = keys[index];
            var input = columns.TryGetValue(key, out var read) ? read : new SqlExpression<T>(key, columns) { Outer = _binder.Outer }.Bind();
            bindings[key] = GroupReader(index, input);
            _keys.Add(input);
        }

        return bindings;
    }

    /// <summary>Allocates a slot for one scalar reduction.</summary>
    /// <param name="item">Bound reduction.</param>
    /// <returns>Accessor for its final value.</returns>
    private Func<object?[], object?> BindScalar(in Projection item)
    {
        var position = _keys.Count + _items.Count;
        _items.Add(item);
        return values => values[position];
    }

    /// <summary>Shares one accumulator for identical arguments, filters and distinct policies.</summary>
    /// <param name="item">Paired reduction.</param>
    /// <param name="expression">Complete call including any local ordering.</param>
    /// <param name="filter">Local predicate.</param>
    /// <param name="pairs">Positions already bound for this query.</param>
    /// <returns>Accessor for the requested statistic.</returns>
    private Func<object?[], object?> BindStatistic(
        in Projection item,
        string expression,
        string? filter,
        Dictionary<(string Arguments, string? Filter, bool Weighted), int> pairs)
    {
        var key = (expression[expression.IndexOf('(')..], filter, SqlPairedStats.IsWeighted(item.Operation));
        if (!pairs.TryGetValue(key, out var slot))
        {
            slot = _keys.Count + _items.Count;
            pairs.Add(key, slot);
            _items.Add(item);
        }

        var operation = item.Operation;
        return values => SqlPairedStats.Read(values[slot], operation);
    }

    /// <summary>Evaluates the select list over the finished key and reduction slots.</summary>
    /// <param name="values">Reusable slots for this group.</param>
    /// <returns>Projected output row.</returns>
    private Dictionary<string, object?> Project(object?[] values)
    {
        var result = new Dictionary<string, object?>(_outputs.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var output in _outputs)
        {
            result.Add(output.Name, output.Read(values));
        }

        return result;
    }

    /// <summary>Reads each grouping expression once per input row.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="key">Reusable key buffer.</param>
    private void ReadKeys(T row, object?[] key)
    {
        for (var index = 0; index < _keys.Count; index++)
        {
            key[index] = _keys[index](row);
        }
    }

    /// <summary>Updates the target group without storing the source row.</summary>
    /// <param name="groups">State by grouping key.</param>
    /// <param name="key">Reusable scratch key.</param>
    /// <param name="row">Current input.</param>
    /// <param name="compare">Value comparison.</param>
    /// <param name="budget">Group count shared by the scan.</param>
    /// <returns>A fresh scratch key only when the existing key was retained.</returns>
    private object?[] Accumulate(Dictionary<object?[], State[]> groups, object?[] key, T row, Comparison<object?> compare, ref GroupBudget budget)
    {
        if (budget.Full && !groups.ContainsKey(key))
        {
            budget.Reserve();
        }

        ref var states = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(groups, key, out var exists);
        if (!exists)
        {
            budget.Reserve();
        }

        states ??= new State[_items.Count];

        // Projections are large, so read them in place for every row.
        var items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_items);
        for (var index = 0; index < items.Length; index++)
        {
            ref readonly var item = ref items[index];
            if (item.Accepts(row))
            {
                if (item.Application is { } application)
                {
                    states[index].Update(application, row, budget.Applications!);
                }
                else
                {
                    states[index].Add(item, row, compare, budget.Inputs?[index]);
                }
            }
        }

        return exists ? key : new object?[key.Length];
    }

    /// <summary>Retains a running reduction across recursive generations.</summary>
    internal record struct Payload
    {
        /// <summary>Bound column and reduction policy.</summary>
        private readonly Projection _item;

        /// <summary>Accumulator private to one key.</summary>
        private State _state;

        /// <summary>Initializes a new instance of the <see cref="Payload"/> struct.</summary>
        /// <param name="expression">Single-column reduction.</param>
        /// <param name="columns">Recursive output schema.</param>
        internal Payload(string expression, Dictionary<string, Func<T, object?>> columns) => _item = default(Binder).Bind(expression, columns, null);

        /// <summary>Gets a value indicating whether the reduction retains individual inputs.</summary>
        internal readonly bool BuffersInputs => _item.BuffersInputs;

        /// <summary>Gets a value indicating whether the state fits a fixed set of transient cells.</summary>
        internal readonly bool Spillable => !_item.BuffersInputs && (SpillOperations.Contains(_item.Operation) || _item.IsDispersion);

        /// <summary>Resolves the output declaration before reading any group.</summary>
        /// <param name="expression">Bound aggregate expression.</param>
        /// <returns>Result declaration when known.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal readonly string? ResultType(string expression) => SqlAggregate<T>.Declaration(expression, _item);

        /// <summary>Consumes a candidate, including repeated keys within one generation.</summary>
        /// <param name="row">Input candidate.</param>
        /// <param name="budget">Shared counter for retained measure inputs.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Add(T row, SqlReductionBudget? budget = null) => _state.Add(_item, row, SqlComparison.Values, budget);

        /// <summary>Captures a spillable reduction without finishing it.</summary>
        /// <returns>Cells accepted by the transient row encoding.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal readonly object?[] Save() => _state.Save();

        /// <summary>Replaces the private state with a captured reduction.</summary>
        /// <param name="cells">Cells produced by <see cref="Save"/>.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Load(object?[] cells) => _state.Load(cells);

        /// <summary>Captures an immutable value for the next generation.</summary>
        /// <returns>Reduced payload.</returns>
        internal readonly object? Result() => _state.Selected is List<object?> list ? Array.AsReadOnly(list.ToArray()) : Finish(_item, _state);
    }

    /// <summary>Tracks the active range of one window aggregate per enumeration.</summary>
    internal partial record struct Window
    {
        /// <summary>Final JSON result wrapper.</summary>
        private readonly Func<object?, object?> _json;

        /// <summary>Bound aggregate input.</summary>
        private readonly Projection _item;

        /// <summary>Accumulator before the excluded interval.</summary>
        private WindowRange _left;

        /// <summary>Accumulator after the excluded interval.</summary>
        private WindowRange _right;

        /// <summary>Cached result shared by peers.</summary>
        private object? _result;

        /// <summary>Whether the cached result represents the current unsplit range.</summary>
        private bool _hasResult;

        /// <summary>Initializes a new instance of the <see cref="Window"/> struct.</summary>
        /// <param name="name">Output label.</param>
        /// <param name="function">Aggregate name.</param>
        /// <param name="args">Aggregate arguments.</param>
        /// <param name="filter">Optional predicate.</param>
        /// <param name="columns">Source bindings.</param>
        /// <param name="outer">Enclosing lexical scope.</param>
        internal Window(string name, string function, string args, string? filter, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
        {
            Name = name;
            _json = SqlVariantAggregate.Supports(function) ? SqlVariantAggregate.Finalizer(function) : SqlJsonAggregate.Finalizer(function);
            var expression = args.Length == 0 && function.Equals(CountOperation, StringComparison.OrdinalIgnoreCase)
                ? "COUNT(*)"
                : $"{function}({args})";
            _item = new Binder { Outer = outer }.Bind(expression, columns, filter);
            Declaration = SqlAggregate<T>.Declaration(expression, _item) ?? _item.StaticDeclaration();
            _left.Lower = -1;
            _left.Upper = -1;
        }

        /// <summary>Gets the output label.</summary>
        internal readonly string Name { get; }

        /// <summary>Gets the static result declaration derived from the original aggregate call.</summary>
        internal readonly string? Declaration { get; }

        /// <summary>Gets the collation of the result.</summary>
        internal readonly SqlTextPolicy Policy => _item.Returned;

        /// <summary>Advances both frame edges and snapshots mutable list results.</summary>
        /// <param name="frame">Current row and frame bounds.</param>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Value at the current position.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal object? Evaluate(in SqlWindowCall<T>.Frame frame, CancellationToken token) => _json(EvaluateCore(frame, token));

        /// <summary>Computes the current aggregate frame.</summary>
        /// <param name="frame">Current frame.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Frame aggregate.</returns>
        private object? EvaluateCore(in SqlWindowCall<T>.Frame frame, CancellationToken token)
        {
            if (frame.Gap.Count != 0 && !_item.Invertible)
            {
                return ReduceVisible(frame, token);
            }

            var split = _item.Invertible ? frame.Gap.Start : frame.Upper;
            if (split != frame.Upper)
            {
                _hasResult = false;
                _left.Move(_item, frame, frame.Lower, split, token);
                _right.Move(_item, frame, frame.Gap.End, frame.Upper, token);
                var combined = _left.Value;
                var right = _right.Value;
                combined.Merge(right.Count, right.Sum);
                if (frame.Gap.Keep >= 0)
                {
                    combined.Include(_item, frame.At(frame.Gap.Keep));
                }

                return Finish(_item, combined);
            }

            if (!_hasResult || _left.Lower != frame.Lower || _left.Upper != frame.Upper)
            {
                _left.Move(_item, frame, frame.Lower, frame.Upper, token);
                _result = _left.Value.Selected is List<object?> list ? Array.AsReadOnly(list.ToArray()) : Finish(_item, _left.Value);
                _hasResult = true;
            }

            return _result;
        }

        /// <summary>Accumulates only visible rows when a reduction cannot be merged.</summary>
        /// <param name="frame">Current row and bounds.</param>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Reduced value.</returns>
        private readonly object? ReduceVisible(in SqlWindowCall<T>.Frame frame, CancellationToken token)
        {
            State state = default;
            for (var index = 0; index < frame.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                state.Include(_item, frame.At(frame.Gap.Map(frame.Lower + index)));
            }

            return Finish(_item, state);
        }
    }

    /// <summary>One contiguous segment of a moving frame.</summary>
    private struct WindowRange
    {
        /// <summary>Running state.</summary>
        private State _value;

        /// <summary>Gets a snapshot of the current segment.</summary>
        internal readonly State Value => _value;

        /// <summary>Gets or sets the first included position.</summary>
        internal int Lower { get; set; }

        /// <summary>Gets or sets the exclusive upper bound.</summary>
        internal int Upper { get; set; }

        /// <summary>Moves the bounds, rebuilding state when either edge retreats.</summary>
        /// <param name="item">Aggregate input.</param>
        /// <param name="frame">Sorted rows.</param>
        /// <param name="lower">Next first position.</param>
        /// <param name="upper">Next exclusive end.</param>
        /// <param name="token">Query cancellation.</param>
        internal void Move(in Projection item, in SqlWindowCall<T>.Frame frame, int lower, int upper, CancellationToken token)
        {
            if (lower < Lower || upper < Upper || (Lower != lower && (lower >= Upper || !item.Invertible)))
            {
                _value = default;
                Lower = lower;
                Upper = lower;
            }

            while (Lower < lower)
            {
                token.ThrowIfCancellationRequested();
                var row = frame.At(Lower);
                if (item.Filter is null || item.Filter(row) == true)
                {
                    _value.Remove(item, row);
                }

                Lower++;
            }

            while (Upper < upper)
            {
                token.ThrowIfCancellationRequested();
                _value.Include(item, frame.At(Upper));
                Upper++;
            }
        }
    }

    /// <summary>Resolves a reduction and records whether input scanning is necessary.</summary>
    private partial struct Binder
    {
        /// <summary>JSON array aggregate name.</summary>
        private const string JsonArrayOperation = "JSON_GROUP_ARRAY";

        /// <summary>Combined JSON schema aggregate.</summary>
        private const string JsonStructureOperation = "JSON_GROUP_STRUCTURE";

        /// <summary>Shared non-null sentinel for COUNT(*).</summary>
        private static readonly object Wildcard = new();

        /// <summary>Gets the shared argument reader of COUNT(*).</summary>
        internal static Func<T, object?> AllRows { get; } = static _ => Wildcard;

        /// <summary>Gets an optional enclosing lexical scope.</summary>
        internal SqlCorrelation? Outer { get; init; }

        /// <summary>Gets a value indicating whether series shortcuts are unavailable.</summary>
        internal bool RequiresScan { get; private set; }

        /// <summary>Resolves aliases for the arithmetic mean.</summary>
        /// <param name="operation">Uppercase reduction name.</param>
        /// <returns>Canonical operation name.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static string CanonicalReduction(string operation) => operation == "MEAN" ? AverageOperation : operation;

        /// <summary>Routes associated extrema and ranked ordinary extrema to bounded selection.</summary>
        /// <param name="operation">Aggregate name.</param>
        /// <param name="argument">Arguments without local ordering.</param>
        /// <returns>Whether selection requires a comparison key.</returns>
        private static bool IsExtrema(string operation, string argument) =>
            SqlArgExtrema.Supports(operation)
            || (operation is "MIN" or "MAX" && argument.Contains(',') && SqlGrammar.Split(argument).Length > 1);

        /// <summary>Rejects explicit value quantifiers applied to wildcard input.</summary>
        /// <param name="match">Recognized aggregate call.</param>
        /// <param name="argument">Unbound aggregate argument.</param>
        /// <exception cref="FormatException">ALL is applied to a wildcard.</exception>
        private static void ValidateQuantifier(System.Text.RegularExpressions.Match match, string argument)
        {
            var all = match.Groups["all"].Success;
            if (!all && !match.Groups["distinct"].Success)
            {
                return;
            }

            var span = argument.AsSpan().Trim();
            var end = 0;
            while (end < span.Length && !char.IsWhiteSpace(span[end]))
            {
                end++;
            }

            var first = span[..end];
            if ((all && span.SequenceEqual("*")) || first.Equals("ALL", StringComparison.OrdinalIgnoreCase) || first.Equals("DISTINCT", StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("Expected a single aggregate quantifier followed by a value expression.");
            }
        }

        /// <summary>Identifies reductions that accept a complete Boolean predicate.</summary>
        /// <param name="operation">Function name.</param>
        /// <returns>Whether predicate binding applies.</returns>
        private static bool IsBoolean(string operation) => operation is "COUNTIF" or "COUNT_IF" or AllOperation or "BOOL_OR";

        /// <summary>Recognizes either stored spelling without allocating a normalized copy.</summary>
        /// <param name="type">Declared column type.</param>
        /// <returns>Whether the selector returns Boolean values.</returns>
        private static bool IsBooleanColumn(string? type) =>
            string.Equals(type, "BOOLEAN", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "BOOL", StringComparison.OrdinalIgnoreCase);

        /// <summary>Checks JSON aggregate names.</summary>
        /// <param name="operation">Aggregate name.</param>
        /// <returns>Whether JSON aggregation applies.</returns>
        private static bool Collection(string operation) =>
            operation is JsonArrayOperation or "JSON_GROUP_OBJECT" or JsonStructureOperation || SqlVariantAggregate.Supports(operation);

        /// <summary>Binds JSON aggregation through the text accumulator.</summary>
        /// <param name="operation">Aggregate name.</param>
        /// <param name="argument">Arguments.</param>
        /// <param name="columns">Input bindings.</param>
        /// <param name="distinct">Distinct modifier.</param>
        /// <param name="filter">Filter modifier.</param>
        /// <param name="order">Ordering modifier.</param>
        /// <param name="outer">Enclosing scope.</param>
        /// <returns>Text accumulation projection.</returns>
        /// <exception cref="FormatException">Invalid arguments.</exception>
        private static Projection BindJson(string operation, string argument, Dictionary<string, Func<T, object?>> columns, bool distinct, Func<T, bool?>? filter, string? order, SqlCorrelation? outer)
        {
            const int pair = 2;
            var parts = SqlGrammar.Split(argument);
            var array = operation != "JSON_GROUP_OBJECT";
            if (parts.Length != (array ? 1 : pair) || distinct || order is not null || (filter is not null && operation != JsonStructureOperation))
            {
                throw new FormatException("Invalid JSON aggregate arguments or modifiers.");
            }

            var readers = new List<Func<T, object?>>();
            foreach (var part in parts)
            {
                readers.Add(new SqlExpression<T>(part, columns) { Outer = outer }.Bind());
            }

            return new(TextOperation, operation == JsonStructureOperation ? row => readers[0](row) : SqlJsonAggregate.Reader(array, readers), false, filter, ",");
        }

        /// <summary>Binds value-associated extrema and optional tie ordering.</summary>
        /// <param name="operation">Function name.</param>
        /// <param name="argument">Argument expressions.</param>
        /// <param name="columns">Input bindings.</param>
        /// <param name="distinct">Whether to skip duplicate pairs.</param>
        /// <param name="filter">Optional filter.</param>
        /// <param name="order">Optional tie ordering.</param>
        /// <param name="outer">Enclosing lexical scope.</param>
        /// <returns>Bound projection.</returns>
        /// <exception cref="FormatException">Invalid argument count or limit.</exception>
        private static Projection BindArgExtrema(
            string operation,
            string argument,
            Dictionary<string, Func<T, object?>> columns,
            bool distinct,
            Func<T, bool?>? filter,
            string? order,
            SqlCorrelation? outer)
        {
            var parts = SqlGrammar.Split(argument);
            var ranked = operation is "MIN" or "MAX";
            var limit = SqlExtremaLimit.Bind(operation, parts, ranked);
            var key = ranked ? parts[0] : parts[1];
            var read = new SqlExpression<T>(parts[0], columns) { Outer = outer }.Bind();
            var terms = order is null ? null : SqlOrderedValues<T>.Bind(order, columns, parts[0], distinct, key, outer);
            return new(
                ranked ? $"ARG_{operation}" : operation,
                read,
                distinct,
                filter,
                Terms: terms,
                Second: ranked ? read : new SqlExpression<T>(key, columns) { Outer = outer }.Bind(),
                ArgLimit: limit);
        }

        /// <summary>Recognizes paired statistics and optional histogram bounds.</summary>
        /// <param name="operation">Aggregate name.</param>
        /// <param name="argument">Bound argument text.</param>
        /// <returns>Whether two arguments are required.</returns>
        private static bool Paired(string operation, string argument) =>
            operation is SqlTopK.Name or SqlHistogram.Exact || SqlPairedStats.Supports(operation)
            || (operation == SqlHistogram.Name && SqlGrammar.Split(argument).Length > 1);

        /// <summary>Binds paired statistics without creating a tuple per input row.</summary>
        /// <param name="operation">Reduction name.</param>
        /// <param name="argument">Dependent and independent expressions.</param>
        /// <param name="columns">Input bindings.</param>
        /// <param name="distinct">Whether to deduplicate pairs.</param>
        /// <param name="filter">Local filter.</param>
        /// <param name="order">Optional local ordering.</param>
        /// <param name="outer">Enclosing lexical scope.</param>
        /// <returns>Bound pair.</returns>
        /// <exception cref="FormatException">Invalid argument count.</exception>
        private static Projection BindPair(
            string operation,
            string argument,
            Dictionary<string, Func<T, object?>> columns,
            bool distinct,
            Func<T, bool?>? filter,
            string? order,
            SqlCorrelation? outer)
        {
            var parts = SqlGrammar.Split(argument);
            if (parts.Length != 2)
            {
                throw new FormatException("Expected two expressions for a paired statistic.");
            }

            var ordered = order is null ? null : SqlOrderedValues<T>.Bind(order, columns, parts[0], distinct, parts[1], outer);
            var terms = SqlPairedStats.IsWeighted(operation) ? ordered : null;
            var first = new SqlExpression<T>(parts[0], columns) { Outer = outer }.Bind();
            var second = new SqlExpression<T>(parts[1], columns) { Outer = outer }.Bind();
            if (SqlHistogram.Supports(operation))
            {
                SqlHistogram.Align(ref first, ref second);
            }

            return new(operation, first, distinct, filter, Terms: terms, Second: second);
        }

        /// <summary>Identifies reductions without an endpoint formula for generated series.</summary>
        /// <param name="operation">Normalized aggregate name.</param>
        /// <returns>Whether every input must be visited.</returns>
        private static bool NeedsRows(string operation) =>
            operation is ListOperation or TextOperation or SqlQuantile.ReservoirName or SqlDigest.Name or SqlHistogram.Name || SqlBitAggregate.Supports(operation);

        /// <summary>Separates a constant string delimiter from the input expression.</summary>
        /// <param name="operation">Aggregate function.</param>
        /// <param name="argument">Argument list replaced by the input expression.</param>
        /// <returns>Decoded separator or null for other reductions.</returns>
        /// <exception cref="FormatException">Invalid argument count or nonconstant separator.</exception>
        private static string? Delimiter(string operation, ref string argument)
        {
            if (operation is not (TextOperation or "GROUP_CONCAT" or "LISTAGG"))
            {
                return null;
            }

            var parts = SqlGrammar.Split(argument);
            argument = parts[0];
            if (parts.Length == 1)
            {
                return ",";
            }

            const int pair = 2;
            if (parts.Length != pair || !SqlGrammar.ScalarLiteral.IsMatch(parts[1]))
            {
                throw new FormatException("Expected a single constant separator.");
            }

            var literal = SqlConstants.ConvertLiteral(parts[1]);
            return literal is null ? null : SqlMath.Text(literal);
        }

        /// <summary>Binds the single order expression as the input to an ordered-set reduction.</summary>
        /// <param name="match">Normalized ordered-set call.</param>
        /// <param name="columns">Input columns.</param>
        /// <param name="filter">Optional local predicate.</param>
        /// <returns>Bound mode or percentile.</returns>
        /// <exception cref="FormatException">Invalid fraction, function or order key.</exception>
        private Projection BindOrderedSet(System.Text.RegularExpressions.Match match, Dictionary<string, Func<T, object?>> columns, Func<T, bool?>? filter)
        {
            var order = match.Groups["order"].Value;
            if (SqlGrammar.Split(order).Length != 1)
            {
                throw new FormatException("Expected a single ordered-set key.");
            }

            var term = SqlGrammar.OrderTerm.Match(order);
            var key = term.Groups["key"].Value;
            var parameter = match.Groups["parameter"].Value;
            var operation = match.Groups["function"].Value;
            if (operation == ModeOperation)
            {
                if (parameter.Length != 0)
                {
                    throw new FormatException("Ordered mode takes no arguments.");
                }

                var item = BindValue(operation, key, columns, false, filter);
                return BindOrdering(item, key, order, columns);
            }

            var read = new SqlExpression<int>(parameter, [], predicate: true).Bind();
            var kind = operation == "PERCENTILE_CONT" ? "QUANTILE_CONT" : "QUANTILE_DISC";
            var descending = term.Groups["direction"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
            var quantile = new SqlQuantile(kind, read(0), descending);
            return BindValue(kind, key, columns, false, filter) with { Quantile = quantile };
        }

        /// <summary>Validates local ordering and retains it for order-sensitive reductions.</summary>
        /// <param name="item">Input projection.</param>
        /// <param name="argument">Argument expression.</param>
        /// <param name="order">Local ordering.</param>
        /// <param name="columns">Input bindings.</param>
        /// <returns>Ordered projection.</returns>
        private Projection BindOrdering(in Projection item, string argument, string? order, Dictionary<string, Func<T, object?>> columns)
        {
            if (order is null)
            {
                return item;
            }

            var terms = SqlOrderedValues<T>.Bind(order, columns, argument, item.Distinct, outer: Outer);
            if (OrderedNumber(item.Operation))
            {
                RequiresScan = true;
                return item with { Terms = terms };
            }

            if (item.Operation is FirstOperation or LastOperation or "ANY_VALUE" or ModeOperation or ListOperation or TextOperation)
            {
                RequiresScan |= terms is not [{ Read: null }];
                return item with { Terms = terms };
            }

            return item;
        }

        /// <summary>Normalizes aliases and binds Boolean arguments as complete predicates.</summary>
        /// <param name="operation">Function name.</param>
        /// <param name="argument">Input expression.</param>
        /// <param name="columns">Input bindings.</param>
        /// <param name="distinct">Whether to deduplicate inputs.</param>
        /// <param name="filter">Local aggregate predicate.</param>
        /// <returns>Reduction over input rows.</returns>
        /// <exception cref="FormatException">Wildcard argument outside a row count.</exception>
        private Projection BindValue(string operation, string argument, Dictionary<string, Func<T, object?>> columns, bool distinct, Func<T, bool?>? filter)
        {
            if (argument == "*")
            {
                if (operation != CountOperation || distinct)
                {
                    throw new FormatException("Only COUNT accepts a wildcard.");
                }

                return new(operation, AllRows, false, filter);
            }

            if (IsBoolean(operation))
            {
                RequiresScan = true;
                return BindBoolean(operation, argument, columns, distinct, filter);
            }

            operation = operation switch
            {
                "ARBITRARY" => FirstOperation,
                "ARRAY_AGG" => ListOperation,
                "GROUP_CONCAT" or "LISTAGG" => TextOperation,
                "SUM_NO_OVERFLOW" => "SUM",
                _ => operation,
            };

            RequiresScan |= operation == SqlDecimalAverage.Name || SqlPreciseTotal.Supports(operation) || NeedsRows(operation);

            return new(operation, Argument(argument, columns), distinct, filter);
        }

        /// <summary>Binds a typed collection reduction.</summary>
        /// <param name="operation">Collection name.</param>
        /// <param name="argument">Input expressions.</param>
        /// <param name="columns">Available columns.</param>
        /// <param name="distinct">Whether to deduplicate observations.</param>
        /// <param name="predicate">Row filter.</param>
        /// <param name="order">Ordering clause.</param>
        /// <returns>Bound list projection.</returns>
        /// <exception cref="FormatException">Invalid arguments.</exception>
        private Projection BindCollection(string operation, string argument, Dictionary<string, Func<T, object?>> columns, bool distinct, Func<T, bool?>? predicate, string? order)
        {
            if (!SqlVariantAggregate.Supports(operation))
            {
                return BindJson(operation, argument, columns, distinct, predicate, order, Outer);
            }

            const int pair = 2;
            var parts = SqlGrammar.Split(argument);
            var array = operation == "VARIANT_GROUP_ARRAY";
            if (parts.Length != (array ? 1 : pair))
            {
                throw new FormatException("Invalid VARIANT aggregate arguments or modifiers.");
            }

            var first = Argument(parts[0], columns);
            var second = array ? null : Argument(parts[1], columns);
            var item = new Projection(ListOperation, SqlVariantAggregate.Reader(first, second, distinct), distinct, predicate);
            return BindOrdering(item, argument, order, columns);
        }

        /// <summary>Binds triangle sampling arguments.</summary>
        /// <param name="argument">Arguments.</param>
        /// <param name="columns">Bindings.</param>
        /// <param name="distinct">Distinct modifier.</param>
        /// <param name="predicate">Filter.</param>
        /// <param name="order">Ordering.</param>
        /// <returns>Projection.</returns>
        /// <exception cref="FormatException">Unsupported arguments.</exception>
        private Projection BindLttb(string argument, Dictionary<string, Func<T, object?>> columns, bool distinct, Func<T, bool?>? predicate, string? order)
        {
            var parts = SqlGrammar.Split(argument);
            if (distinct || parts.Length != SqlLttb.Minimum || (order is not null && !string.Equals(order.Trim(), parts[0], StringComparison.OrdinalIgnoreCase)))
            {
                throw new FormatException("LTTB requires x, y, n and optional ORDER BY x.");
            }

            return new("LTTB", Argument(parts[0], columns), false, predicate, Second: Argument(parts[1], columns), ArgLimit: SqlLttb.BindCount(parts[2]));
        }

        /// <summary>Binds Boolean reductions through numeric or ordered accumulators.</summary>
        /// <param name="operation">Function name.</param>
        /// <param name="argument">Predicate expression.</param>
        /// <param name="columns">Input bindings.</param>
        /// <param name="distinct">Whether to deduplicate inputs.</param>
        /// <param name="filter">Aggregate row filter.</param>
        /// <returns>Bound Boolean reduction.</returns>
        private Projection BindBoolean(string operation, string argument, Dictionary<string, Func<T, object?>> columns, bool distinct, Func<T, bool?>? filter)
        {
            var reduction = operation == AllOperation ? "MIN" : "MAX";
            if (operation is AllOperation or "BOOL_OR" && columns.TryGetValue(argument, out var read) && IsBooleanColumn(SqlTypeInspection.Declaration(read)))
            {
                return new(reduction, read, distinct, filter);
            }

            var evaluate = new SqlPredicate<T>(new SqlExpression<T>(argument, columns, true) { Outer = Outer }, SqlComparison.Values, false).Bind();
            if (operation is "COUNTIF" or "COUNT_IF")
            {
                return new(CountOperation, row => evaluate(row) == true ? SqlComparison.Box(true) : null, distinct, filter);
            }

            return new(reduction, SqlDeclaredReader<T>.Bind(row => SqlComparison.Box(evaluate(row)), "BOOLEAN"), distinct, filter);
        }

        /// <summary>Disables endpoint reductions when evaluating a transformed argument.</summary>
        /// <param name="expression">Argument expression.</param>
        /// <param name="columns">Input bindings.</param>
        /// <returns>Bound value accessor.</returns>
        private Func<T, object?> Argument(string expression, Dictionary<string, Func<T, object?>> columns)
        {
            if (columns.TryGetValue(expression, out var read))
            {
                return read;
            }

            RequiresScan = true;
            return new SqlExpression<T>(expression, columns) { Outer = Outer }.Bind();
        }
    }

    /// <summary>Stores a running reduction.</summary>
    private partial struct State
    {
        /// <summary>Seen inputs for distinct reductions.</summary>
        private HashSet<object?>? _seen;

        /// <summary>Numeric accumulator.</summary>
        private SqlSum _sum;

        /// <summary>Gets the number of accepted rows.</summary>
        public long Count { get; private set; }

        /// <summary>Gets the accumulated numeric value.</summary>
        public readonly SqlSum Sum => _sum;

        /// <summary>Gets the selected scalar or collected list.</summary>
        public object? Selected { get; private set; }

        /// <summary>Combines numeric totals for disjoint segments.</summary>
        /// <param name="count">Following segment count.</param>
        /// <param name="sum">Following segment sum.</param>
        public void Merge(long count, SqlSum sum)
        {
            Count += count;
            _sum.Merge(sum);
        }

        /// <summary>Applies the local filter before adding a row.</summary>
        /// <param name="item">Bound aggregate.</param>
        /// <param name="row">Source row.</param>
        public void Include(in Projection item, T row)
        {
            if (item.Filter is null || item.Filter(row) == true)
            {
                Add(item, row, SqlComparison.Values);
            }
        }

        /// <summary>Consumes one value according to the aggregate null policy.</summary>
        /// <param name="item">Bound aggregate.</param>
        /// <param name="row">Current input row.</param>
        /// <param name="compare">SQL comparison.</param>
        /// <param name="budget">Shared retained input counter.</param>
        public void Add(in Projection item, T row, Comparison<object?> compare, SqlReductionBudget? budget = null)
        {
            var value = item.Read(row);
            if (item.Operation == "LTTB")
            {
                ((SqlLttb)(Selected ??= new SqlLttb())).Add(value, item.Second!(row), budget);
                return;
            }

            AddValue(item, value, row, compare, budget);
        }

        /// <summary>Removes a previously counted input from a sliding numeric aggregate.</summary>
        /// <param name="item">Bound aggregate.</param>
        /// <param name="row">Expired row.</param>
        public void Remove(in Projection item, T row)
        {
            var value = item.Read(row);
            if (value is null)
            {
                return;
            }

            Count--;
            if (item.Operation != CountOperation)
            {
                _sum.Add(value, true);
            }
        }

        /// <summary>Resolves boundaries once per group at the first accepted observation.</summary>
        /// <param name="item">Bound histogram.</param>
        /// <param name="value">Current key.</param>
        /// <param name="row">Source row.</param>
        /// <param name="budget">Shared histogram counter.</param>
        private void AddHistogram(in Projection item, object? value, T row, SqlReductionBudget? budget)
        {
            if (value is null)
            {
                return;
            }

            Count++;
            Selected ??= new SqlHistogram(value, item.Second is { } bins ? SqlList.List(bins(row)!) : null, item.Operation == SqlHistogram.Exact, budget);
            ((SqlHistogram)Selected).Add(value, item.Distinct, budget);
        }

        /// <summary>Updates a statistic only for complete pairs.</summary>
        /// <param name="item">Bound reduction.</param>
        /// <param name="y">Dependent value.</param>
        /// <param name="second">Independent value reader.</param>
        /// <param name="row">Current input row.</param>
        /// <param name="budget">Shared retained input counter.</param>
        private void AddPair(in Projection item, object? y, Func<T, object?> second, T row, SqlReductionBudget? budget)
        {
            var x = ReferenceEquals(second, item.Read) ? y : second(row);
            if (item.Operation == SqlTopK.Name)
            {
                if (Accept(item, y, budget))
                {
                    Count++;
                    ((TopK<object>)(Selected ??= SqlTopK.Create(x))).Add(y!);
                }

                return;
            }

            AddStatisticPair(item, y, x, row, budget);
        }

        /// <summary>Accumulates ordinary aggregates.</summary>
        /// <param name="item">Projection.</param>
        /// <param name="value">Input.</param>
        /// <param name="row">Row.</param>
        /// <param name="compare">Comparator.</param>
        /// <param name="budget">Shared retained input counter.</param>
        private void AddValue(in Projection item, object? value, T row, Comparison<object?> compare, SqlReductionBudget? budget)
        {
            if (SqlHistogram.Supports(item.Operation))
            {
                AddHistogram(item, value, row, budget);
                return;
            }

            if (item.Second is { } second)
            {
                AddPair(item, value, second, row, budget);
                return;
            }

            if (!Accept(item, value, budget))
            {
                return;
            }

            Count++;
            if (item.Operation == SqlEntropy.Name)
            {
                ((SqlEntropy)(Selected ??= new SqlEntropy())).Add(value!, budget);
                return;
            }

            AddAccepted(item, value, row, compare, budget);
        }

        /// <summary>Accumulates paired statistics and value-associated extrema.</summary>
        /// <param name="item">Bound reduction.</param>
        /// <param name="y">Dependent value.</param>
        /// <param name="x">Independent value.</param>
        /// <param name="row">Current input row.</param>
        /// <param name="budget">Retained inputs shared across groups.</param>
        private void AddStatisticPair(in Projection item, object? y, object? x, T row, SqlReductionBudget? budget)
        {
            if (SqlArgExtrema.Supports(item.Operation))
            {
                ((SqlArgExtremaState<T>)(Selected ??= new SqlArgExtremaState<T>(item.Operation, item.ArgLimit, item.Distinct, item.Terms, item.Order))).Add(y, x, row, budget);
                return;
            }

            if (y is null || x is null)
            {
                return;
            }

            if (SqlPairedStats.IsWeighted(item.Operation))
            {
                if (item.Terms is { } terms)
                {
                    ((SqlWeightedOrdered<T>)(Selected ??= new SqlWeightedOrdered<T>(terms, item.Distinct))).Add(row, y, x, budget);
                }
                else
                {
                    ((SqlWeightedAverage)(Selected ??= new SqlWeightedAverage())).Add(y, x, item.Distinct, budget);
                }

                return;
            }

            var paired = (SqlPairedStats)(Selected ??= new SqlPairedStats());
            paired.Add(y, x, item.Distinct, budget);
        }

        /// <summary>Accumulates one accepted value in input order.</summary>
        /// <param name="item">Bound reduction.</param>
        /// <param name="value">Input value.</param>
        /// <param name="compare">SQL comparison.</param>
        private void AddUnordered(in Projection item, object? value, Comparison<object?> compare)
        {
            var operation = item.Operation;
            if (operation == SqlBitStringAggregate.Name)
            {
                ((SqlBitStringAggregate)(Selected ??= new SqlBitStringAggregate(item.Separator))).Add(value!);
            }
            else if (operation == TextOperation)
            {
                var builder = (StringBuilder)(Selected ??= new StringBuilder());
                if (Count > 1)
                {
                    _ = builder.Append(item.Separator);
                }

                _ = builder.Append(SqlMath.Text(value));
            }
            else if (operation is "SUM" or AverageOperation)
            {
                _sum.Add(value!, false);
            }
            else if (operation == ListOperation)
            {
                ((List<object?>)(Selected ??= new List<object?>())).Add(value);
            }
            else
            {
                AddBitwiseOrStatistic(item, value, compare);
            }
        }

        /// <summary>Updates order statistics or a selected endpoint.</summary>
        /// <param name="item">Bound projection.</param>
        /// <param name="value">Accepted input.</param>
        /// <param name="compare">SQL comparator.</param>
        private void AddOrderStatistic(in Projection item, object? value, Comparison<object?> compare)
        {
            var operation = item.Operation;
            if (operation == SqlDigest.Name)
            {
                ((SqlDigest)(Selected ??= new SqlDigest())).Add(value!);
            }
            else if (item.Quantile is not null)
            {
                ((SqlQuantile.Sample)(Selected ??= item.Quantile.CreateSample(0))).Add(value!);
            }
            else if (operation == ProductOperation)
            {
                ((SqlProduct)(Selected ??= new SqlProduct())).Multiply(value!);
            }
            else
            {
                AddMedianStatistic(operation, value, item.Order ?? compare);
            }
        }

        /// <summary>Updates median samples or a selected endpoint.</summary>
        /// <param name="operation">Aggregate name.</param>
        /// <param name="value">Input observation.</param>
        /// <param name="compare">Comparator.</param>
        private void AddMedianStatistic(string operation, object? value, Comparison<object?> compare)
        {
            if (operation == "MAD")
            {
                ((SqlMad)(Selected ??= new SqlMad())).Add(value!);
            }
            else if (operation == MedianOperation)
            {
                ((SqlMedian)(Selected ??= new SqlMedian())).Add(value!);
            }
            else if (Selects(operation, value, compare))
            {
                Selected = value;
            }
        }

        /// <summary>Checks whether the current value replaces the selected endpoint.</summary>
        /// <param name="operation">Normalized aggregate name.</param>
        /// <param name="value">Current input.</param>
        /// <param name="compare">SQL comparison.</param>
        /// <returns>Whether to replace the current value.</returns>
        private readonly bool Selects(string operation, object? value, Comparison<object?> compare) => operation switch
        {
            FirstOperation or "ANY_VALUE" => Count == 1,
            LastOperation => true,
            "MIN" => Selected is null || compare(value, Selected) < 0,
            "MAX" => Selected is null || compare(value, Selected) > 0,
            _ => false,
        };

        /// <summary>Checks null policy before deduplicating values.</summary>
        /// <param name="item">Bound aggregate.</param>
        /// <param name="value">Input value.</param>
        /// <param name="budget">Shared retained input counter.</param>
        /// <returns>Whether to accumulate the input.</returns>
        private bool Accept(in Projection item, object? value, SqlReductionBudget? budget) =>
            (value is not null || item.Operation is FirstOperation or LastOperation or ListOperation)
            && (!item.Distinct || item.Operation is SqlEntropy.Name or SqlApproxDistinct.Name || SqlReductionBudget.Add(Seen(item), value, budget));

        /// <summary>Creates the duplicate filter on first use, comparing text by the argument's explicit collation.</summary>
        /// <param name="item">Bound aggregate.</param>
        /// <returns>Previously accepted inputs.</returns>
        private HashSet<object?> Seen(in Projection item)
        {
            if (_seen is null)
            {
                IEqualityComparer<object?>? comparer = SqlCollatedReader<T>.Policy(item.Read);
#if NET11_0_OR_GREATER
                _seen = [with(comparer)];
#else
                _seen = new(comparer);
#endif
            }

            return _seen;
        }
    }
}
