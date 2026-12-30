// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Window projections sharing the same partition and order expressions.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal sealed class SqlWindow<T>
{
    /// <summary>Optional partition expressions before the ordering clause.</summary>
    private static readonly Regex Partition = new(
        @"\APARTITION\s+BY\s+([\s\S]+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Parsed frame offsets.</summary>
    private readonly SqlWindowBounds _bounds;

    /// <summary>Evaluators for row-dependent frame endpoints.</summary>
    private readonly SqlWindowDistances<T>? _distances;

    /// <summary>Initial aggregate states copied for each execution.</summary>
    private readonly List<SqlAggregate<T>.Window> _aggregates = [];

    /// <summary>Bound scalar window functions.</summary>
    private readonly List<SqlWindowCall<T>> _calls = [];

    /// <summary>Execution-local window evaluators.</summary>
    private readonly List<Func<CancellationToken, SqlWindowCall<T>>> _factories = [];

    /// <summary>Partition key accessors.</summary>
    private readonly Func<T, object?>[] _partition;

    /// <summary>Partition comparison policies.</summary>
    private readonly SqlOrder[] _partitionOrder = [];

    /// <summary>Peer ordering.</summary>
    private readonly SqlOrderedValues<T>.Term[] _order;

    /// <summary>Enclosing lexical scope.</summary>
    private readonly SqlCorrelation? _outer;

    /// <summary>Functions requiring non-null ordinals.</summary>
    private List<SqlWindowSkip<T>>? _skip;

    /// <summary>Initializes a new instance of the <see cref="SqlWindow{T}"/> class.</summary>
    /// <param name="specification">Contents of OVER.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <exception cref="FormatException">Malformed partition.</exception>
    internal SqlWindow(string specification, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        _outer = outer;
        _bounds = SqlWindowBounds.Parse(ref specification);
        if (_bounds.LowerExpression is not null || _bounds.UpperExpression is not null)
        {
            _distances = new(_bounds, columns, outer);
        }

        var order = SqlGrammar.SplitOrdering(ref specification);
        _order = order is null ? [] : SqlOrderedValues<T>.Bind(order, columns, string.Empty, false, outer: outer);
        if (_bounds.NeedsKey && _order.Length != 1)
        {
            throw new FormatException("RANGE offsets require one ORDER BY key.");
        }

        if (specification.Length == 0)
        {
            _partition = [];
            return;
        }

        var match = Partition.Match(specification);
        if (!match.Success)
        {
            throw new FormatException("Expected PARTITION BY or ORDER BY in OVER.");
        }

        _partition = Array.ConvertAll(SqlGrammar.Split(match.Groups[1].Value), key => new SqlExpression<T>(key, columns) { Outer = outer }.Bind());
        _partitionOrder = Array.ConvertAll(_partition, static read => new SqlOrder(string.Empty, false, false, SqlCollatedReader<T>.Of(read)));
    }

    /// <summary>Gets whether the window only needs bounded state per retained partition row.</summary>
    internal bool SupportsSpill => _factories.Count == 0 && _aggregates.TrueForAll(static aggregate => aggregate.SupportsWindowSpill);

    /// <summary>Gets whether the partition can be reduced entirely by the integer rolling kernel.</summary>
    internal bool SupportsInteger => _bounds is { Rows: true, Exclusion: 'N', Lower: not long.MinValue and <= 0, Upper: not long.MaxValue and >= 0 }
        && _bounds.Upper - _bounds.Lower < Array.MaxLength && _distances is null
        && _calls.Count == 0 && _skip is null && _aggregates.TrueForAll(static aggregate => aggregate.SupportsIntegerWindow);

    /// <summary>Gets the number of non-null ordinal indexes needed for a partition.</summary>
    internal int OrdinalIndexes => _skip?.Count ?? 0;

    /// <summary>Registers a scalar function or reduction for this window.</summary>
    /// <param name="name">Output label.</param>
    /// <param name="function">Function name.</param>
    /// <param name="arguments">Arguments.</param>
    /// <param name="filter">Aggregate filter.</param>
    /// <param name="columns">Column accessors.</param>
    /// <param name="policy">Collation of the result.</param>
    /// <returns>The declaration carried by the bound operand, when known.</returns>
    /// <exception cref="FormatException">Filter on a scalar function.</exception>
    internal string? Bind(string name, string function, string arguments, string? filter, Dictionary<string, Func<T, object?>> columns, out SqlTextPolicy policy)
    {
        if (SqlGrammar.Reductions.Contains(function))
        {
            var aggregate = new SqlAggregate<T>.Window(name, function, arguments, filter, columns, _outer);
            _aggregates.Add(aggregate);
            policy = aggregate.Policy;
            return aggregate.Declaration;
        }

        if (filter is not null)
        {
            throw new FormatException("FILTER requires a window aggregate.");
        }

        policy = SqlWindowPolicy<T>.Find(function, arguments, columns, _outer);
        return BindScalar(name, function, arguments, columns);
    }

    /// <summary>Returns the stable partition and peer ordering for spill runs.</summary>
    /// <returns>Sort policies in key order.</returns>
    internal SqlOrder[] SpillOrder()
    {
        var order = new SqlOrder[_partition.Length + _order.Length];
        _partitionOrder.CopyTo(order, 0);
        for (var i = 0; i < _order.Length; i++)
        {
            order[_partition.Length + i] = _order[i].Order;
        }

        return order;
    }

    /// <summary>Captures partition and peer keys before the source row leaves the scan.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Validated sort keys.</returns>
    internal object?[] SpillKeys(T row)
    {
        var keys = new object?[_partition.Length + _order.Length];
        for (var i = 0; i < _partition.Length; i++)
        {
            keys[i] = _partitionOrder[i].Validate(_partition[i](row));
        }

        for (var i = 0; i < _order.Length; i++)
        {
            var term = _order[i];
            keys[_partition.Length + i] = term.Order.Validate(term.Read!(row));
        }

        return keys;
    }

    /// <summary>Compares adjacent entries by partition keys alone.</summary>
    /// <param name="left">First key tuple.</param>
    /// <param name="right">Second key tuple.</param>
    /// <returns>Whether both entries are in the same partition.</returns>
    internal bool SamePartition(object?[] left, object?[] right)
    {
        for (var i = 0; i < _partition.Length; i++)
        {
            if (_partitionOrder[i].Compare(left[i], right[i]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Evaluates a complete partition in the order established by external sorting.</summary>
    /// <param name="rows">Rows in stable window order.</param>
    /// <param name="results">Output rows.</param>
    /// <param name="keys">Sort tuples in the same order.</param>
    /// <param name="integer">Whether the binder selected the integer kernel.</param>
    /// <param name="token">Query cancellation.</param>
    internal void ApplySpilled(List<T> rows, List<Dictionary<string, object?>> results, List<object?[]> keys, bool integer, CancellationToken token)
    {
        if (integer && _aggregates.TrueForAll(aggregate => aggregate.WriteIntegerWindow(rows, results, (int)-_bounds.Lower, (int)_bounds.Upper, token)))
        {
            return;
        }

        var width = _partition.Length + _order.Length;
        var flat = new object?[checked(rows.Count * width)];
        var indices = new int[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            indices[i] = i;
            keys[i].CopyTo(flat, i * width);
        }

        int ComparePeers(int left, int right)
        {
            for (var i = 0; i < _order.Length; i++)
            {
                var slot = _partition.Length + i;
                var difference = _order[i].Order.Compare(flat[(left * width) + slot], flat[(right * width) + slot]);
                if (difference != 0)
                {
                    return difference;
                }
            }

            return 0;
        }

        Fill(rows, results, indices, flat, static (_, _) => 0, ComparePeers, token);
    }

    /// <summary>Sorts cached keys and writes results at the original row positions.</summary>
    /// <param name="rows">Filtered input.</param>
    /// <param name="results">Output rows.</param>
    /// <param name="token">Query cancellation.</param>
    internal void Apply(List<T> rows, List<Dictionary<string, object?>> results, CancellationToken token)
    {
        var width = _partition.Length + _order.Length;
        var keys = new object?[checked(rows.Count * width)];
        var indices = new int[rows.Count];
        var slot = 0;
        for (var index = 0; index < rows.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            indices[index] = index;
            for (var key = 0; key < _partition.Length; key++)
            {
                keys[slot] = _partitionOrder[key].Validate(_partition[key](rows[index]));
                slot++;
            }

            foreach (var term in _order)
            {
                keys[slot] = term.Order.Validate(term.Read!(rows[index]));
                slot++;
            }
        }

        if (width > 0)
        {
            Comparison<int> compare = (left, right) =>
            {
                var comparison = ComparePartition(left, right);
                comparison = comparison == 0 ? ComparePeers(left, right) : comparison;
                return comparison == 0 ? left.CompareTo(right) : comparison;
            };
            AsyncWork.Sort(indices, compare, token);
        }

        int ComparePartition(int left, int right)
        {
            for (var index = 0; index < _partition.Length; index++)
            {
                var diff = _partitionOrder[index].Compare(keys[(left * width) + index], keys[(right * width) + index]);
                if (diff != 0)
                {
                    return diff;
                }
            }

            return 0;
        }

        int ComparePeers(int left, int right)
        {
            var offset = _partition.Length;
            foreach (var term in _order)
            {
                var diff = term.Order.Compare(keys[(left * width) + offset], keys[(right * width) + offset]);
                if (diff != 0)
                {
                    return diff;
                }

                offset++;
            }

            return 0;
        }

        Fill(rows, results, indices, keys, ComparePartition, ComparePeers, token);
    }

    /// <summary>Computes each function for a shared frame.</summary>
    /// <param name="frame">Current frame.</param>
    /// <param name="result">Output row.</param>
    /// <param name="aggregates">Per-query aggregate states.</param>
    /// <param name="calls">Prepared value functions.</param>
    /// <param name="token">Query cancellation.</param>
    private static void Write(in SqlWindowCall<T>.Frame frame, Dictionary<string, object?> result, SqlAggregate<T>.Window[] aggregates, List<SqlWindowCall<T>> calls, CancellationToken token)
    {
        foreach (ref var aggregate in aggregates.AsSpan())
        {
            result[aggregate.Name] = aggregate.Evaluate(frame, token);
        }

        foreach (var call in calls)
        {
            result[call.Name] = call.Evaluate(frame);
        }
    }

    /// <summary>Routes value functions by null treatment.</summary>
    /// <param name="name">Output label.</param>
    /// <param name="function">Function identifier.</param>
    /// <param name="arguments">Function arguments.</param>
    /// <param name="columns">Column bindings.</param>
    /// <returns>The bound result declaration, when known.</returns>
    /// <exception cref="FormatException">Null modifier on a ranking function.</exception>
    private string? BindScalar(string name, string function, string arguments, Dictionary<string, Func<T, object?>> columns)
    {
        if (function.Equals("FILL", StringComparison.OrdinalIgnoreCase))
        {
            _factories.Add(SqlFill<T>.Bind(name, arguments, _order, columns, _outer, out var declaration));
            return declaration;
        }

        var kind = function.ToUpperInvariant();
        var treatment = SqlWindowNullTreatment.Parse(arguments.AsSpan(), out var ignore);
        if (treatment >= 0)
        {
            if (!SupportsTreatment(kind))
            {
                throw new FormatException("Null treatment requires an offset or value function.");
            }

            arguments = arguments[..treatment];
        }

        if (SqlGrammar.SplitOrdering(ref arguments) is { } ordering)
        {
            if (SupportsTreatment(kind))
            {
                _factories.Add(SqlOrderedWindow<T>.Bind(name, kind, arguments, (ordering, ignore), columns, _outer, out var valueType));
                return valueType;
            }

            _factories.Add(SqlOrderedRank<T>.Bind(name, kind, arguments, ordering, columns, _outer, out var declaration));
            return declaration;
        }

        if (ignore)
        {
            var skip = new SqlWindowSkip<T>(name, kind, arguments, columns, _outer);
            (_skip ??= []).Add(skip);
            return skip.Declaration;
        }

        var call = SqlWindowCall<T>.Bind(name, function, arguments, columns, _outer);
        _calls.Add(call);
        return call.Declaration;

        static bool SupportsTreatment(string functionName) => functionName is "LAG" or "LEAD" or "FIRST_VALUE" or "LAST_VALUE" or "NTH_VALUE";
    }

    /// <summary>Prepares lookups for this execution only.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="indices">Sorted indices.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Scalar evaluators.</returns>
    private List<SqlWindowCall<T>> Prepare(List<T> rows, int[] indices, CancellationToken token)
    {
        Dictionary<string, SqlNonNulls<T>> cache = [];
        var calls = new List<SqlWindowCall<T>>(_calls.Count + _factories.Count);
        calls.AddRange(_calls);
        foreach (var factory in _factories)
        {
            calls.Add(factory(token));
        }

        foreach (var function in _skip ?? [])
        {
            calls.Add(function.Prepare(cache, rows, indices, token));
        }

        return calls;
    }

    /// <summary>Prepares an execution-local frame cursor and any variable peer index.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="indices">Sorted row indices.</param>
    /// <param name="keys">Cached keys.</param>
    /// <param name="partition">Partition comparison.</param>
    /// <param name="peers">Ordering comparison.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Frame cursor.</returns>
    private SqlFrameCursor CreateCursor(List<T> rows, int[] indices, object?[] keys, Comparison<int> partition, Comparison<int> peers, CancellationToken token)
    {
        var cursor = new SqlFrameCursor(_bounds, indices, keys, _partition.Length + _order.Length, _bounds.NeedsKey ? _order[0].Order : default, peers);
        if (_distances is not null)
        {
            cursor.Distances = index => _distances.Read(rows[index]);
            if (_bounds.Groups)
            {
                cursor.PeerIndex = new(indices, (left, right) => partition(left, right) == 0 ? peers(left, right) : 1, token);
            }
        }

        return cursor;
    }

    /// <summary>Walks sorted partitions and peer groups.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="results">Output rows.</param>
    /// <param name="indices">Sorted indices.</param>
    /// <param name="keys">Flat sort key cache.</param>
    /// <param name="partition">Partition comparison.</param>
    /// <param name="peers">Order comparison.</param>
    /// <param name="token">Cancellation.</param>
    private void Fill(List<T> rows, List<Dictionary<string, object?>> results, int[] indices, object?[] keys, Comparison<int> partition, Comparison<int> peers, CancellationToken token)
    {
        var aggregates = _aggregates.ToArray();
        var calls = Prepare(rows, indices, token);
        var cursor = CreateCursor(rows, indices, keys, partition, peers, token);
        var start = 0;
        while (start < rows.Count)
        {
            var end = start + 1;
            while (end < rows.Count && partition(indices[start], indices[end]) == 0)
            {
                end++;
            }

            cursor.Reset(start);
            long dense = 0;
            var first = start;
            while (first < end)
            {
                var after = first + 1;
                while (after < end && peers(indices[first], indices[after]) == 0)
                {
                    after++;
                }

                dense++;
                for (var pos = first; pos < after; pos++)
                {
                    token.ThrowIfCancellationRequested();
                    var (lower, upper) = cursor.Resolve(start, end, first, after, dense, pos);
                    var gap = _bounds.Gap(lower, upper, first, after, pos);
                    var frame = new SqlWindowCall<T>.Frame(rows, indices, start, end, first, after, pos, dense, lower, upper, gap);
                    var result = results[indices[pos]];
                    Write(frame, result, aggregates, calls, token);
                }

                first = after;
            }

            start = end;
        }
    }
}
