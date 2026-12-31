// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Reflection-free SQL SELECT over mapped asynchronous rows.</summary>
public static class SqlExtensions
{
    /// <summary>Extension members for <c>IAsyncEnumerable&lt;T&gt;</c>.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="source">The row stream.</param>
    extension<T>(IAsyncEnumerable<T> source)
    {
        /// <summary>Supports SELECT columns FROM name, an optional WHERE predicate, ORDER BY and LIMIT/OFFSET. Column names are case insensitive. Ordering buffers the source.</summary>
        /// <param name="sql">The SELECT statement.</param>
        /// <param name="columns">Explicit column accessors.</param>
        /// <returns>The projected rows.</returns>
        /// <exception cref="FormatException">Unsupported syntax or duplicate projection.</exception>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, IReadOnlyDictionary<string, Func<T, object?>> columns) =>
            source.QuerySql(sql, columns, CancellationToken.None);

        /// <summary>Supports SELECT columns FROM name, an optional WHERE predicate, ORDER BY and LIMIT/OFFSET. Column names are case insensitive. Ordering buffers the source.</summary>
        /// <param name="sql">The SELECT statement.</param>
        /// <param name="columns">Explicit column accessors.</param>
        /// <param name="cancellationToken">Cancels this query.</param>
        /// <returns>The projected rows.</returns>
        /// <exception cref="FormatException">Unsupported syntax or duplicate projection.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, IReadOnlyDictionary<string, Func<T, object?>> columns, CancellationToken cancellationToken)
        {
            var original = sql;
            try
            {
                sql = SqlQuotedNames.Lower(SqlComments.Prepare(sql, cancellationToken));
                ArgumentNullException.ThrowIfNull(source);
                return new SqlDiagnosticRows(original, SqlScope.Execute(sql, BindStream, cancellationToken).Rows);

                SqlResult BindStream(Match statement)
                {
                    if (statement.Groups["right"].Success)
                    {
                        throw new FormatException("JOIN requires a database catalog.");
                    }

                    return Bind(source, statement, columns, cancellationToken);
                }
            }
            catch (Exception error)
            {
                SqlDiagnostic.Attach(error, original);
                throw;
            }
        }
    }

    /// <summary>Binds column accessors to the selected table.</summary>
    /// <typeparam name="T">Stored row type.</typeparam>
    /// <param name="source">Captured snapshot rows.</param>
    /// <param name="statement">Parsed SQL.</param>
    /// <param name="columns">Schema accessors.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <param name="visible">Optional join wildcard projection.</param>
    /// <param name="queries">Bound subquery values.</param>
    /// <param name="scan">Source layout and whether an exact index limits the scan to one candidate.</param>
    /// <returns>Executable stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SqlResult Bind<T>(
        IAsyncEnumerable<T> source,
        Match statement,
        IReadOnlyDictionary<string, Func<T, object?>> columns,
        CancellationToken cancellationToken,
        string[]? visible = null,
        SqlSubqueries? queries = null,
        (SqlLayout? Layout, bool PointLookup) scan = default)
    {
        var (layout, pointLookup) = scan;
        source = SqlSampling.Scan(source, statement, cancellationToken);
        if (queries is { HasOperands: true })
            {
                queries.PrepareGroups(statement);
            }

        if (queries?.RequiresApply(statement) == true)
        {
            var mapped = new Dictionary<string, Func<SqlApplied<T>, object?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, read) in columns)
            {
                mapped.Add(name, Applied(read));
            }

            var operands = new SqlDependent<SqlApplied<T>>();
            var rows = queries.Apply(source, statement, columns, operands, cancellationToken);
            var applied = new SqlPlan<SqlApplied<T>>(rows, statement, mapped, visible, queries, operands);
            return new(applied.Names, applied.Core(cancellationToken), Origin(applied.CastTypes, applied.Structs, applied.Policies, applied.RenamedDuplicates));
        }

        var plan = new SqlPlan<T>(source, statement, columns, visible, queries, null, pointLookup ? null : layout);
        return new(plan.Names, plan.Core(cancellationToken), Origin(plan.CastTypes, plan.Structs, plan.Policies, plan.RenamedDuplicates));

        SqlOrigin Origin(string?[]? types, ISqlStruct?[]? structs, SqlTextPolicy[]? policies, bool renamed)
        {
            var origin = new SqlOrigin(layout, statement, types, structs) { Policies = policies };
            return renamed ? origin with { RenamedDuplicates = true } : origin;
        }

        static Func<SqlApplied<T>, object?> Applied(Func<T, object?> read) =>
            SqlCollatedReader<SqlApplied<T>>.Attach(SqlStaticType.Attach<SqlApplied<T>>(pair => read(pair.Row), SqlStaticType.Of(read)), SqlCollatedReader<T>.Of(read));
    }

    /// <summary>Parsed query state.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    private sealed class SqlPlan<T> : ISqlSetProjection
    {
        /// <summary>WHERE capture group name.</summary>
        private const string FilterGroup = "filter";

        /// <summary>HAVING capture group name.</summary>
        private const string HavingGroup = "having";

        /// <summary>WINDOW capture group name.</summary>
        private const string WindowsGroup = "windows";

        /// <summary>QUALIFY capture group name.</summary>
        private const string QualifyGroup = "qualify";

        /// <summary>Window detection shared by projection and trailing clauses.</summary>
        private static readonly Predicate<string> ContainsWindow = SqlWindowExpressions.Contains;

        /// <summary>Shared scalar result layout.</summary>
        private readonly SqlRowProjector<T> _projector;

        /// <summary>Optional expansion or duplicate elimination stage.</summary>
        private readonly Func<CancellationToken, IAsyncEnumerable<Row>>? _pipeline;

        /// <summary>Collations of expanded outputs, or null when no output is an expanded collated list.</summary>
        private readonly SqlTextPolicy[]? _expanded;

        /// <summary>Optional grouped projection.</summary>
        private readonly SqlAggregate<T>? _aggregate;

        /// <summary>Optional window projection.</summary>
        private readonly SqlWindowProjection<T>? _window;

        /// <summary>Windows evaluated after grouped reduction.</summary>
        private readonly SqlGroupedWindow<T>? _groupedWindow;

        /// <summary>Bound finite-budget window path, when byte accounting is enabled.</summary>
        private readonly string? _windowSpill;

        /// <summary>Asynchronous input supplied by the caller.</summary>
        private readonly IAsyncEnumerable<T> _source;

        /// <summary>Case-insensitive accessors.</summary>
        private readonly Dictionary<string, Func<T, object?>> _mapping;

        /// <summary>Columns in projection order.</summary>
        private readonly string[] _names;

        /// <summary>Bound WHERE predicate.</summary>
        private readonly Func<T, bool?>? _filter;

        /// <summary>Whether the input applies its WHERE predicate in batches.</summary>
        private readonly bool _batchFiltered;

        /// <summary>Sort key column.</summary>
        private readonly SqlOrder[] _order;

        /// <summary>Whether a projection includes a volatile application or random call.</summary>
        private readonly bool _volatileProjection;

        /// <summary>Whether sorting needs the generated fields before pagination.</summary>
        private readonly bool _orderedProjection;

        /// <summary>Whether this ordinary full sort uses the query byte budget.</summary>
        private readonly bool _budgetedOrder;

        /// <summary>Streaming allowance before any percentage calculation, independent of buffer indexing.</summary>
        private readonly long _streamLimit;

        /// <summary>Includes peers of the final requested row.</summary>
        private readonly bool _withTies;

        /// <summary>Number of qualifying rows to skip.</summary>
        private readonly int _offset;

        /// <summary>Fractional page applied after the complete projection.</summary>
        private readonly SqlPercentLimit.Percentage? _percent;

        /// <summary>First row of a percentage page.</summary>
        private readonly int _percentOffset;

        /// <summary>Scan or aggregate lowered onto the vector batch kernels, if any.</summary>
        private readonly SqlVectorizedPlan? _vectorized;

        /// <summary>Original statement cancellation for independently enumerated scalar projections.</summary>
        private CancellationToken _token;

        /// <summary>Initializes a new instance of the <see cref="SqlPlan{T}"/> class.</summary>
        /// <param name="source">Source rows.</param>
        /// <param name="match">Parsed query.</param>
        /// <param name="columns">Column accessors.</param>
        /// <param name="visible">Optional join wildcard projection.</param>
        /// <param name="queries">Bound subquery values.</param>
        /// <param name="operands">Dependent results attached to each input row.</param>
        /// <param name="layout">Layout of a directly scanned table whose records are the rows.</param>
        /// <exception cref="FormatException">Unsupported syntax or duplicate projection.</exception>
        public SqlPlan(
            IAsyncEnumerable<T> source,
            Match match,
            IReadOnlyDictionary<string, Func<T, object?>> columns,
            string[]? visible,
            SqlSubqueries? queries,
            SqlDependent<T>? operands,
            SqlLayout? layout = null)
        {
            columns = SqlQuotedNames.Name<T, Func<T, object?>>(columns, match.Value, visible is not null);
            _mapping = new(columns, StringComparer.OrdinalIgnoreCase);
            ValidateColumns(_mapping);
            var selected = SqlGrammar.Projection(match, out var distinct);
            (_names, queries, RenamedDuplicates) = BindFields(match, selected, columns, visible, queries);
            var expansion = new SqlColumns(new(visible ?? columns.Keys, _mapping.Keys, visible is not null));
            (_source, _filter, _batchFiltered) = BindScan(source, match, queries, operands, expansion);
            var scanColumns = _mapping;
            _volatileProjection = Array.Exists(_names, SqlRandom.ContainsCall) || ContainsApplicationProjection();

            if (Array.Exists(_names, name => !_mapping.ContainsKey(name) && SqlUnnestSyntax.Required(name)))
            {
                (_pipeline, CastTypes, _expanded) = ExpandLists(match, distinct);
                _order = [];
                return;
            }

            var order = match.Groups["order"].Value;
            var group = match.Groups["group"].Value;
            var grouped = IsGrouped(selected, group, match.Groups[HavingGroup].Value, match.Groups[QualifyGroup].Value, order, out var windows);
            _ = SqlWindowNames.Parse(match.Groups[WindowsGroup].Value);
            var qualify = match.Groups[QualifyGroup].Value;
            if (windows)
            {
                (_groupedWindow, _window, _order, CastTypes, _windowSpill) = BindWindows(match, queries, distinct is not null, grouped);
            }
            else if (qualify.Length != 0)
            {
                throw new FormatException("QUALIFY requires a window projection.");
            }
            else if (grouped)
            {
                _aggregate = BindAggregate(group, order, match.Groups[HavingGroup].Value, queries);
                (_vectorized, _order, CastTypes) = (_aggregate.Vectorize(layout, match.Groups[FilterGroup].Value, _mapping), _aggregate.Order, _aggregate.Declarations());
            }
            else
            {
                (_mapping, _order, _orderedProjection) = BindScalar(order, queries);
                ValidateProjection();
                SqlRecursiveResolution.BindArithmetic(source, _names, _mapping);
                CastTypes = SqlCastReader<T>.Declarations(_names, _mapping, out var structs);
                Structs = structs;
                _projector = new(_names, _mapping);
            }

            (_streamLimit, _offset, _percent, _percentOffset) = SqlPercentLimit.Resolve(match);
            _withTies = SqlOrder.WithTies(match, _order);
            if (distinct is not null)
            {
                var keys = distinct.Length == 0 ? _names : expansion.Keys(distinct);
                (_pipeline, _vectorized) = BindOutputDistinct(layout, keys, scanColumns, match.Groups[FilterGroup].Value, queries);
            }

            (_budgetedOrder, _vectorized) = BindExecution(layout, match, scanColumns);
        }

        /// <summary>Gets projected column names, including aggregate aliases.</summary>
        internal string[] Names => _names;

        /// <summary>Gets whether duplicate output labels were assigned distinct storage keys.</summary>
        internal bool RenamedDuplicates { get; }

        /// <summary>Gets explicit casts retained independently of materialized rows.</summary>
        internal string?[]? CastTypes { get; }

        /// <summary>Gets struct fields by result position.</summary>
        internal ISqlStruct?[]? Structs { get; }

        /// <summary>Gets explicit output collations by result position, or null when none are collated.</summary>
        internal SqlTextPolicy[]? Policies => Collate();

        /// <summary>Gets the limit representable by an indexed result buffer.</summary>
        private int BoundedLimit => (int)Math.Min(_streamLimit, int.MaxValue);

        /// <summary>Gets the maximum count after retaining boundary peers.</summary>
        private int PageLimit => _withTies ? int.MaxValue : BoundedLimit;

        /// <summary>Gets a value indicating whether results require a buffered projection.</summary>
        private bool RequiresMaterialization => _window is not null || _groupedWindow is not null || _aggregate is not null;

        /// <summary>Gets whether grouping is required before projection.</summary>
        private bool HasGroups => _aggregate is not null || _groupedWindow is not null;

        /// <summary>Gets whether window evaluation is required.</summary>
        private bool HasWindows => _window is not null || _groupedWindow is not null;

        /// <summary>Enumerates projected rows.</summary>
        /// <param name="cancellationToken">The cancellationToken value.</param>
        /// <returns>The query operation result.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerable<Row> Core(CancellationToken cancellationToken)
        {
            SqlExplain.Plan(_names, _batchFiltered || _filter is not null, _order.Length, BoundedLimit, _offset, HasGroups, (HasWindows, _windowSpill));
            SqlExplain.Vectorized(_vectorized);
            if (_budgetedOrder)
            {
                SqlExplain.Field("sort", "spill-capable");
            }

            if (_pipeline is null && _percent is null && _order.Length == 0 && !RequiresMaterialization)
            {
                _token = cancellationToken;
                return this;
            }

            var rows = _pipeline is null ? Scan(_projector, null, cancellationToken) : _pipeline(cancellationToken);
            return _percent is { } percent ? SqlPercentLimit.Read(rows, percent, _percentOffset, cancellationToken) : rows;
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            Scan(_projector, null, _token).GetAsyncEnumerator(cancellationToken);

        /// <inheritdoc/>
        public IAsyncEnumerable<Row> Promote(Func<object, object?>?[] conversions)
        {
            Dictionary<string, Func<T, object?>>? aligned = null;
            for (var i = 0; i < conversions.Length; i++)
            {
                if (conversions[i]?.Target is not SqlColumn { Structure: { } target }
                    || _mapping[_names[i]].Target is not SqlStructReader<T> source
                    || source.Promote(target) is not { } pack)
                {
                    continue;
                }

                aligned ??= new(_mapping, StringComparer.OrdinalIgnoreCase);
                aligned[_names[i]] = pack;
                conversions[i] = null;
            }

            return Scan(aligned is null ? _projector : new SqlRowProjector<T>(_names, aligned), conversions, _token);
        }

        /// <summary>Checks source accessors before binding expressions.</summary>
        /// <param name="columns">Source schema.</param>
        private static void ValidateColumns(Dictionary<string, Func<T, object?>> columns)
        {
            foreach (var column in columns)
            {
                ArgumentNullException.ThrowIfNull(column.Value);
            }
        }

        /// <summary>Checks post-projection clauses without allocating a temporary array on every query.</summary>
        /// <param name="qualify">Window predicate.</param>
        /// <param name="order">Final sort terms.</param>
        /// <param name="test">Expression classifier.</param>
        /// <returns>Whether a supplied clause matches.</returns>
        private static bool MatchesClause(string qualify, string order, Predicate<string> test) =>
            (qualify.Length != 0 && test(qualify)) || (order.Length != 0 && test(order));

        /// <summary>Binds visible fields and disambiguates repeated labels for positional consumers.</summary>
        /// <param name="statement">Parsed selection.</param>
        /// <param name="selected">Projection text.</param>
        /// <param name="columns">Input columns.</param>
        /// <param name="visible">Optional joined wildcard.</param>
        /// <param name="queries">Query scope and output binding mode.</param>
        /// <returns>Expanded expressions, their scope and whether any storage keys were replaced.</returns>
        private (string[] Names, SqlSubqueries? Queries, bool Renamed) BindFields(
            Match statement,
            string selected,
            IReadOnlyDictionary<string, Func<T, object?>> columns,
            string[]? visible,
            SqlSubqueries? queries)
        {
            var names = SqlProjection.Bind(statement, selected, columns, _mapping, visible);
            return queries?.Positional == true && SqlProjection.Disambiguate(names, _mapping, statement.ValueSpan) is { } aliases
                ? (names, queries.WithProjectionAliases(aliases), true)
                : (names, queries, false);
        }

        /// <summary>Determines whether the query needs a reduction.</summary>
        /// <param name="selected">Projection text.</param>
        /// <param name="group">Grouping clause.</param>
        /// <param name="having">Group predicate.</param>
        /// <param name="qualify">Post-window predicate.</param>
        /// <param name="order">Final ordering.</param>
        /// <param name="windows">Whether this projection includes a window.</param>
        /// <returns>Whether to group.</returns>
        /// <exception cref="FormatException">A window uses an application aggregate.</exception>
        private bool IsGrouped(string selected, string group, string having, string qualify, string order, out bool windows)
        {
            windows = Array.Exists(_names, ContainsWindow) || MatchesClause(qualify, order, ContainsWindow);
            if (SqlStatementBindings.Capture(_mapping) is { Aggregates.IsEmpty: false } service && Array.Exists(_names, service.CallsAggregate))
            {
                if (windows)
                {
                    throw new FormatException("Application aggregates cannot be combined with OVER in the same projection.");
                }

                return true;
            }

            var aggregate = (selected != "*" && Array.Exists(_names, SqlWindowExpressions.HasReduction))
                || MatchesClause(qualify, order, SqlWindowExpressions.HasReduction);
            return aggregate || group.Length > 0 || having.Length > 0;
        }

        /// <summary>Applies distinctness, ordering and paging to the expanded output.</summary>
        /// <param name="match">Original statement.</param>
        /// <param name="distinct">Optional distinct keys.</param>
        /// <returns>Executable list projection with its column types and collations.</returns>
        /// <exception cref="FormatException">Conflicting projection stages.</exception>
        private (Func<CancellationToken, IAsyncEnumerable<Row>> Pipeline, string?[] Types, SqlTextPolicy[]? Policies) ExpandLists(Match match, string[]? distinct)
        {
            var groups = match.Groups;
            if (groups["group"].Success || groups[HavingGroup].Success || groups["qualify"].Success || groups["windows"].Success)
            {
                throw new FormatException("Use a derived table to group or window expanded rows.");
            }

            var unnest = new SqlUnnest<T>(_names, _mapping);
            var fetch = groups["fetch"];
            if (SqlUnnestSyntax.Streaming(groups, distinct) && !fetch.Success)
            {
                return (token => unnest.Read(_source, _filter, token), unnest.Declarations, unnest.Policies);
            }

            var query = SqlUnnestSyntax.Tail(groups, distinct);
            if (fetch.Success)
            {
                query = SqlGrammar.Parse($"{query.Value} FETCH FIRST {fetch.Value} ROWS {groups["fetchmode"].Value}");
            }

            var fields = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < _names.Length; index++)
            {
                var name = _names[index];
                fields.Add(name, SqlCollatedReader<Row>.Inherit(row => row[name], SqlTextPolicy.At(unnest.Policies, index)));
            }

            return (new SqlPlan<Row>(unnest.Read(_source, _filter, CancellationToken.None), query, fields, null, null, null).Core, unnest.Declarations, unnest.Policies);
        }

        /// <summary>Binds ordinary grouping and records volatile projections for finite-budget replay.</summary>
        /// <param name="group">Grouping clause.</param>
        /// <param name="order">Requested ordering.</param>
        /// <param name="having">Group predicate.</param>
        /// <param name="queries">Bound subquery context.</param>
        /// <returns>Aggregate execution plan.</returns>
        private SqlAggregate<T> BindAggregate(string group, string order, string having, SqlSubqueries? queries) =>
            new(_names, group, _mapping, order, having, SqlComparison.Values, queries)
            {
                VolatileProjection = SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue
                    && (_volatileProjection || queries?.HasSequences == true || SqlRandom.ContainsCall(having)),
            };

        /// <summary>Selects a streaming distinct scan or preserves the existing materialized plan.</summary>
        /// <param name="layout">Direct table layout.</param>
        /// <param name="keys">Bound distinct keys.</param>
        /// <param name="scanColumns">Source predicate scope.</param>
        /// <param name="filter">Predicate text.</param>
        /// <param name="queries">Subquery context.</param>
        /// <returns>The output stream factory and corresponding scan or reduction plan.</returns>
        private (Func<CancellationToken, IAsyncEnumerable<Row>> Pipeline, SqlVectorizedPlan? Plan) BindOutputDistinct(
            SqlLayout? layout,
            string[] keys,
            Dictionary<string, Func<T, object?>> scanColumns,
            string filter,
            SqlSubqueries? queries)
        {
            var plan = SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue
                ? null
                : VectorizeDistinct(layout, keys, scanColumns, filter);
            return plan is null
                ? (BindDistinct(keys, queries), _vectorized)
                : (token => Scan(_projector, null, token), plan);
        }

        /// <summary>Binds a direct distinct scan using the pre-alias predicate scope.</summary>
        /// <param name="layout">Direct table layout.</param>
        /// <param name="keys">Projected or hidden keys.</param>
        /// <param name="scanColumns">WHERE inputs before projection aliases were added.</param>
        /// <param name="filter">Predicate text.</param>
        /// <returns>A streaming plan or null to retain scalar winner selection.</returns>
        private SqlVectorizedPlan? VectorizeDistinct(SqlLayout? layout, string[] keys, Dictionary<string, Func<T, object?>> scanColumns, string filter)
        {
            if (RequiresMaterialization || _volatileProjection)
            {
                return null;
            }

            var plan = SqlVectorizedPlan.Select(layout, _names, _mapping, string.Empty);
            if (plan is null || !plan.BindOutputDistinct(keys, _mapping, _names) || (_order.Length != 0 && !BindScanOrder(plan)))
            {
                return null;
            }

            return filter.Length == 0 || plan.Filter(filter, name => scanColumns.GetValueOrDefault(name)) ? plan : null;
        }

        /// <summary>Binds keys against the source or the completed aggregate and window output.</summary>
        /// <param name="keys">Distinct keys.</param>
        /// <param name="queries">Subquery context.</param>
        /// <returns>Executable result stream.</returns>
        /// <exception cref="FormatException">A sort key of a grouped result is not projected.</exception>
        private Func<CancellationToken, IAsyncEnumerable<Row>> BindDistinct(string[] keys, SqlSubqueries? queries)
        {
            if (!RequiresMaterialization)
            {
                var scalar = new SqlDistinct<T>(keys, _mapping, _order, _projector.Project, queries?.HasSequences == true || _volatileProjection);
                return token => scalar.Run(_source, _filter, (_offset, BoundedLimit, _withTies), token);
            }

            if (_aggregate?.HasHiddenOrder == true)
            {
                throw new FormatException("ORDER BY must reference a projected column when the result is DISTINCT.");
            }

            var columns = new Dictionary<string, Func<Row, object?>>(StringComparer.OrdinalIgnoreCase);
            var policies = Collate();
            for (var index = 0; index < _names.Length; index++)
            {
                var name = _names[index];
                columns.Add(name, SqlCollatedReader<Row>.Attach(row => row[name], SqlTextPolicy.At(policies, index)));
            }

            var output = new SqlDistinct<Row>(keys, columns, _order, static row => row, false);
            return token => output.Run(Completed(token), null, (_offset, BoundedLimit, _withTies), token);
        }

        /// <summary>Finds the explicit collation of each output so derived queries can inherit it.</summary>
        /// <returns>Policies by output position, or null when none are collated.</returns>
        private SqlTextPolicy[]? Collate()
        {
            if (_expanded is not null)
            {
                return _expanded;
            }

            SqlTextPolicy[]? policies = null;
            for (var index = 0; index < _names.Length; index++)
            {
                var policy = Collation(_names[index]);
                if (!policy.IsDefined)
                {
                    continue;
                }

                policies ??= new SqlTextPolicy[_names.Length];
                policies[index] = policy;
            }

            return policies;
        }

        /// <summary>Finds the explicit collation of one output.</summary>
        /// <param name="name">Output name.</param>
        /// <returns>The output's policy.</returns>
        private SqlTextPolicy Collation(string name)
        {
            if (_groupedWindow is not null)
            {
                return _groupedWindow.Collation(name);
            }

            if (_window is not null)
            {
                return _window.Collation(name);
            }

            if (_aggregate is not null)
            {
                return _aggregate.Collation(name);
            }

            return _mapping.TryGetValue(name, out var read) ? SqlCollatedReader<T>.Of(read) : default;
        }

        /// <summary>Yields materialized rows before pagination.</summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>Completed results.</returns>
        private async IAsyncEnumerable<Row> Completed([EnumeratorCancellation] CancellationToken token)
        {
            CheckWindowBudget();
            var results = await MaterializeAsync(token).ConfigureAwait(false);
            foreach (var row in results)
            {
                yield return row;
            }
        }

        /// <summary>Streams ordinary SELECT queries.</summary>
        /// <param name="projector">Bound fields including conversions fused into constructors.</param>
        /// <param name="conversions">Set conversions applied before publishing each row.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>Projected results.</returns>
        private IAsyncEnumerable<Row> Scan(SqlRowProjector<T> projector, Func<object, object?>?[]? conversions, CancellationToken cancellationToken)
        {
            if (_budgetedOrder)
            {
                return BudgetedOrder(projector, conversions, cancellationToken);
            }

            if (BoundedLimit == 0 || RequiresMaterialization || (_order.Length != 0 && _vectorized is null))
            {
                return BufferedRows(cancellationToken);
            }

            return _vectorized is not null && _order.Length == 0
                ? _vectorized.ScanAsync(projector, conversions, (IAsyncEnumerable<SqlRecord>)_source, _streamLimit, _offset, cancellationToken)
                : ScanRows(projector, conversions, cancellationToken);
        }

        /// <summary>Produces empty, materialized or ordered pages without entering the streaming scan.</summary>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>Projected results.</returns>
        private async IAsyncEnumerable<Row> BufferedRows([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (BoundedLimit == 0)
            {
                yield break;
            }

            if (_windowSpill is { } path)
            {
                CheckWindowBudget();
                await foreach (var row in SpilledWindow(path, cancellationToken).ConfigureAwait(false))
                {
                    yield return row;
                }

                yield break;
            }

            if (RequiresMaterialization)
            {
                var results = await GroupResultsAsync(cancellationToken).ConfigureAwait(false);
                await AsyncWork.BeforeSortAsync(results.Count, cancellationToken).ConfigureAwait(false);
                foreach (var result in GroupPage(results, cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return result;
                }

                yield break;
            }

            var outputs = CreateOutputs();
            var sorted = await SortAsync(outputs, cancellationToken).ConfigureAwait(false);
            var count = Math.Min(sorted.Count - _offset, PageLimit);
            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = sorted[index + _offset];
                yield return Output(item.Row, item.Slot, outputs);
            }
        }

        /// <summary>Streams records through the scalar or batch predicate path.</summary>
        /// <param name="projector">Bound projection and conversions.</param>
        /// <param name="conversions">Optional set operand conversions.</param>
        /// <param name="cancellationToken">Enumeration cancellation.</param>
        /// <returns>Matching projected rows.</returns>
        private async IAsyncEnumerable<Row> ScanRows(SqlRowProjector<T> projector, Func<object, object?>?[]? conversions, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (_vectorized is not null)
            {
                var page = await _vectorized.OrderedScanAsync((IAsyncEnumerable<SqlRecord>)_source, BoundedLimit, _offset, cancellationToken).ConfigureAwait(false);
                if (_vectorized.Computed)
                {
                    foreach (var result in _vectorized.ProjectPage(projector, conversions, page, cancellationToken))
                    {
                        yield return result;
                    }

                    yield break;
                }

                foreach (var item in page)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return projector.ProjectScan((T)(object)item, conversions);
                }

                yield break;
            }

            var remaining = _streamLimit;
            var skip = _offset;
            await using var cursor = _source.GetAsyncEnumerator(cancellationToken);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = cursor.Current;
                if (!Matches(row))
                {
                    continue;
                }

                if (skip > 0)
                {
                    skip--;
                    continue;
                }

                yield return projector.ProjectScan(row, conversions);
                remaining--;
                if (remaining == 0)
                {
                    yield break;
                }
            }
        }

        /// <summary>Orders a byte-budgeted scan with the shared SQL order and projection bindings.</summary>
        /// <param name="projector">Bound output projection.</param>
        /// <param name="conversions">Optional set operand conversions.</param>
        /// <param name="token">Statement and enumeration cancellation.</param>
        /// <returns>Projected rows in stable SQL order.</returns>
        private async IAsyncEnumerable<Row> BudgetedOrder(
            SqlRowProjector<T> projector,
            Func<object, object?>?[]? conversions,
            [EnumeratorCancellation] CancellationToken token)
        {
            var sort = new SqlExternalSort(SqlStatementLimits.Resources!, _order, SqlStatementLimits.Active.BufferRows);
            await foreach (var entry in sort.PageAsync(SortInput((projector, token)), _offset, BoundedLimit, _withTies, token).ConfigureAwait(false))
            {
                yield return _orderedProjection ? (Row)entry.Payload! : projector.ProjectScan((T)entry.Payload!, conversions);
            }
        }

        /// <summary>Evaluates ordering keys once and preserves the source row for projection.</summary>
        /// <param name="input">Bound output projection and the cursor's already combined cancellation token.</param>
        /// <returns>Matching rows and their evaluated ordering keys.</returns>
        private async IAsyncEnumerable<SqlSortEntry> SortInput((SqlRowProjector<T> Projector, CancellationToken Token) input)
        {
            var (projector, token) = input;
            var selectors = Array.ConvertAll(_order, key => _mapping[key.Name]);
            long position = 0;
            await foreach (var item in _source.WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (!Matches(item))
                {
                    continue;
                }

                var output = _orderedProjection ? projector.Project(item) : null;
                var keys = new object?[selectors.Length];
                for (var index = 0; index < selectors.Length; index++)
                {
                    var raw = output is not null && output.TryGetValue(_order[index].Name, out var cached) ? cached : selectors[index](item);
                    keys[index] = _order[index].Validate(raw);
                }

                yield return new(position, keys, output is null ? item : output);
                position++;
            }
        }

        /// <summary>Appends a row of sort values or reuses a discarded row's space.</summary>
        /// <param name="keys">Flat sort buffer.</param>
        /// <param name="slot">Start of the key block.</param>
        /// <param name="selectors">Accessors in sort order.</param>
        /// <param name="item">Matching row.</param>
        /// <param name="outputs">Optional generated projections by retained slot.</param>
        private void CacheKeys(List<object?> keys, int slot, Func<T, object?>[] selectors, T item, Dictionary<int, SqlOutputRow>? outputs)
        {
            SqlOutputRow? output = null;
            if (outputs is not null)
            {
                output = _projector.Project(item);
                outputs[slot] = output;
            }

            for (var index = 0; index < selectors.Length; index++)
            {
                var raw = output is not null && output.TryGetValue(_order[index].Name, out var cached) ? cached : selectors[index](item);
                var value = _order[index].Validate(raw);
                if (slot == keys.Count)
                {
                    keys.Add(value);
                }
                else
                {
                    keys[slot] = value;
                }

                slot++;
            }
        }

        /// <summary>Resolves ordering after binding expressions to their labels.</summary>
        /// <param name="order">Sort clause.</param>
        /// <param name="queries">Hidden bindings.</param>
        /// <returns>Bound accessors, order and projection timing.</returns>
        private (Dictionary<string, Func<T, object?>> Mapping, SqlOrder[] Keys, bool Cache) BindScalar(string order, SqlSubqueries? queries)
        {
            var expressions = queries?.HasSequences == true && order.Length != 0 ? (string[])_names.Clone() : null;
            var aliases = SqlProjection.BindAliases(_names, _mapping, queries?.Outer, queries);
            var keys = SqlOrder.Bind(order, _names, arithmetic: true);
            for (var index = 0; index < keys.Length; index++)
            {
                var key = keys[index];
                if (!aliases.ContainsKey(key.Name) && key.Name.AsSpan().ContainsAny(SqlOrder.ExpressionMarkers))
                {
                    aliases.Add(key.Name, new SqlExpression<T>(key.Name, aliases) { Outer = queries?.Outer }.Bind());
                }

                keys[index] = key.WithCollation(aliases.TryGetValue(key.Name, out var read) ? SqlCollatedReader<T>.Of(read) : default);
            }

            return (aliases, keys, CacheOrdered(expressions, keys));
        }

        /// <summary>Checks whether sorting must retain generated projections.</summary>
        /// <param name="expressions">Unbound sequence expressions, when present.</param>
        /// <param name="keys">Bound ordering keys.</param>
        /// <returns>Whether to cache the projection.</returns>
        private bool CacheOrdered(string[]? expressions, SqlOrder[] keys) =>
            (expressions is not null && SqlSequenceBindings.Ordered(expressions, _names, keys)) || (_volatileProjection && keys.Length != 0);

        /// <summary>Checks application calls after mapping the statement services.</summary>
        /// <returns>Whether an application projection must be evaluated once per candidate.</returns>
        private bool ContainsApplicationProjection()
        {
            if (SqlStatementBindings.Capture(_mapping) is not { } services)
            {
                return false;
            }

            foreach (var name in _names)
            {
                if (name.Contains("app_", StringComparison.OrdinalIgnoreCase) && services.ContainsVolatileApplication(name))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Allocates storage only for volatile ordering expressions.</summary>
        /// <returns>Optional sort slot cache.</returns>
        private Dictionary<int, SqlOutputRow>? CreateOutputs() => _orderedProjection ? [] : null;

        /// <summary>Returns the retained projection or constructs it on demand.</summary>
        /// <param name="row">Input row.</param>
        /// <param name="slot">Sort key offset.</param>
        /// <param name="outputs">Optional retained projections.</param>
        /// <returns>Output fields.</returns>
        private SqlOutputRow Output(T row, int slot, Dictionary<int, SqlOutputRow>? outputs) => outputs is null ? _projector.Project(row) : outputs[slot];

        /// <summary>Builds grouped or windowed output.</summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>Rows before final sorting.</returns>
        private ValueTask<List<Dictionary<string, object?>>> MaterializeAsync(CancellationToken token)
        {
            if (_groupedWindow is not null)
            {
                return _groupedWindow.EvaluateAsync(_source, _filter, token);
            }

            return _window is not null
                ? _window.EvaluateAsync(_source, _filter, token)
                : _aggregate!.ReduceAsync(_source, _filter, SqlComparison.Values, token);
        }

        /// <summary>Binds windows against source rows or completed groups.</summary>
        /// <param name="match">Parsed statement.</param>
        /// <param name="queries">Subquery bindings.</param>
        /// <param name="distinct">Require visible ordering.</param>
        /// <param name="grouped">Whether grouping precedes windows.</param>
        /// <returns>Bound stages, output ordering and declared types.</returns>
        private (SqlGroupedWindow<T>? Grouped, SqlWindowProjection<T>? Window, SqlOrder[] Order, string?[]? Types, string? Spill)
            BindWindows(Match match, SqlSubqueries? queries, bool distinct, bool grouped)
        {
            if (grouped)
            {
                var window = new SqlGroupedWindow<T>(_names, _mapping, match, queries, distinct);
                return (window, null, window.Order, window.Declarations, WindowSpillPath(distinct, match.Value, null, window));
            }

            var projection = new SqlWindowProjection<T>(
                _names,
                _mapping,
                match.Groups[QualifyGroup].Value,
                match.Groups["order"].Value,
                SqlWindowNames.Parse(match.Groups[WindowsGroup].Value),
                queries,
                distinct);
            return (null, projection, projection.Order, projection.Declarations, WindowSpillPath(distinct, match.Value, projection, null));
        }

        /// <summary>Retains only the ordered aggregate page prefix while groups finish.</summary>
        /// <param name="token">Cancellation.</param>
        /// <returns>Completed output rows.</returns>
        private async ValueTask<List<Dictionary<string, object?>>> GroupResultsAsync(CancellationToken token)
        {
            if (_aggregate is null || _order.Length == 0)
            {
                return await MaterializeAsync(token).ConfigureAwait(false);
            }

            var top = new SqlGroupTopN(_order, PageLimit, _offset, token);
            _ = await _aggregate.ReduceAsync(_source, _filter, SqlComparison.Values, token, top.Add).ConfigureAwait(false);
            return top.Finish();
        }

        /// <summary>Orders grouped outputs and applies the requested page bounds.</summary>
        /// <param name="results">Mutable group outputs.</param>
        /// <param name="cancellationToken">Cancels ordering comparisons.</param>
        /// <returns>Projected result page.</returns>
        private IEnumerable<Dictionary<string, object?>> GroupPage(List<Dictionary<string, object?>> results, CancellationToken cancellationToken)
        {
            if (_aggregate is null && _order.Length != 0)
            {
                var positions = new Dictionary<Dictionary<string, object?>, int>();
                for (var index = 0; index < results.Count; index++)
                {
                    positions.Add(results[index], index);
                }

                AsyncWork.Sort(results, CompareGroups, cancellationToken);

                int CompareGroups(Dictionary<string, object?> left, Dictionary<string, object?> right)
                {
                    foreach (var key in _order)
                    {
                        var result = key.Compare(left[key.Name], right[key.Name]);
                        if (result != 0)
                        {
                            return result;
                        }
                    }

                    return positions[left].CompareTo(positions[right]);
                }
            }

            for (var index = _offset; index < results.Count && (index - _offset < BoundedLimit || (_withTies && SqlOrder.Peers(_order, results[index - 1], results[index]))); index++)
            {
                yield return _aggregate?.Reveal(results[index]) ?? results[index];
            }
        }

        /// <summary>Lowers streaming direct projections while retaining existing aggregate plans.</summary>
        /// <param name="layout">Optional directly scanned layout.</param>
        /// <param name="match">Parsed statement.</param>
        /// <param name="scanColumns">WHERE inputs before projection aliases were added.</param>
        /// <returns>The supported vector plan, or null.</returns>
        private SqlVectorizedPlan? VectorizeSelect(SqlLayout? layout, Match match, Dictionary<string, Func<T, object?>> scanColumns)
        {
            if (_pipeline is not null || RequiresMaterialization)
            {
                return _vectorized;
            }

            var plan = SqlVectorizedPlan.Select(layout, _names, _mapping, match.Groups[FilterGroup].Value, scanColumns);
            if (plan is null || _order.Length == 0)
            {
                return plan;
            }

            return BindScanOrder(plan) ? plan : null;
        }

        /// <summary>Binds the ordering terms and selects a bounded or complete sort.</summary>
        /// <param name="plan">Projection with optional distinct keys.</param>
        /// <returns>Whether all ordering terms support batch evaluation.</returns>
        private bool BindScanOrder(SqlVectorizedPlan plan)
        {
            var fullSort = _withTies || (long)BoundedLimit + _offset >= int.MaxValue;
            return plan.BindOrder(_order, _mapping, fullSort, _withTies, _names);
        }

        /// <summary>Resolves parameter cells before selecting the input access path.</summary>
        /// <param name="source">Input relation.</param>
        /// <param name="match">Current query.</param>
        /// <param name="queries">Optional correlated operands.</param>
        /// <param name="operands">Per-row values.</param>
        /// <param name="expansion">Column selector schema.</param>
        /// <returns>Input, remaining filter and whether filtering is applied in batches.</returns>
        private (IAsyncEnumerable<T> Source, Func<T, bool?>? Filter, bool BatchFiltered) BindScan(
            IAsyncEnumerable<T> source,
            Match match,
            SqlSubqueries? queries,
            SqlDependent<T>? operands,
            SqlColumns expansion)
        {
            queries?.BindInputs(match, _mapping, operands);
            var filter = match.Groups[FilterGroup].Value;
            if (filter.Contains("COLUMNS", StringComparison.OrdinalIgnoreCase))
            {
                filter = expansion.Filter(filter);
            }

            var test = BindFilter(filter, operands, queries?.Outer);
            var scan = queries?.Optimize(source, filter, _mapping, operands, match) ?? source;

            // A SqlSeries is an IAsyncEnumerable<long>; the replacement has the same row type.
            return test is not null && scan is SqlSeries series && series.BatchFilter(filter) is { } filtered
                ? (SqlExplain.Source((IAsyncEnumerable<T>)(object)filtered), null, true)
                : (SqlExplain.Source(scan), test, false);
        }

        /// <summary>Transfers filtering to the dependent scan when a query has correlated expressions.</summary>
        /// <param name="filter">Optional WHERE clause.</param>
        /// <param name="operands">Per-row operand bindings.</param>
        /// <param name="outer">Lateral scalar scope.</param>
        /// <returns>Predicate for the ordinary scan, if needed.</returns>
        private Func<T, bool?>? BindFilter(string filter, SqlDependent<T>? operands, SqlCorrelation? outer)
        {
            if (filter.Length == 0)
            {
                return null;
            }

            var scalar = new SqlExpression<T>(filter, _mapping, true) { Outer = outer };
            var test = new SqlPredicate<T>(scalar, SqlComparison.Values, false).Bind();
            if (operands is null)
            {
                return test;
            }

            operands.Filter = test;
            return null;
        }

        /// <summary>Checks ungrouped projection and ordering bindings.</summary>
        private void ValidateProjection()
        {
            foreach (var name in _names)
            {
                Validate(name);
            }

            foreach (var key in _order)
            {
                Validate(key.Name);
            }
        }

        /// <summary>Checks a column binding before enumeration.</summary>
        /// <param name="name">The name value.</param>
        /// <exception cref="ArgumentException">Thrown when <c>!_mapping.ContainsKey(name)</c>.</exception>
        private void Validate(string name)
        {
            if (!_mapping.ContainsKey(name))
            {
                throw new ArgumentException($"Unknown mapped column '{SqlQuotedNames.DecodePath(name)}'.", "sql");
            }
        }

        /// <summary>Evaluates the optional filter.</summary>
        /// <param name="row">The row value.</param>
        /// <returns>The query operation result.</returns>
        private bool Matches(T row) => _filter is null || _filter(row) == true;

        /// <summary>Chooses the finite-budget path at binding time.</summary>
        /// <param name="distinct">Whether output deduplication follows the projection.</param>
        /// <param name="statement">SELECT syntax.</param>
        /// <param name="window">Projection over source rows, if bound.</param>
        /// <param name="grouped">Projection over grouped rows, if bound.</param>
        /// <returns>Selected budgeted path, or null for unlimited queries.</returns>
        private string? WindowSpillPath(bool distinct, string statement, SqlWindowProjection<T>? window, SqlGroupedWindow<T>? grouped)
        {
            if (SqlStatementLimits.Active.QueryMemoryBytes == long.MaxValue)
            {
                return null;
            }

            if (distinct)
            {
                return "memory-limit-error";
            }

            var volatileProjection = VolatileWindow(statement);
            return grouped?.SpillPath(volatileProjection) ?? window!.SpillPath(volatileProjection);
        }

        /// <summary>Runs the bounded window projection over the original rows or completed groups.</summary>
        /// <param name="path">Bound physical path.</param>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Window result page.</returns>
        private IAsyncEnumerable<Row> SpilledWindow(string path, CancellationToken token)
        {
            var page = (_order, _offset, BoundedLimit, _withTies, token);
            return _groupedWindow is { } grouped
                ? grouped.EvaluateSpilled(_source, _filter, path, page)
                : _window!.EvaluateSpilled(_source, _filter, path, page, false);
        }

        /// <summary>Rejects window shapes with no bounded execution path.</summary>
        /// <exception cref="InvalidOperationException">A finite memory budget requires a spill-capable shape.</exception>
        private void CheckWindowBudget()
        {
            if (_windowSpill == "memory-limit-error")
            {
                throw new InvalidOperationException("This window projection cannot spill with a finite query_memory_bytes limit.");
            }
        }

        /// <summary>Checks whether repartitioning could change expression evaluation order.</summary>
        /// <param name="statement">Original SELECT syntax.</param>
        /// <returns>Whether the statement contains a volatile call.</returns>
        private bool VolatileWindow(string statement) =>
            SqlRandom.ContainsCall(statement)
            || (SqlStatementBindings.Capture(_mapping)?.ContainsVolatileApplication(statement) ?? false);

        /// <summary>Determines whether to bind the spill-capable full sort.</summary>
        /// <returns>Whether the statement has a finite byte budget and needs a complete sort.</returns>
        private bool UsesBudgetedOrder() => _order.Length != 0 && BoundedLimit != 0 && _pipeline is null && !RequiresMaterialization
            && (_withTies || (long)BoundedLimit + _offset >= int.MaxValue) && SqlStatementLimits.Active.QueryMemoryBytes != long.MaxValue;

        /// <summary>Chooses between the bounded external sort and the ordinary scan plans.</summary>
        /// <param name="layout">Optional directly scanned layout.</param>
        /// <param name="match">Parsed statement.</param>
        /// <param name="scanColumns">WHERE inputs before projection aliases were added.</param>
        /// <returns>External sort selection and optional vector plan.</returns>
        private (bool BudgetedOrder, SqlVectorizedPlan? Vectorized) BindExecution(
            SqlLayout? layout,
            Match match,
            Dictionary<string, Func<T, object?>> scanColumns) =>
            UsesBudgetedOrder() ? (true, null) : (false, VectorizeSelect(layout, match, scanColumns));

        /// <summary>Caches keys in a flat buffer. For a bounded page the worst retained key owns the next reusable slot.</summary>
        /// <param name="outputs">Optional retained projections.</param>
        /// <param name="cancellationToken">Cancels reading.</param>
        /// <returns>Matching rows in stable order.</returns>
        private async ValueTask<List<(T Row, int Slot, long Position)>> SortAsync(Dictionary<int, SqlOutputRow>? outputs, CancellationToken cancellationToken)
        {
            var limits = SqlStatementLimits.Active;
            var sorted = new List<(T Row, int Slot, long Position)>();
            var selectors = Array.ConvertAll(_order, key => _mapping[key.Name]);
            var keys = new List<object?>();
            var capacity = _withTies ? int.MaxValue : (long)BoundedLimit + _offset;
            var heap = capacity < int.MaxValue
                ? new PriorityQueue<int, int>(Comparer<int>.Create((left, right) => CompareRows(sorted[right], sorted[left])))
                : null;
            var slot = 0;
            long position = 0;
            await using var cursor = _source.GetAsyncEnumerator(cancellationToken);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var item = cursor.Current;
                if (!Matches(item))
                {
                    continue;
                }

                CacheKeys(keys, slot, selectors, item, outputs);
                var candidate = (item, slot, position);
                position++;
                if (sorted.Count < capacity)
                {
                    limits.CheckBuffer(sorted.Count + 1L);
                    slot += selectors.Length;
                    sorted.Add(candidate);
                    heap?.Enqueue(sorted.Count - 1, sorted.Count - 1);
                }
                else
                {
                    var worst = heap!.Peek();
                    if (CompareRows(candidate, sorted[worst]) < 0)
                    {
                        _ = heap.Dequeue();
                        slot = sorted[worst].Slot;
                        sorted[worst] = candidate;
                        heap.Enqueue(worst, worst);
                    }
                }
            }

            await AsyncWork.SortAsync(sorted, CompareRows, cancellationToken).ConfigureAwait(false);
            SqlOrder.TrimPeers(sorted, keys, _order, _offset, BoundedLimit, _withTies);
            return sorted;

            int CompareRows((T Row, int Slot, long Position) left, (T Row, int Slot, long Position) right)
            {
                for (var index = 0; index < _order.Length; index++)
                {
                    var result = _order[index].Compare(keys[left.Slot + index], keys[right.Slot + index]);
                    if (result != 0)
                    {
                        return result;
                    }
                }

                return left.Position.CompareTo(right.Position);
            }
        }
    }
}
