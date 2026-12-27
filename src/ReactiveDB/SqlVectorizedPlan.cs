// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>A table scan, optional filter and direct projection or (grouped) aggregate lowered onto the vector batch kernels.</summary>
/// <remarks>
/// Results equal the row engine's: integer sums are exact and finish as <see cref="decimal"/>; DOUBLE sums
/// accumulate in <see cref="decimal"/> in input order, as the row engine does. DOUBLE predicates and extrema preserve decimal ties.
/// Grouped DOUBLE values share the same comparison and sum rules.
/// </remarks>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Row count operation.</summary>
    private const string CountOperation = "COUNT";

    /// <summary>Sum operation.</summary>
    private const string SumOperation = "SUM";

    /// <summary>Average operation.</summary>
    private const string AverageOperation = "AVG";

    /// <summary>Table layout whose selectors identify columns.</summary>
    private readonly SqlLayout _layout;

    /// <summary>Kernel implementation.</summary>
    private readonly VectorExecution _mode;

    /// <summary>Record offset and stored type of each slot.</summary>
    private readonly List<(int Offset, SqlVectorizedKind Kind)> _columns = [];

    /// <summary>Whether an aggregate reads each slot.</summary>
    private readonly List<bool> _reduced = [];

    /// <summary>Whether SUM or AVG reads each DOUBLE slot.</summary>
    private readonly List<bool> _sums = [];

    /// <summary>Whether MIN or MAX reads each DOUBLE slot.</summary>
    private readonly List<bool> _extrema = [];

    /// <summary>Aggregates in result order; slot -1 counts rows.</summary>
    private readonly List<(string Operation, int Slot)> _items = [];

    /// <summary>Lowered WHERE clause.</summary>
    private SqlVectorizedPredicate? _filter;

    /// <summary>Scratch selections of the filter.</summary>
    private int _buffers;

    /// <summary>Grouping slot, or -1 for a global aggregate.</summary>
    private int _key = -1;

    /// <summary>Batches processed, for EXPLAIN ANALYZE.</summary>
    private long _batches;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedPlan"/> class.</summary>
    /// <param name="layout">Scanned table layout.</param>
    /// <param name="mode">Kernel implementation.</param>
    internal SqlVectorizedPlan(SqlLayout layout, VectorExecution mode) => (_layout, _mode) = (layout, mode);

    /// <summary>Gets the vectorized operators, for EXPLAIN.</summary>
    internal string Operators
    {
        get
        {
            var operation = _key < 0 ? GlobalOperator : "grouped aggregate";
            var prefix = _filter is null ? "scan, " : "scan, filter, ";
            return prefix + LocalOperators + (_projection ? ProjectionOperators : ReductionPrefix + operation);
        }
    }

    /// <summary>Gets the number of batches processed.</summary>
    internal long Batches => Interlocked.Read(ref _batches);

    /// <summary>Gets the global reduction label.</summary>
    private string GlobalOperator => Workers > 1 ? "parallel aggregate" : "aggregate";

    /// <summary>Gets the aggregate-local step, independent of the outer filter.</summary>
    private string LocalOperators => _localFilters is null ? string.Empty : "aggregate filter, ";

    /// <summary>Gets the computed aggregate input stage when the plan evaluates arithmetic.</summary>
    private string ReductionPrefix => _computedReduction ? "computed input, " : string.Empty;

    /// <summary>Gets the ordered or direct projection label for EXPLAIN.</summary>
    private string ProjectionOperators => string.Concat(_distinctSlots is null ? string.Empty : "distinct, ", OrderOperators, Computed ? "computed projection" : "projection");

    /// <summary>Gets the ordering operation used by this scan.</summary>
    private string OrderOperators
    {
        get
        {
            if (_fullSort)
            {
                return "sort, ";
            }

            return _orderSlot >= 0 || _orderStep >= 0 ? "top n, " : string.Empty;
        }
    }

    /// <summary>Boxes a numeric lane using the CLR type of its column or expression.</summary>
    /// <param name="value">Value or null.</param>
    /// <param name="kind">Stored type.</param>
    /// <returns>Boxed value.</returns>
    internal static object? Box(long? value, SqlVectorizedKind kind) => value switch
    {
        null => null,
        { } number when SqlTemporalLane.IsTemporal(kind) => SqlTemporalLane.Decode(number, kind),
        { } number when kind == SqlVectorizedKind.Boolean => SqlComparison.Box(number != 0),
        { } number when kind == SqlVectorizedKind.Int32 => (int)number,
        { } number when kind == SqlVectorizedKind.Int8 => (sbyte)number,
        { } number when kind == SqlVectorizedKind.Int16 => (short)number,
        { } number when kind == SqlVectorizedKind.UInt8 => (byte)number,
        { } number when kind == SqlVectorizedKind.UInt16 => (ushort)number,
        { } number when kind == SqlVectorizedKind.UInt32 => (uint)number,
        { } number when kind == SqlVectorizedKind.Double => BitConverter.Int64BitsToDouble(number),
        { } number => number,
    };

    /// <summary>Adds a stored or computed grouping key.</summary>
    /// <param name="reader">Bound key reader.</param>
    /// <returns>Whether the key is a supported column.</returns>
    internal bool Group(object reader)
    {
        var slot = ReductionSlot(reader, true, null);
        if (slot < 0)
        {
            return false;
        }

        if (_key >= 0)
        {
            (_tupleSlots ??= [_key]).Add(slot);
        }
        else
        {
            _key = slot;
            if (_columns[slot].Kind is SqlVectorizedKind.Text or SqlVectorizedKind.Double)
            {
                _tupleSlots = [slot];
            }
        }

        return true;
    }

    /// <summary>Adds COUNT(*) or an aggregate over a column.</summary>
    /// <param name="operation">Normalized aggregate name.</param>
    /// <param name="reader">Bound argument reader.</param>
    /// <param name="rows">Whether the argument is the COUNT(*) wildcard.</param>
    /// <param name="distinct">Whether to count unique inputs.</param>
    /// <returns>Whether the aggregate is supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Item(string operation, (object First, object? Second) reader, bool rows, bool distinct) =>
        Register(operation, reader, rows, distinct, null);

    /// <summary>Lowers a WHERE clause.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="lookup">Bound reader of a name, or null.</param>
    /// <returns>Whether the predicate is supported.</returns>
    internal bool Filter(string text, Func<string, object?> lookup)
    {
        _filter = BindPredicate(text, lookup);
        return _filter is not null;
    }

    /// <summary>Scans, filters and aggregates the records.</summary>
    /// <param name="source">Table records.</param>
    /// <param name="token">Cancels between records and kernel chunks.</param>
    /// <returns>Key and aggregate slots of each group, in first-appearance order.</returns>
    internal async ValueTask<List<object?[]>> ExecuteAsync(IAsyncEnumerable<SqlRecord> source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var scan = new SqlVectorizedScan([.. _columns]);
        var stateSlots = (_key >= 0 && _tupleSlots is null) || _items.Exists(static item => item.Slot >= 0) ? _columns.Count : 0;
        using var run = new Run(stateSlots, _buffers + (_localFilters is null ? 0 : 1), _key >= 0, _filter is not null, _arithmeticFilter);
        using var batch = CreateBatch();
        await using var cursor = source.GetAsyncEnumerator(token);
        bool more;
        do
        {
            more = await scan.FillAsync(cursor, token, run.Records).ConfigureAwait(false);
            Accumulate(scan, run, batch, token);
        }
        while (more);

        return _key < 0 ? [Finish(run, run.Rows, null, 0)] : FinishGroups(run, token);
    }

    /// <summary>Sums non-null DOUBLE values in decimal in logical order, exactly as the row engine's SUM does.</summary>
    /// <param name="batch">Selected values.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Accumulated slot.</param>
    /// <param name="token">Cancels between chunks.</param>
    /// <exception cref="OverflowException">The ordinary sum exceeds the decimal range.</exception>
    private static void SumDecimal(in VectorBatch<double> batch, Run run, int slot, CancellationToken token)
    {
        for (var row = 0; row < batch.Count; row++)
        {
            VectorOperators.CheckChunk(row, token);
            if (!batch.TryRead(row, out var value))
            {
                continue;
            }

            run.Sums[slot].Add(value);
            run.Counts[slot]++;
        }
    }

    /// <summary>Classifies a column's stored type.</summary>
    /// <param name="column">Table column.</param>
    /// <param name="integer">Whether only integral lanes are accepted.</param>
    /// <returns>Stored type, or null when unsupported.</returns>
    private static SqlVectorizedKind? Kind(SqlColumn column, bool integer)
    {
        if (column.Stores("INTEGER"))
        {
            return SqlVectorizedKind.Int32;
        }

        if (column.Stores("BIGINT"))
        {
            return SqlVectorizedKind.Int64;
        }

        if (column.Stores("DOUBLE") && !integer)
        {
            return SqlVectorizedKind.Double;
        }

        return column.Stores("BOOLEAN") ? SqlVectorizedKind.Boolean : NarrowKind(column);
    }

    /// <summary>Allows nonnumeric lanes only where the operator accepts comparable keys.</summary>
    /// <param name="column">Stored column.</param>
    /// <param name="integer">Whether floating-point inputs are excluded.</param>
    /// <returns>Supported key domain, or null for row execution.</returns>
    private static SqlVectorizedKind? ComparableKind(SqlColumn column, bool integer)
    {
        if (column.Stores("VARCHAR") || column.Stores("TEXT"))
        {
            return SqlVectorizedKind.Text;
        }

        if (column.Stores("DATE"))
        {
            return SqlVectorizedKind.Date;
        }

        return column.Stores("TIMESTAMP") ? SqlVectorizedKind.Timestamp : Kind(column, integer);
    }

    /// <summary>Classifies smaller signed and unsigned columns widened into integer lanes.</summary>
    /// <param name="column">Stored source column.</param>
    /// <returns>Lane kind when supported.</returns>
    private static SqlVectorizedKind? NarrowKind(SqlColumn column)
    {
        if (column.Stores("TINYINT"))
        {
            return SqlVectorizedKind.Int8;
        }

        if (column.Stores("SMALLINT"))
        {
            return SqlVectorizedKind.Int16;
        }

        if (column.Stores("UTINYINT"))
        {
            return SqlVectorizedKind.UInt8;
        }

        if (column.Stores("USMALLINT"))
        {
            return SqlVectorizedKind.UInt16;
        }

        return column.Stores("UINTEGER") ? SqlVectorizedKind.UInt32 : null;
    }

    /// <summary>Binds a predicate and reserves its peak scratch requirement.</summary>
    /// <param name="text">Predicate SQL.</param>
    /// <param name="lookup">Column resolver.</param>
    /// <returns>Typed filter when supported.</returns>
    private SqlVectorizedPredicate? BindPredicate(string text, Func<string, object?> lookup)
    {
        int Resolve(string name) => lookup(name) is { } reader ? Slot(reader, false, true) : -1;

        return ParsePredicate(text, Resolve) ?? ArithmeticPredicate(text, lookup, Resolve);
    }

    /// <summary>Registers the reductions required for one input slot.</summary>
    /// <param name="operation">Requested reduction.</param>
    /// <param name="reader">Bound column.</param>
    /// <param name="rows">Whether to count all selected rows.</param>
    /// <param name="distinct">Whether to count unique values.</param>
    /// <param name="filter">Optional aggregate predicate.</param>
    /// <returns>Whether the reduction is supported for the input column.</returns>
    private bool Register(string operation, (object First, object? Second) reader, bool rows, bool distinct, LocalFilter? filter)
    {
        if (rows)
        {
            _items.Add((operation, filter is null ? RowSlot : MaskSlot(filter, RowSlot)));
            if (filter is not null)
            {
                _reduced[_items[^1].Slot] = true;
            }

            return true;
        }

        if (distinct)
        {
            return DistinctItem(operation, reader.First, filter);
        }

        return SqlDispersion.Supports(operation) || SqlPairedStats.Supports(operation)
            ? Statistic(operation, reader, filter)
            : ReduceColumn(operation, reader.First, filter);
    }

    /// <summary>Registers a reduction on a direct column or its masked copy.</summary>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="reader">Bound input column.</param>
    /// <param name="filter">Optional aggregate predicate.</param>
    /// <returns>Whether the reduction is supported.</returns>
    private bool ReduceColumn(string operation, object reader, LocalFilter? filter)
    {
        var sum = operation is SumOperation or AverageOperation;
        var extrema = operation is "MIN" or "MAX";
        if (!sum && !extrema && operation != CountOperation)
        {
            return false;
        }

        var slot = ReductionSlot(reader, !sum, filter);
        if (slot < 0)
        {
            return false;
        }

        _items.Add((operation, slot));
        if (_columns[slot].Kind == SqlVectorizedKind.Text)
        {
            _ = (_textSlots ??= []).Add(slot);
            _extrema[slot] |= extrema;
            return true;
        }

        _reduced[slot] = true;
        _sums[slot] |= sum;
        _extrema[slot] |= extrema;
        return true;
    }

    /// <summary>Finds or adds the slot of a table column.</summary>
    /// <param name="reader">Bound column reader.</param>
    /// <param name="integer">Whether only INTEGER and BIGINT are accepted.</param>
    /// <param name="text">Whether ordinal text slots may be bound.</param>
    /// <returns>Slot, or -1 for other readers and types.</returns>
    private int Slot(object reader, bool integer, bool text = false)
    {
        if (Storage(reader, integer, text, out var offset) is not { } stored)
        {
            return -1;
        }

        var slot = _columns.IndexOf((offset, stored));
        return slot < 0 ? AddSlot(offset, stored) : slot;
    }

    /// <summary>Registers a physical or masked vector.</summary>
    /// <param name="offset">Record offset or minus one for a synthetic column.</param>
    /// <param name="kind">Storage kind.</param>
    /// <returns>Vector index.</returns>
    private int AddSlot(int offset, SqlVectorizedKind kind)
    {
        var slot = _columns.Count;
        _columns.Add((offset, kind));
        _reduced.Add(false);
        _sums.Add(false);
        _extrema.Add(false);
        return slot;
    }

    /// <summary>Resolves a direct column without allocating another scan slot.</summary>
    /// <param name="reader">Bound selector.</param>
    /// <param name="integer">Require integral storage.</param>
    /// <param name="text">Allow text storage.</param>
    /// <param name="offset">Source ordinal.</param>
    /// <returns>The supported storage kind, if available.</returns>
    private SqlVectorizedKind? Storage(object reader, bool integer, bool text, out int offset)
    {
        for (offset = 0; offset < _layout.Columns.Length; offset++)
        {
            if (!ReferenceEquals(_layout.Selectors.GetAt(offset).Value, reader))
            {
                continue;
            }

            var column = _layout.Columns[offset];
            if (column.Guarded)
            {
                return null;
            }

            return text ? ComparableKind(column, integer) : Kind(column, integer);
        }

        return null;
    }

    /// <summary>Filters one batch and adds it to the aggregates.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="batch">Execution-local arithmetic scratch buffers.</param>
    /// <param name="token">Cancels between chunks.</param>
    private void Accumulate(SqlVectorizedScan scan, Run run, SqlComputedBatch? batch, CancellationToken token)
    {
        _ = Interlocked.Add(ref _batches, scan.Count == 0 ? 0 : 1);
        batch?.Evaluate(scan, token);
        ReadOnlyMemory<int>? selection = null;
        if (_filter is not null)
        {
            selection = run.Selection.AsMemory(0, _filter.Select(scan, null, run.Selection, run.Scratch, _mode, (batch, run.Records), token));
        }

        if (_aggregateInputs is not null)
        {
            foreach (var (step, slot) in _aggregateInputs)
            {
                scan.Materialize(batch!, step, slot, selection, token);
            }
        }

        if (_localFilters is not null)
        {
            ApplyFilters(scan, run, selection, batch, token);
        }

        if (_key >= 0)
        {
            EncodeGroups(scan, run, selection, token);
        }

        ReduceSpecialized(scan, run, selection, token);

        if (_key >= 0)
        {
            AccumulateGroups(scan, run, selection, token);
            return;
        }

        ReduceGlobal(scan, run, selection, token);
    }

    /// <summary>Applies reductions sharing the outer selection and encoded group identifiers.</summary>
    /// <param name="scan">Typed source vectors.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Selected positions, or all rows.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void ReduceSpecialized(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        if (_weighted is not null)
        {
            ReduceWeighted(scan, run, selection, token);
        }

        if (_textSlots is not null)
        {
            ReduceText(scan, run, selection, token);
        }

        if (_distinct is not null)
        {
            AccumulateDistinct(scan, run, selection, token);
        }
    }

    /// <summary>Reduces the global numeric columns in one selected batch.</summary>
    /// <param name="scan">Typed source vectors.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Selected positions, or all rows.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void ReduceGlobal(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        run.Rows += selection?.Length ?? scan.Count;
        ReduceStatistics(scan, run, selection, token);
        for (var slot = 0; slot < _columns.Count; slot++)
        {
            if (!_reduced[slot])
            {
                continue;
            }

            if (_columns[slot].Kind != SqlVectorizedKind.Double)
            {
                var integers = new VectorBatch<long>(scan.Integers(slot), selection);
                VectorOperators.Reduce(integers, _mode, ref run.Integers[slot], token);
                continue;
            }

            AccumulateDouble(new(scan.Doubles(slot), selection), run, slot, token);
        }
    }

    /// <summary>Accumulates DOUBLE statistics in the SQL comparison and summation domains.</summary>
    /// <param name="batch">Selected DOUBLE lanes.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="slot">Accumulated column.</param>
    /// <param name="token">Cancellation between chunks.</param>
    private void AccumulateDouble(in VectorBatch<double> batch, Run run, int slot, CancellationToken token)
    {
        if (_sums[slot])
        {
            SumDecimal(batch, run, slot, token);
        }
        else if (!_extrema[slot])
        {
            VectorOperators.Reduce(batch, _mode, ref run.Reals[slot], token);
        }

        if (_extrema[slot])
        {
            run.Extrema[slot].Add(batch, token);
        }
    }

    /// <summary>Adds one filtered batch to the grouped states.</summary>
    /// <param name="scan">Current batch.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Selected rows, or null for every row.</param>
    /// <param name="token">Cancels between chunks.</param>
    private void AccumulateGroups(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        if (_statistics is not null)
        {
            ReduceGroupedStatistics(scan, run, selection, token);
        }

        var keys = new VectorBatch<long>(GroupKeys(scan, run), selection);
        for (var slot = 0; slot < _columns.Count; slot++)
        {
            if (_reduced[slot])
            {
                if (_columns[slot].Kind == SqlVectorizedKind.Double)
                {
                    GroupDoubles(keys, new(scan.Doubles(slot), selection), run, slot, token);
                }
                else
                {
                    (run.Groups[slot] ??= new()).Add(keys, new(scan.Integers(slot), selection), _mode, token);
                }
            }
        }
    }

    /// <summary>Completes every group in first-appearance order.</summary>
    /// <param name="run">Execution state.</param>
    /// <param name="token">Cancels between groups.</param>
    /// <returns>Key and aggregate slots per group.</returns>
    private List<object?[]> FinishGroups(Run run, CancellationToken token)
    {
        if (run.Tuples is { } tuples)
        {
            var rows = new List<object?[]>(tuples.Keys.Count);
            for (var index = 0; index < tuples.Keys.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                rows.Add(Finish(run, tuples.Keys[index].Rows, index, index));
            }

            return rows;
        }

        var groups = run.Numeric!.Keys;
        var results = new List<object?[]>(groups.Count);
        for (var group = 0; group < groups.Count; group++)
        {
            token.ThrowIfCancellationRequested();
            var (key, count) = groups[group];
            results.Add(Finish(run, count, key, group));
        }

        return results;
    }

    /// <summary>Builds the key and aggregate slots of one group.</summary>
    /// <param name="run">Execution state.</param>
    /// <param name="rows">Rows in the group.</param>
    /// <param name="key">Integral key, ignored for a global aggregate.</param>
    /// <param name="group">Group index.</param>
    /// <returns>Slots in the row engine's order: key, then aggregates.</returns>
    private object?[] Finish(Run run, long rows, long? key, int group)
    {
        var start = _tupleSlots?.Count ?? (_key < 0 ? 0 : 1);
        var values = new object?[start + _items.Count];
        if (_tupleSlots is not null)
        {
            CopyGroupKey(run, group, values);
        }
        else if (_key >= 0)
        {
            values[0] = Box(key, _columns[_key].Kind);
        }

        for (var index = 0; index < _items.Count; index++)
        {
            var (operation, slot) = _items[index];
            values[start + index] = slot switch
            {
                < RowSlot => FinishStatistic(run, operation, slot, group),
                RowSlot => rows,
                _ when operation == DistinctOperation => DistinctCount(run, slot, key),
                _ when _columns[slot].Kind == SqlVectorizedKind.Text => run.TextGroups![slot]!.Result(key, operation),
                _ when _key < 0 => Result(run, operation, slot, run.Integers[slot].Result),
                _ when _columns[slot].Kind == SqlVectorizedKind.Double => run.DoubleGroups![slot]!.Result(key, operation),
                _ => Result(run, operation, slot, run.Groups[slot]![group].Reduction),
            };
        }

        return values;
    }

    /// <summary>Finishes one aggregate with the row engine's result types.</summary>
    /// <param name="run">Execution state.</param>
    /// <param name="operation">Aggregate name.</param>
    /// <param name="slot">Aggregated slot.</param>
    /// <param name="result">Integer statistics of the slot.</param>
    /// <returns>COUNT as <see cref="long"/>, SUM and AVG as <see cref="decimal"/>, MIN and MAX in the column type, or null for no rows.</returns>
    private object? Result(Run run, string operation, int slot, in Int64Reduction result)
    {
        var kind = _columns[slot].Kind;
        if (kind == SqlVectorizedKind.Double)
        {
            var count = _extrema[slot] ? run.Extrema[slot].Count : run.Reals[slot].Result.Count;
            if (_sums[slot])
            {
                count = run.Counts[slot];
            }

            var sum = run.Sums[slot];
            return operation switch
            {
                CountOperation => count,
                _ when count == 0 => null,
                SumOperation => sum.Value,
                AverageOperation => sum.Average(count),
                "MIN" => run.Extrema[slot].Minimum,
                _ => run.Extrema[slot].Maximum,
            };
        }

        return operation switch
        {
            CountOperation => result.Count,
            _ when result.Count == 0 => null,
            SumOperation => (decimal)result.Sum,
            AverageOperation => result.Average,
            "MIN" => Box(result.Minimum, kind),
            _ => Box(result.Maximum, kind),
        };
    }

    /// <summary>Per-execution buffers and aggregate states.</summary>
    private sealed partial class Run : IDisposable
    {
        /// <summary>Initializes a new instance of the <see cref="Run"/> class.</summary>
        /// <param name="slots">Column slots.</param>
        /// <param name="buffers">Filter scratch selections.</param>
        /// <param name="grouped">Whether to keep grouped states.</param>
        /// <param name="filtered">Whether the scan needs a selection buffer.</param>
        /// <param name="arithmetic">Whether a predicate may need the original records on overflow.</param>
        internal Run(int slots, int buffers, bool grouped, bool filtered, bool arithmetic)
        {
            Records = arithmetic ? ArrayPool<SqlRecord>.Shared.Rent(SqlVectorizedScan.Capacity) : null;
            Selection = filtered ? ArrayPool<int>.Shared.Rent(SqlVectorizedScan.Capacity) : [];
            if (!grouped && slots != 0)
            {
                Integers = new Int64Aggregate[slots];
                Reals = new DoubleAggregate[slots];
                Extrema = new SqlDoubleExtrema[slots];
                Sums = new SqlFloatingSum[slots];
                Counts = new long[slots];
            }
            else
            {
                Integers = [];
                Reals = [];
                Extrema = [];
                Sums = [];
                Counts = [];
            }

            Scratch = buffers == 0 ? [] : new int[buffers][];
            for (var index = 0; index < buffers; index++)
            {
                Scratch[index] = ArrayPool<int>.Shared.Rent(SqlVectorizedScan.Capacity);
            }

            Groups = grouped && slots != 0 ? new Int64GroupedAggregate?[slots] : [];
        }

        /// <summary>Gets the source rows retained for exact overflow handling.</summary>
        internal SqlRecord[]? Records { get; }

        /// <summary>Gets the filter output.</summary>
        internal int[] Selection { get; }

        /// <summary>Gets the filter scratch selections.</summary>
        internal int[][] Scratch { get; }

        /// <summary>Gets integer states by slot.</summary>
        internal Int64Aggregate[] Integers { get; }

        /// <summary>Gets DOUBLE count states by slot.</summary>
        internal DoubleAggregate[] Reals { get; }

        /// <summary>Gets SQL DOUBLE extrema by slot.</summary>
        internal SqlDoubleExtrema[] Extrema { get; }

        /// <summary>Gets DOUBLE sums with exceptional floating tails by slot.</summary>
        internal SqlFloatingSum[] Sums { get; }

        /// <summary>Gets DOUBLE non-null counts by slot.</summary>
        internal long[] Counts { get; }

        /// <summary>Gets grouped integer reductions by column slot.</summary>
        internal Int64GroupedAggregate?[] Groups { get; }

        /// <summary>Gets or sets the rows of a global aggregate.</summary>
        internal long Rows { get; set; }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (Statistics.Length != 0)
            {
                ArrayPool<IntegerRegression>.Shared.Return(Statistics, clearArray: true);
            }

            if (Tuples is { } tuples)
            {
                ArrayPool<long>.Shared.Return(tuples.Ids, clearArray: true);
            }

            if (DoubleGroups is not null)
            {
                foreach (var column in DoubleGroups)
                {
                    column?.Release();
                }
            }

            if (Records is not null)
            {
                ArrayPool<SqlRecord>.Shared.Return(Records, clearArray: true);
            }

            if (Selection.Length != 0)
            {
                ArrayPool<int>.Shared.Return(Selection, clearArray: true);
            }

            foreach (var buffer in Scratch)
            {
                ArrayPool<int>.Shared.Return(buffer, clearArray: true);
            }
        }
    }
}
