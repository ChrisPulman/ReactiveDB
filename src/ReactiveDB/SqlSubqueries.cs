// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Typed subquery results for one enumeration of one SQL scope.</summary>
/// <param name="parameters">Qualified references to the enclosing row.</param>
/// <param name="sequences">Counter bindings visible in this query scope.</param>
/// <param name="time">Temporal values for this query.</param>
/// <param name="bindings">Captured immutable extension services.</param>
internal sealed class SqlSubqueries(SqlCorrelation? parameters = null, SqlSequenceBindings? sequences = null, SqlClock? time = null, SqlStatementBindings? bindings = null)
{
    /// <summary>Existence predicate.</summary>
    private const string Exists = "EXISTS";

    /// <summary>Array constructor.</summary>
    private const string ArrayMode = "ARRAY";

    /// <summary>Skips quoted text and set operands while locating query expressions.</summary>
    private static readonly Regex Expressions = new(
        @"'(?:[^']|'')*'|\b(?:UNION|INTERSECT|EXCEPT)(?:\s+ALL)?(?:\s+BY\s+NAME)?\s*\(|"
        + @"(?:(?:(?<op><>|!=|>=|<=|[<>=])\s*(?<mode>ANY|ALL|SOME)|(?<mode>\b(?:IN|EXISTS|ARRAY)))\s*)?(?<open>\()\s*(?:SELECT|VALUES|WITH|FROM)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Operands private to the outer expression binder.</summary>
    private readonly List<Slot> _slots = [];

    /// <summary>Original expression labels by rewritten fragment.</summary>
    private readonly Dictionary<string, string> _labels = [];

    /// <summary>Dependent sources by generated relation name.</summary>
    private Dictionary<string, SqlLateral>? _lateral;

    /// <summary>Gets the shared temporal values.</summary>
    internal SqlClock? Clock { get; } = time;

    /// <summary>Gets a value indicating whether projections may advance counters.</summary>
    internal bool HasSequences => sequences is not null;

    /// <summary>Gets a lateral scope for locally unresolved scalar names.</summary>
    internal SqlCorrelation? Outer => parameters is { Lateral: true } ? parameters : null;

    /// <summary>Allocates hidden bindings only when a scope needs them.</summary>
    /// <param name="parameters">Correlated operands.</param>
    /// <param name="sequences">Counter functions.</param>
    /// <param name="clock">Temporal bindings.</param>
    /// <param name="bindings">Captured extension services.</param>
    /// <returns>Optional scope data.</returns>
    internal static SqlSubqueries? Create(SqlCorrelation? parameters, SqlSequenceBindings? sequences, SqlClock? clock, SqlStatementBindings? bindings = null) =>
        parameters is null && sequences is null && clock is null && bindings is null ? null : new(parameters, sequences, clock, bindings);

    /// <summary>Finds an expression preceding the first derived input.</summary>
    /// <param name="text">Query block.</param>
    /// <param name="source">First derived input or minus one.</param>
    /// <param name="leading">Whether the input is an expression rather than a query block.</param>
    /// <returns>Next expression, if any.</returns>
    internal static Match? Find(string text, int source, bool leading = false)
    {
        for (var match = Expressions.Match(text); match.Success; match = match.NextMatch())
        {
            var open = match.Groups["open"];
            if (open.Success && (leading || open.Index > 0) && (source < 0 || open.Index < source))
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>Looks up a captured application table registration.</summary>
    /// <param name="name">Registered function name.</param>
    /// <returns>The captured registration, if present.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ApplicationTableFunction? Table(string name) => bindings?.Tables.GetValueOrDefault(name);

    /// <summary>Registers a derived input that needs the current left row.</summary>
    /// <param name="name">Generated relation name.</param>
    /// <param name="correlation">Input references.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AddLateral(string name, SqlCorrelation correlation) => (_lateral ??= []).Add(name, new(correlation, parameters));

    /// <summary>Finds a dependent join input.</summary>
    /// <param name="statement">Current join.</param>
    /// <returns>Bindings for the right input, when required.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SqlLateral? Lateral(Match statement) => _lateral?.GetValueOrDefault(statement.Groups["right"].Value);

    /// <summary>Binds dependent ON operands against both candidate rows, before outer padding.</summary>
    /// <param name="statement">Current join.</param>
    /// <param name="condition">Rewritten predicate.</param>
    /// <param name="schema">Columns visible to the predicate.</param>
    /// <returns>Optional per-candidate evaluator.</returns>
    internal (Func<Pair, CancellationToken, ValueTask>? Left, Func<Pair, CancellationToken, ValueTask>? Pair) BindJoin(Match statement, string condition, SqlJoinSchema schema)
    {
        JoinInputs? left = null;
        JoinInputs? pairs = null;
        foreach (var slot in _slots)
        {
            if (slot.Correlation is null || !condition.Contains(slot.Name, StringComparison.Ordinal))
            {
                continue;
            }

            var inputs = slot.Correlation.UsesRight(schema) ? pairs ??= new() : left ??= new();
            slot.Correlation.Bind(statement, schema.Scope, inputs.Assignments, parameters);
            inputs.Slots.Add(slot);
            slot.InJoin = true;
            schema.Scope.Add(slot.Name, SqlDeclaredReader<Pair>.Bind(_ => slot.Value, slot.Declaration));
        }

        return (left is null ? null : left.PrepareAsync, pairs is null ? null : pairs.PrepareAsync);
    }

    /// <summary>Checks one set operand for dependent references.</summary>
    /// <param name="statement">Current operand.</param>
    /// <returns>Whether any subquery depends on this operand.</returns>
    internal bool RequiresApply(Match statement)
    {
        foreach (var slot in _slots)
        {
            if (slot.Correlation is not null && !slot.InJoin && statement.ValueSpan.Contains(slot.Name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Replaces a nested query with a hidden operand.</summary>
    /// <param name="text">Enclosing query.</param>
    /// <param name="expression">Nested expression.</param>
    /// <param name="close">Closing parenthesis.</param>
    /// <param name="input">Bound query.</param>
    /// <param name="correlation">Outer references discovered in this operand.</param>
    /// <returns>Rewritten text.</returns>
    /// <exception cref="FormatException">Invalid projection width.</exception>
    internal string Add(string text, Match expression, int close, SqlResult input, SqlCorrelation correlation)
    {
        var mode = expression.Groups["mode"].Value.ToUpperInvariant();
        if (mode != Exists && input.Names.Length != 1)
        {
            throw new FormatException("A subquery operand must project one column.");
        }

        var single = mode is "" or Exists or ArrayMode;
        var index = _slots.Count;
        var prefix = single ? '$' : '@';
        var name = $"{prefix}{index}$";
        while (text.Contains(name, StringComparison.Ordinal))
        {
            index++;
            name = $"{prefix}{index}$";
        }

        var op = expression.Groups["op"].Value;
        var indexed = NeedsIndex(mode, op);
        _slots.Add(new(name, mode, input, indexed, correlation.Required ? correlation : null));
        var replacement = single ? name : $"{op}{mode} ({name})";
        _labels.Add(replacement, text[expression.Index..(close + 1)]);
        return string.Concat(text.AsSpan(0, expression.Index), replacement, text.AsSpan(close + 1));
    }

    /// <summary>Registers parameters and per-row operands against the input schema.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="statement">Bound statement.</param>
    /// <param name="columns">Input mappings.</param>
    /// <param name="operands">Hidden per-row results.</param>
    internal void BindInputs<T>(
        Match statement,
        Dictionary<string, Func<T, object?>> columns,
        SqlDependent<T>? operands)
    {
        if (operands is null)
        {
            parameters?.Discover(statement, columns);
        }

        Map(columns);
        if (operands is not null)
        {
            foreach (var (name, read) in operands.Bindings)
            {
                columns.Add(name, read);
            }
        }
    }

    /// <summary>Chooses a lookup once the filter has resolved its unqualified outer references.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="source">Original input.</param>
    /// <param name="filter">Bound predicate text.</param>
    /// <param name="columns">Local columns.</param>
    /// <param name="operands">Per-row operands already optimized on their underlying input.</param>
    /// <param name="statement">Inner statement including sampling clauses.</param>
    /// <returns>Selected input stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<T> Optimize<T>(IAsyncEnumerable<T> source, string filter, Dictionary<string, Func<T, object?>> columns, SqlDependent<T>? operands, Match statement) =>
        operands is null && parameters is not null ? parameters.Optimize(source, filter, columns, statement) : source;

    /// <summary>Registers operands after wildcard expansion.</summary>
    /// <typeparam name="T">Outer row type.</typeparam>
    /// <param name="columns">Expression bindings.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns)
    {
        parameters?.Map(columns);
        sequences?.Map(columns);
        Clock?.Map(columns);
        bindings?.Map(columns);
        foreach (var slot in _slots)
        {
            if (slot.Correlation is null)
            {
                columns[slot.Name] = SqlDeclaredReader<T>.Bind(_ => slot.Value, slot.Declaration);
            }
        }
    }

    /// <summary>Binds dependent operands and keeps their results with each row through sorting.</summary>
    /// <typeparam name="T">Outer row type.</typeparam>
    /// <param name="source">Outer scan.</param>
    /// <param name="statement">Enclosing query.</param>
    /// <param name="columns">Input accessors.</param>
    /// <param name="bindings">Hidden accessors for completed results.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Outer rows with captured operands.</returns>
    internal IAsyncEnumerable<SqlApplied<T>> Apply<T>(
        IAsyncEnumerable<T> source,
        Match statement,
        IReadOnlyDictionary<string, Func<T, object?>> columns,
        SqlDependent<SqlApplied<T>> bindings,
        CancellationToken token)
    {
        var assignments = new List<Action<T>>();
        var filter = statement.Groups["filter"].Value;
        if (parameters is not null)
        {
            var local = new Dictionary<string, Func<T, object?>>(columns, StringComparer.OrdinalIgnoreCase);
            if (!statement.Groups["right"].Success)
            {
                SqlProjection.Qualify(statement, columns, local);
            }

            parameters.Discover(statement, local);
            source = parameters.Optimize(source, filter, local, statement);
        }

        var tests = new List<(Slot Slot, int Index)>();
        var projections = new List<(Slot Slot, int Index)>();
        foreach (var slot in _slots)
        {
            if (slot.Correlation is null || slot.InJoin || !statement.ValueSpan.Contains(slot.Name, StringComparison.Ordinal))
            {
                continue;
            }

            slot.Correlation.Bind(statement, columns, assignments, parameters);
            var index = bindings.Bindings.Count;
            bindings.Bindings.Add(slot.Name, SqlDeclaredReader<SqlApplied<T>>.Bind(row => row[index], slot.Declaration));
            var phase = filter.Contains(slot.Name, StringComparison.Ordinal) ? tests : projections;
            phase.Add((slot, index));
        }

        return Scan(token);

        async IAsyncEnumerable<SqlApplied<T>> Scan([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await foreach (var row in source.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var assign in assignments)
                {
                    assign(row);
                }

                var applied = new SqlApplied<T>(row, bindings.Bindings.Count);
                foreach (var (slot, index) in tests)
                {
                    applied[index] = await slot.ReadAsync(cancellationToken).ConfigureAwait(false);
                }

                if (bindings.Filter is { } predicate && predicate(applied) != true)
                {
                    continue;
                }

                foreach (var (slot, index) in projections)
                {
                    applied[index] = await slot.ReadAsync(cancellationToken).ConfigureAwait(false);
                }

                yield return applied;
            }
        }
    }

    /// <summary>Replaces nested operands and binds their result cells to a write expression.</summary>
    /// <typeparam name="T">Target row.</typeparam>
    /// <param name="text">Assignment list or predicate.</param>
    /// <param name="command">Outer mutation.</param>
    /// <param name="scope">Definitions visible to the nested queries.</param>
    /// <param name="bindings">Readable columns.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rewritten expression and asynchronous row preparation.</returns>
    internal (string Text, Func<T, ValueTask> Prepare) BindWrite<T>(
        string text,
        Match command,
        SqlScope scope,
        Dictionary<string, Func<T, object?>> bindings,
        CancellationToken token)
    {
        var first = _slots.Count;
        var assignments = new List<Action<T>>();
        while (Find(text, -1, true) is { } expression)
        {
            var start = expression.Groups["open"].Index + 1;
            var close = SqlNesting.Close(text, start);
            var body = text[start..close];
            var correlation = new SqlCorrelation(token);
            var result = scope.Input(body, correlation);
            text = Add(text, expression, close, result, correlation);
            var slot = _slots[^1];
            slot.Correlation?.Bind(command, bindings, assignments);
            bindings.Add(slot.Name, SqlDeclaredReader<T>.Bind(_ => slot.Value, slot.Declaration));
        }

        var end = _slots.Count;
        var ready = false;
        return (text, PrepareAsync);

        async ValueTask PrepareAsync(T row)
        {
            foreach (var assign in assignments)
            {
                assign(row);
            }

            for (var index = first; index < end; index++)
            {
                var slot = _slots[index];
                if (!ready || slot.Correlation is not null)
                {
                    slot.Value = await slot.ReadAsync(token).ConfigureAwait(false);
                }
            }

            ready = true;
        }
    }

    /// <summary>Restores original labels for expressions without an explicit alias.</summary>
    /// <param name="outer">Bound parent query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Public result schema and stream.</returns>
    /// <exception cref="FormatException">Duplicate output name.</exception>
    internal SqlResult Wrap(SqlResult outer, CancellationToken token)
    {
        if (_slots.Count == 0)
        {
            return outer;
        }

        var rows = Execute(outer.Rows, token);
        if (!Array.Exists(outer.Names, static name => name.Contains('$')))
        {
            return outer with { Rows = rows };
        }

        var names = (string[])outer.Names.Clone();
        for (var index = 0; index < names.Length; index++)
        {
            foreach (var pair in _labels)
            {
                names[index] = names[index].Replace(pair.Key, pair.Value, StringComparison.Ordinal);
            }
        }

        if (new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Duplicate subquery projection.");
        }

        return outer with { Names = names, Rows = SqlSet.Remap(rows, names, outer.Names, token) };
    }

    /// <summary>Determines whether comparisons need the full membership index.</summary>
    /// <param name="mode">Quantifier.</param>
    /// <param name="op">Comparison.</param>
    /// <returns>Whether all distinct keys are required.</returns>
    private static bool NeedsIndex(string mode, string op) =>
        mode == "IN" || (mode == "ALL" ? op is "<>" or "!=" : op == "=");

    /// <summary>Resolves operands before scanning the parent.</summary>
    /// <param name="rows">Parent query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Projected results.</returns>
    private async IAsyncEnumerable<Row> Execute(IAsyncEnumerable<Row> rows, [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var slot in _slots)
        {
            if (slot.Correlation is null)
            {
                slot.Value = await slot.ReadAsync(token).ConfigureAwait(false);
            }
        }

        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Per-enumeration storage for dependent join expressions.</summary>
    private sealed class JoinInputs
    {
        /// <summary>Gets the candidate parameter setters.</summary>
        internal List<Action<Pair>> Assignments { get; } = [];

        /// <summary>Gets the operands used by this join alone.</summary>
        internal List<Slot> Slots { get; } = [];

        /// <summary>Computes all operands before the join predicate reads them.</summary>
        /// <param name="pair">Current candidate.</param>
        /// <param name="token">Enumeration cancellation.</param>
        /// <returns>Completion of the dependent reads.</returns>
        internal async ValueTask PrepareAsync(Pair pair, CancellationToken token)
        {
            foreach (var assign in Assignments)
            {
                assign(pair);
            }

            foreach (var slot in Slots)
            {
                slot.Value = await slot.ReadAsync(token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>One asynchronous input and its result.</summary>
    /// <param name="name">Hidden operand.</param>
    /// <param name="mode">Comparison kind.</param>
    /// <param name="input">Bound inner query.</param>
    /// <param name="indexed">Whether membership needs all distinct keys.</param>
    /// <param name="correlation">Row-dependent parameters.</param>
    private sealed class Slot(string name, string mode, SqlResult input, bool indexed, SqlCorrelation? correlation)
    {
        /// <summary>Gets the parameters supplied for each row.</summary>
        internal SqlCorrelation? Correlation => correlation;

        /// <summary>Gets or sets a value indicating whether this operand belongs to a join predicate.</summary>
        internal bool InJoin { get; set; }

        /// <summary>Gets the hidden operand.</summary>
        internal string Name => name;

        /// <summary>Gets the collection declaration for an array subquery when its element type is known.</summary>
        internal string? Declaration => mode == ArrayMode && SqlTableSource.OutputTypes(1, input.Origin)[0] is { } type ? $"{type}[]" : null;

        /// <summary>Gets or sets the result.</summary>
        internal object? Value { get; set; }

        /// <summary>Reads only the rows needed by the comparison.</summary>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Scalar, truth value or collection.</returns>
        internal async ValueTask<object?> ReadAsync(CancellationToken token)
        {
            if (mode == Exists)
            {
                return SqlComparison.Box(await input.Rows.AnyAsync(token).ConfigureAwait(false));
            }

            if (mode == ArrayMode)
            {
                var column = input.Names[0];
                var values = await SqlStatementLimits.Active.CollectAsync(input.Rows.Select(row => row[column]), token).ConfigureAwait(false);
                return values.AsReadOnly();
            }

            var key = input.Names[0];
            if (mode.Length == 0)
            {
                var row = await input.Rows.SingleOrDefaultAsync(token).ConfigureAwait(false);
                return row?[key];
            }

            var set = new SqlMembership(indexed, input.Origin?.Collations?[0] is { IsLocale: true } policy ? policy : null);
            await using var cursor = input.Rows.GetAsyncEnumerator(token);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                set.Add(cursor.Current[key]);
            }

            return set;
        }
    }
}
