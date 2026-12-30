// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves nested relations against the same captured physical inputs on every enumeration.</summary>
/// <param name="sql">Nested query text.</param>
/// <param name="bind">Binds physical inputs at query creation.</param>
/// <param name="sequences">Statement-local sequence functions.</param>
/// <param name="clock">Optional shared temporal values.</param>
/// <param name="cancellationToken">Query cancellation.</param>
/// <param name="bindings">Immutable activated extension services.</param>
/// <param name="projection">Outer projection mode and optional direct physical table binder.</param>
internal sealed class SqlScope(
    string sql,
    Func<Match, SqlResult> bind,
    SqlSequenceBindings? sequences,
    SqlClock? clock,
    CancellationToken cancellationToken,
    SqlStatementBindings? bindings = null,
    (bool Positional, Func<Match, SqlSubqueries, SqlResult?>? ProjectTable) projection = default) : IAsyncEnumerable<Row>
{
    /// <summary>Optional column aliases in a local heading.</summary>
    private const string Labels = "names";

    /// <summary>Bound physical leaves, populated before exposing the executable stream.</summary>
    private Dictionary<string, SqlResult> _inputs = [];

    /// <summary>Volatile producers owned by this execution.</summary>
    private List<SqlRecursiveReplay>? _replays;

    /// <summary>Names shared across the inputs of one mutation.</summary>
    private Dictionary<string, SqlResult>? _locals;

    /// <summary>First bound execution, claimed by exactly one consumer.</summary>
    private IAsyncEnumerable<Row>? _first;

    /// <summary>Gets a value indicating whether this statement references a sequence function.</summary>
    internal bool HasSequences => sequences is not null;

    /// <summary>Gets the activated services captured for this mutation.</summary>
    internal SqlStatementBindings? Bindings => bindings;

    /// <summary>Normalizes a standalone query before binding it to a stream.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="binder">Physical table binder.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Reusable result stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlResult Execute(string sql, Func<Match, SqlResult> binder, CancellationToken token) =>
        ExecuteNormalized(SqlComments.Normalize(sql), binder, null, null, null, token);

    /// <summary>Chooses the direct path or builds a scoped query after comment and literal processing.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="binder">Physical table binder.</param>
    /// <param name="sequences">Optional sequence bindings.</param>
    /// <param name="started">Transaction start when available.</param>
    /// <param name="bindings">Captured extension services.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="projection">Outer projection mode and optional direct physical table binder.</param>
    /// <returns>Reusable result stream.</returns>
    internal static SqlResult ExecuteNormalized(
        string sql,
        Func<Match, SqlResult> binder,
        SqlSequenceBindings? sequences,
        SqlTransactionContext? started,
        SqlStatementBindings? bindings,
        CancellationToken token,
        (bool Positional, Func<Match, SqlSubqueries, SqlResult?>? ProjectTable) projection = default)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var time = SqlClock.Bind(sql, started);
        sql = SqlQueryTable.Rewrite(sql);
        sql = SqlLateralSources.Expand(SqlUnnestSyntax.Tables(SqlRegexRows.Rewrite(SqlRepeatRow.Rewrite(sql))));
        bindings = bindings?.For(sql);
        if (!projection.Positional && bindings is null && time is null && sequences is null && !SqlNesting.Nested.IsMatch(sql))
        {
            return SqlCompound.Execute(sql, binder, token);
        }

        var scope = new SqlScope(sql, binder, sequences, time, token, bindings, projection);
        var first = scope.CreateStream();
        scope._first = first.Rows;
        return first.Rows is SqlDeferred ? new SqlDeferred(scope.DiscoverAsync, token).Result : first with { Rows = scope };
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IAsyncEnumerator<Row> IAsyncEnumerable<Row>.GetAsyncEnumerator(CancellationToken cancellationToken) =>
        (Interlocked.Exchange(ref _first, null) ?? Rebind().Rows).GetAsyncEnumerator(cancellationToken);

    /// <summary>Releases volatile producers on success, failure or an early stop.</summary>
    /// <returns>Completion of all active producers.</returns>
    internal async ValueTask CloseAsync()
    {
        if (_replays is null)
        {
            return;
        }

        foreach (var replay in _replays)
        {
            await replay.CloseAsync().ConfigureAwait(false);
        }

        _replays = null;
    }

    /// <summary>Captures definitions before looking up the destination table.</summary>
    /// <returns>Statement following the last definition.</returns>
    internal string OpenWrite()
    {
        var locals = new Dictionary<string, SqlResult>(StringComparer.OrdinalIgnoreCase);
        _locals = locals;
        var definitions = sql.TrimStart()["WITH".Length..];
        return Definitions(definitions, locals, 0, positional: EndsInInsert(definitions));
    }

    /// <summary>Reuses a named source when a write needs all its columns unchanged.</summary>
    /// <param name="name">Relation name without the alias.</param>
    /// <returns>Local input or null for a catalog name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SqlResult? Local(string name) => _locals!.TryGetValue(name, out var result) ? result : null;

    /// <summary>Builds a source with a private copy of the names and shared materialization buffers.</summary>
    /// <param name="text">Input query.</param>
    /// <param name="parameters">Optional enclosing row parameters.</param>
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Bound query.</returns>
    internal SqlResult Input(string text, SqlCorrelation? parameters = null, bool positional = false)
    {
        var tables = _locals is null
            ? new Dictionary<string, SqlResult>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, SqlResult>(_locals, StringComparer.OrdinalIgnoreCase);
        return Build(text, tables, 0, parameters, positional);
    }

    /// <summary>Checks whether an insertion supplies names for the definition's output.</summary>
    /// <param name="positional">Whether the statement inserts rows.</param>
    /// <param name="labels">Explicit column list.</param>
    /// <returns>Whether repeated projection labels can be replaced by ordinal.</returns>
    private static bool UsesPositions(bool positional, string labels) => positional && labels.Length != 0;

    /// <summary>Checks the terminal statement before binding CTEs with positional headings.</summary>
    /// <param name="text">Definitions following WITH.</param>
    /// <returns>Whether this WITH supplies an insertion.</returns>
    private static bool EndsInInsert(string text)
    {
        text = text[SqlNesting.Recursive.Match(text).Length..];
        while (true)
        {
            var header = SqlNesting.Header.Match(text);
            if (!header.Success)
            {
                return false;
            }

            var close = SqlNesting.Close(text, header.Length);
            text = text[(close + 1)..].TrimStart();
            if (!text.StartsWith(','))
            {
                return text.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase);
            }

            text = text[1..];
        }
    }

    /// <summary>Checks a generated name against both visible sources and statement text.</summary>
    /// <param name="name">Candidate alias.</param>
    /// <param name="tables">Visible names.</param>
    /// <param name="text">Query block.</param>
    /// <returns>Whether the name is in use.</returns>
    private static bool Conflicts(string name, Dictionary<string, SqlResult> tables, string text) =>
        text.Contains(name, StringComparison.OrdinalIgnoreCase) || tables.ContainsKey(name);

    /// <summary>Shares a FROM frame and creates a fresh frame for a dependent operand.</summary>
    /// <param name="expression">Scalar or predicate operand marker.</param>
    /// <param name="join">Whether a preceding input can supply lateral values.</param>
    /// <param name="parent">Parent frame inherited by a derived FROM source.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Optional correlation state.</returns>
    private static SqlCorrelation? Capture(Match? expression, bool join, SqlCorrelation? parent, CancellationToken token)
    {
        if (expression is null)
        {
            return join ? new SqlCorrelation(token, true) : parent;
        }

        return new(token, true);
    }

    /// <summary>Binds an independent reader against the captured physical inputs.</summary>
    /// <returns>Fresh execution.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SqlResult Rebind() => new SqlScope(sql, bind, sequences, clock, cancellationToken, bindings, projection) { _inputs = _inputs }.CreateStream();

    /// <summary>Creates independent materialization buffers for one consumer.</summary>
    /// <returns>Bound query stream.</returns>
    private SqlResult CreateStream()
    {
        var tables = new Dictionary<string, SqlResult>(StringComparer.OrdinalIgnoreCase);
        var result = Build(sql, tables, 0, positional: projection.Positional);
        if (_replays is null)
        {
            return result;
        }

        return result.Rows is SqlDeferred pending ? pending.Then(Own) : Own(result);

        SqlResult Own(SqlResult input) => input with { Rows = Run(input.Rows, cancellationToken) };

        async IAsyncEnumerable<Row> Run(IAsyncEnumerable<Row> rows, [EnumeratorCancellation] CancellationToken token)
        {
            try
            {
                await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
                {
                    yield return row;
                }
            }
            finally
            {
                await CloseAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Claims the initial discovery or creates an independent subscription.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>Complete relation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<SqlResult> DiscoverAsync(CancellationToken token) =>
        ((SqlDeferred)(Interlocked.Exchange(ref _first, null) ?? new SqlScope(sql, bind, sequences, clock, cancellationToken, bindings).CreateStream().Rows)).ResolveAsync(token);

    /// <summary>Materializes only when first used, sharing one result among references within this execution.</summary>
    /// <param name="input">Bound definition.</param>
    /// <param name="parameters">Enclosing row revision for correlated replay.</param>
    /// <returns>Replayable relation.</returns>
    private SqlResult Materialize(SqlResult input, SqlCorrelation? parameters = null)
    {
        if (input.Rows is SqlDeferred pending)
        {
            SqlResult? resolved = null;
            return new SqlDeferred(async token => resolved ??= Materialize(await pending.ResolveAsync(token).ConfigureAwait(false), parameters), cancellationToken).Result;
        }

        List<Row>? cache = null;
        long revision = -1;
        return input with { Rows = Replay(cancellationToken) };

        async IAsyncEnumerable<Row> Replay([EnumeratorCancellation] CancellationToken token)
        {
            var current = parameters?.Revision ?? 0;
            if (revision != current)
            {
                cache = null;
                revision = current;
            }

            cache ??= await SqlStatementLimits.Active.CollectAsync(input.Rows, token).ConfigureAwait(false);
            foreach (var row in cache)
            {
                token.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }

    /// <summary>Builds a lexical scope, resolving each definition before exposing its name.</summary>
    /// <param name="sql">SQL text for this scope.</param>
    /// <param name="tables">Inherited names.</param>
    /// <param name="depth">Nested source depth.</param>
    /// <param name="parameters">Optional bindings from the enclosing query.</param>
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Resolved query.</returns>
    /// <exception cref="FormatException">Nesting limit exceeded.</exception>
    private SqlResult Build(string sql, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters = null, bool positional = false)
    {
        const int maximumDepth = 64;
        if (depth >= maximumDepth)
        {
            throw new FormatException("Too many nested query scopes.");
        }

        var text = sql.Trim();
        if (text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            text = Definitions(text["WITH".Length..], tables, depth, parameters, positional);
        }

        if (text.StartsWith("SUMMARIZE", StringComparison.OrdinalIgnoreCase))
        {
            var input = Build(SqlSummary.Source(text), tables, depth + 1, parameters);
            return SqlSummary.Bind(input, cancellationToken);
        }

        var pivot = SqlPivotSyntax.Parse(text);
        var reshape = SqlUnpivotSyntax.Parse(text);
        return pivot is null && reshape is null
            ? BindBody(text, tables, depth, parameters, positional)
            : Reshape(text, tables, depth, parameters, pivot, reshape, positional);
    }

    /// <summary>Resolves the source before binding a reshape and its outer projection.</summary>
    /// <param name="text">Statement.</param>
    /// <param name="tables">Available relations.</param>
    /// <param name="depth">Scope depth.</param>
    /// <param name="parameters">Enclosing bindings.</param>
    /// <param name="pivot">Pivot specification.</param>
    /// <param name="reshape">Unpivot specification.</param>
    /// <param name="positional">Whether the final projection is consumed by position.</param>
    /// <returns>Reshaped relation.</returns>
    private SqlResult Reshape(string text, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, SqlPivotSyntax? pivot, SqlUnpivotSyntax? reshape, bool positional)
    {
        var relation = pivot?.Source ?? reshape!.Source;
        var source = ReshapeSource(relation, new(tables, StringComparer.OrdinalIgnoreCase), depth + 1, parameters);
        return source.Rows is SqlDeferred pending ? pending.Then(Transform) : Transform(source);

        SqlResult Transform(SqlResult input)
        {
            var result = pivot is null ? new SqlUnpivot(reshape!, input).Bind(cancellationToken) : new SqlPivot(pivot, input).Bind(cancellationToken);
            var projection = pivot?.Projection ?? reshape!.Projection;
            var tail = pivot?.Tail ?? reshape!.Tail;
            if (projection.Length == 0 && tail.Length == 0)
            {
                return result;
            }

            var suffix = tables.Count;
            var name = $"__unpivot_{suffix}";
            while (Conflicts(name, tables, text))
            {
                suffix++;
                name = $"__unpivot_{suffix}";
            }

            tables.Add(name, result);
            var select = projection.Length == 0 ? "SELECT *" : projection;
            return Build($"{select} FROM {name} {tail}", tables, depth + 1, parameters, positional);
        }
    }

    /// <summary>Avoids projecting every field twice when the source is already a complete derived query.</summary>
    /// <param name="relation">Input specification.</param>
    /// <param name="tables">Source scope.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="parameters">Enclosing bindings.</param>
    /// <returns>Bound source.</returns>
    private SqlResult ReshapeSource(string relation, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters)
    {
        if (relation.StartsWith('('))
        {
            var close = SqlNesting.Close(relation, 1);
            var suffix = relation[(close + 1)..];
            if (SqlNesting.SimpleAlias.IsMatch(suffix))
            {
                return Build(relation[1..close], tables, depth, parameters);
            }
        }

        return Build($"SELECT * FROM {relation}", tables, depth, parameters);
    }

    /// <summary>Binds nested inputs and operand queries in lexical order.</summary>
    /// <param name="text">Statement body.</param>
    /// <param name="tables">Visible sources.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="parameters">Optional bindings from the enclosing query.</param>
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Executable selection.</returns>
    private SqlResult BindBody(string text, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, bool positional)
    {
        text = SqlLateralSources.Expand(SqlUnnestSyntax.Tables(text));
        var queries = SqlSubqueries.Create(parameters, sequences, clock, bindings, positional);
        while (true)
        {
            var (open, start, join, expression) = SqlNesting.NextInput(text);
            if (open < 0)
            {
                break;
            }

            var close = SqlNesting.Close(text, open + 1);
            var body = text[(open + 1)..close];
            var correlation = Capture(expression, join, parameters, cancellationToken);
            var result = Nested(expression is null ? SqlExplainScope.Input : SqlExplainScope.Subquery, body, new(tables, StringComparer.OrdinalIgnoreCase), depth + 1, correlation);
            if (expression is not null)
            {
                queries ??= new();
                text = queries.Add(text, expression, close, result, correlation!);
                continue;
            }

            text = AddSource(text, tables, (start, close), result, join ? correlation : null, ref queries);
        }

        return BindOuter(text, tables, queries);
    }

    /// <summary>Builds a nested query as its own plan operator.</summary>
    /// <param name="role">Relationship to the enclosing operator.</param>
    /// <param name="text">Query text.</param>
    /// <param name="tables">Visible relations.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="parameters">Optional bindings from the enclosing query.</param>
    /// <param name="positional">Whether an insertion consumes the projection by position.</param>
    /// <returns>Bound query.</returns>
    private SqlResult Nested(string role, string text, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters = null, bool positional = false)
    {
        using var plan = SqlExplain.Enter(role);
        return Build(text, tables, depth, parameters, positional);
    }

    /// <summary>Completes dynamic schemas before binding projections and joins.</summary>
    /// <param name="text">Remaining SQL.</param>
    /// <param name="tables">Local relations.</param>
    /// <param name="queries">Nested expressions.</param>
    /// <returns>Bound query.</returns>
    private SqlResult BindOuter(string text, Dictionary<string, SqlResult> tables, SqlSubqueries? queries)
    {
        foreach (var pair in tables)
        {
            if (pair.Value.Rows is SqlDeferred pending && SqlNesting.Reads(text, pair.Key))
            {
                return pending.Then(result =>
                {
                    tables[pair.Key] = result;
                    return BindOuter(text, tables, queries);
                });
            }
        }

        var outer = SqlCompound.Execute(text, statement => Select(statement, tables, queries), cancellationToken, queries);
        return queries is null ? outer : queries.Wrap(outer, cancellationToken);
    }

    /// <summary>Registers a derived source and normalizes the join introducer.</summary>
    /// <param name="text">Query text.</param>
    /// <param name="tables">Local relations.</param>
    /// <param name="bounds">Source introducer and closing parenthesis.</param>
    /// <param name="result">Derived relation.</param>
    /// <param name="correlation">Possible references to preceding inputs.</param>
    /// <param name="queries">Dependent input bindings.</param>
    /// <returns>SQL containing the internal source name.</returns>
    private string AddSource(string text, Dictionary<string, SqlResult> tables, (int Start, int Close) bounds, SqlResult result, SqlCorrelation? correlation, ref SqlSubqueries? queries)
    {
        var (start, close) = bounds;
        var index = tables.Count;
        var name = $"__derived_{index}";
        while (Conflicts(name, tables, text))
        {
            index++;
            name = $"__derived_{index}";
        }

        var suffix = text[(close + 1)..];
        var position = suffix.AsSpan().TrimStart().StartsWith("WITH", StringComparison.OrdinalIgnoreCase) ? SqlLateralSources.Ordinality.Match(suffix) : Match.Empty;
        var remaining = SqlNesting.SkipAlias(suffix[position.Length..], out var columns, out var alias);
        SqlExplain.Define(name);
        tables.Add(name, position.Success ? SqlSourceOrdinality.Append(result, cancellationToken, columns) : Rename(result, columns));
        if (correlation?.Required == true)
        {
            queries ??= new();
            queries.AddLateral(name, correlation);
        }

        var keyword = text[start] switch
        {
            ',' => " CROSS JOIN",
            'J' or 'j' => "JOIN",
            _ => "FROM",
        };
        return SqlNesting.NormalizeQualifier($"{text[..start]}{keyword} {name}{remaining}", alias);
    }

    /// <summary>Processes comma-separated WITH definitions in dependency order.</summary>
    /// <param name="text">Text following WITH.</param>
    /// <param name="tables">Visible relations.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="parameters">Enclosing row parameters.</param>
    /// <param name="positional">Whether explicit headings consume projections by position for an insertion.</param>
    /// <returns>Body of the main query.</returns>
    /// <exception cref="FormatException">Malformed or duplicate definition.</exception>
    private string Definitions(string text, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters = null, bool positional = false)
    {
        var modifier = SqlNesting.Recursive.Match(text);
        text = text[modifier.Length..];
        List<SqlCte>? deferred = null;
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var header = SqlNesting.Header.Match(text);
            var name = header.Groups["name"].Value;
            if (!header.Success || !declared.Add(name))
            {
                throw new FormatException("Expected a unique WITH name and an AS subquery.");
            }

            var close = SqlNesting.Close(text, header.Length);
            var definition = text[header.Length..close];
            text = text[(close + 1)..].TrimStart();
            if (modifier.Success && (deferred is not null || text.StartsWith(',')))
            {
                (deferred ??= []).Add(new(header.Groups, definition));
            }
            else
            {
                tables[name] = Definition(header.Groups, definition, modifier.Success, new(tables, StringComparer.OrdinalIgnoreCase), depth + 1, parameters, positional);
            }

            if (!text.StartsWith(','))
            {
                if (deferred is not null)
                {
                    BindGroups(deferred, tables, depth + 1, parameters, positional);
                }

                return text;
            }

            text = text[1..];
        }
    }

    /// <summary>Binds recursive groups after all their external dependencies.</summary>
    /// <param name="definitions">Local declarations.</param>
    /// <param name="tables">Visible bindings.</param>
    /// <param name="depth">Definition depth.</param>
    /// <param name="parameters">Enclosing row parameters.</param>
    /// <param name="positional">Whether explicit headings consume projections by position for an insertion.</param>
    private void BindGroups(List<SqlCte> definitions, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, bool positional)
    {
        foreach (var group in SqlCte.Groups(definitions))
        {
            if (group.Count == 1)
            {
                var item = group[0];
                tables[item.Name] = Definition(item.Header, item.Body, true, new(tables, StringComparer.OrdinalIgnoreCase), depth, parameters, positional);
                continue;
            }

            using var plan = SqlExplain.Enter(SqlExplainScope.Definition);
            var recursion = Mutual(group, new(tables, StringComparer.OrdinalIgnoreCase), depth, parameters, positional);
            var replay = group.Exists(item => SqlCteSafety.RequiresMaterialization(item.Body, bindings))
                ? Share(recursion.Share)
                : null;
            for (var i = 0; i < group.Count; i++)
            {
                var input = recursion.Read(i);
                if (replay is not null)
                {
                    tables[group[i].Name] = replay.Register(input, recursion.Bounded, cancellationToken);
                    continue;
                }

                var stream = StreamDefinition(group[i].Header["mode"], group[i].Body, true, group[i].Header["keys"].Success);
                tables[group[i].Name] = stream ? input : MaterializeRecursive(input, recursion.Bounded, parameters);
            }
        }
    }

    /// <summary>Creates seeds outside the group and binds simultaneous recursive steps.</summary>
    /// <param name="group">Members of the cycle.</param>
    /// <param name="tables">External inputs.</param>
    /// <param name="depth">Definition depth.</param>
    /// <param name="parameters">Enclosing row parameters.</param>
    /// <param name="positional">Whether an insertion consumes explicitly headed members by position.</param>
    /// <returns>Validated recursive component.</returns>
    /// <exception cref="FormatException">Invalid recursive shape.</exception>
    private SqlMutualRecursion Mutual(List<SqlCte> group, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, bool positional)
    {
        var history = group.Exists(static item => item.Body.Contains("recurring.", StringComparison.OrdinalIgnoreCase));
        var plans = new SqlMutualRecursion.Plan[group.Count];
        var steps = new (string Text, bool Positional)[group.Count];
        for (var i = 0; i < group.Count; i++)
        {
            var item = group[i];
            var before = item.Body.Length;
            foreach (var member in group)
            {
                before = Math.Min(before, SqlNesting.FirstRead(item.Body, member.Name));
            }

            var (anchor, step, retain) = SqlCte.Split(item.Body, before);
            var labels = item.Header[Labels].Value;
            var byPosition = UsesPositions(positional, labels);
            var seed = SqlConstants.Seed(anchor, labels) ?? Rename(Nested(SqlExplainScope.Input, anchor, new(tables, StringComparer.OrdinalIgnoreCase), depth, parameters, byPosition), labels);
            steps[i] = (step, byPosition);
            var keys = item.Header["keys"];
            var initial = new SqlSetPlan(seed, seed, seed.Names, false, cancellationToken);
            plans[i] = new(seed with { Origin = initial.Origin }, retain, history, keys.Success ? keys.Value : null, seed);
        }

        var bounded = Array.TrueForAll(plans, static plan => SqlRecursiveKey.Packs(plan.Seed, plan.Key));
        SqlExplain.Field("recursion_execution", bounded ? "packed-batch-spill" : "row");
        return new(plans, BindSteps, bounded, cancellationToken);

        SqlResult[] BindSteps(SqlMutualRecursion.Member[] inputs)
        {
            var scope = new Dictionary<string, SqlResult>(tables, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < inputs.Length; i++)
            {
                var name = group[i].Name;
                var seed = plans[i].Seed;
                var member = inputs[i];
                var rows = member.Spill is { } spill ? new SqlRecursiveRows(spill, true) : new SqlRecursiveRows(member.Working, true);
                scope[name] = seed with { Rows = rows };
                if (history && member.Recurring is { } recurring)
                {
                    scope[$"recurring.{name}"] = seed with { Rows = recurring };
                }
            }

            return Array.ConvertAll(steps, step => Nested(SqlExplainScope.Step, step.Text, new(scope, StringComparer.OrdinalIgnoreCase), depth, parameters, step.Positional));
        }
    }

    /// <summary>Binds one local input and selects its replay policy.</summary>
    /// <param name="header">Name, optional labels and modifiers.</param>
    /// <param name="text">Definition body.</param>
    /// <param name="enabled">Whether recursion is allowed.</param>
    /// <param name="tables">Inherited definitions.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="parameters">Enclosing row parameters.</param>
    /// <param name="positional">Whether an explicit heading consumes this projection by position for an insertion.</param>
    /// <returns>Stream visible to subsequent definitions.</returns>
    /// <exception cref="FormatException">Keyed input without a recursive step.</exception>
    private SqlResult Definition(GroupCollection header, string text, bool enabled, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, bool positional)
    {
        using var plan = SqlExplain.Enter(SqlExplainScope.Definition);
        var name = header["name"].Value;
        var recursive = enabled && SqlNesting.Reads(text, name);
        var keyed = header["keys"].Success;
        if (keyed && !recursive)
        {
            throw new FormatException("USING KEY requires a recursive definition.");
        }

        var labels = header[Labels].Value;
        var byPosition = UsesPositions(positional, labels);
        var input = recursive
            ? Recursive(text, header, tables, depth, parameters, byPosition)
            : Rename(Build(text, tables, depth, parameters, byPosition), labels);
        var bounded = recursive && SqlRecursiveKey.Packs(input, keyed ? header["keys"].Value : null);
        if (recursive && SqlCteSafety.RequiresMaterialization(text, bindings))
        {
            var replay = Share(_ => input.Rows);
            return replay.Register(input, bounded, cancellationToken);
        }

        return StreamDefinition(header["mode"], text, recursive, keyed) ? input : MaterializeRecursive(input, bounded, parameters);
    }

    /// <summary>Materializes a definition using the selected storage path.</summary>
    /// <param name="input">Bound definition.</param>
    /// <param name="bounded">Whether a recursive member uses packed generations.</param>
    /// <param name="parameters">Enclosing row revision for correlated replay.</param>
    /// <returns>Replayable definition.</returns>
    private SqlResult MaterializeRecursive(SqlResult input, bool bounded, SqlCorrelation? parameters = null) =>
        bounded ? Share(_ => input.Rows).RegisterSpill(input, true, cancellationToken) : Materialize(input, parameters);

    /// <summary>Registers one producer for all scans of a volatile component.</summary>
    /// <param name="source">Component stream factory.</param>
    /// <returns>Execution-local replay state.</returns>
    private SqlRecursiveReplay Share(Func<SqlRecursiveReplay, IAsyncEnumerable<Row>> source)
    {
        var replay = new SqlRecursiveReplay(source);
        (_replays ??= []).Add(replay);
        return replay;
    }

    /// <summary>Selects streaming only when the directive and evaluation safety permit it.</summary>
    /// <param name="mode">Optional materialization directive.</param>
    /// <param name="text">Definition body.</param>
    /// <param name="recursive">Whether the definition is recursive.</param>
    /// <param name="keyed">Whether recursion uses keys.</param>
    /// <returns>Whether to stream the definition.</returns>
    private bool StreamDefinition(Group mode, string text, bool recursive, bool keyed) =>
        mode.Success
            ? mode.ValueSpan.StartsWith("NOT", StringComparison.OrdinalIgnoreCase) && (recursive || !SqlCteSafety.RequiresMaterialization(text, bindings))
            : recursive && !keyed;

    /// <summary>Binds the seed outside the recursive scope and the step against each working table.</summary>
    /// <param name="text">Definition body.</param>
    /// <param name="header">Relation name, labels and keys.</param>
    /// <param name="tables">Enclosing relations.</param>
    /// <param name="depth">Scope depth.</param>
    /// <param name="parameters">Enclosing row parameters.</param>
    /// <param name="positional">Whether the heading consumes both operands by position.</param>
    /// <returns>Rows in generation order.</returns>
    /// <exception cref="FormatException">Invalid recursive operator or modifiers.</exception>
    private SqlResult Recursive(string text, GroupCollection header, Dictionary<string, SqlResult> tables, int depth, SqlCorrelation? parameters, bool positional)
    {
        var name = header["name"].Value;
        var (anchor, step, all) = SqlCte.Split(text, SqlNesting.FirstRead(text, name));
        var labels = header[Labels].Value;
        var seed = SqlConstants.Seed(anchor, labels) ?? Rename(Nested(SqlExplainScope.Input, anchor, new(tables, StringComparer.OrdinalIgnoreCase), depth, parameters, positional), labels);
        var keys = header["keys"];
        return keys.Success
            ? SqlKeyedRecursion.Bind(seed, keys.Value, all, step.Contains("recurring.", StringComparison.OrdinalIgnoreCase), BindStep, cancellationToken)
            : SqlRecursion.Bind(seed, all, working => BindStep(working, null), cancellationToken);

        SqlResult BindStep(SqlResult working, SqlResult? history)
        {
            var scope = new Dictionary<string, SqlResult>(tables, StringComparer.OrdinalIgnoreCase) { [name] = working };
            if (history is { } accumulated)
            {
                scope[$"recurring.{name}"] = accumulated;
            }

            return Nested(SqlExplainScope.Step, step, scope, depth, parameters, positional);
        }
    }

    /// <summary>Applies an optional column list from a CTE or derived table.</summary>
    /// <param name="input">Original relation.</param>
    /// <param name="columns">Comma-separated replacement names.</param>
    /// <returns>The renamed input.</returns>
    /// <exception cref="FormatException">Names are not unique or have the wrong width.</exception>
    private SqlResult Rename(SqlResult input, string columns)
    {
        if (columns.Length == 0)
        {
            return input;
        }

        if (input.Rows is SqlDeferred pending)
        {
            return pending.Then(result => Rename(result, columns));
        }

        var names = Array.ConvertAll(SqlGrammar.Split(columns), SqlIdentifier.Decode);
        if (names.Length != input.Names.Length || new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Column names must be unique and match the projection width.");
        }

        var origin = input.Origin is { RenamedDuplicates: true } metadata ? metadata with { RenamedDuplicates = false } : input.Origin;
        return input with { Names = names, Rows = SqlSet.Remap(input.Rows, names, input.Names, cancellationToken), Origin = origin };
    }

    /// <summary>Resolves a leaf projection or a join over physical and local relations.</summary>
    /// <param name="statement">Parsed statement.</param>
    /// <param name="tables">Local relations.</param>
    /// <param name="queries">Bound subquery operands.</param>
    /// <returns>Bound projection.</returns>
    private SqlResult Select(Match statement, Dictionary<string, SqlResult> tables, SqlSubqueries? queries)
    {
        var name = statement.Groups["table"].Value;
        if (statement.Groups["right"].Success)
        {
            var left = Resolve(name);
            var right = Resolve(statement.Groups["right"].Value);
            return CatalogQuery.BindJoin(statement, left, right, cancellationToken, queries);
        }

        if (tables.TryGetValue(name, out var relation))
        {
            SqlExplain.Read(name);
        }
        else
        {
            return queries is null ? Physical(statement) : SelectPhysical(statement, name, queries);
        }

        return SqlVirtualColumns.Select(relation, statement, queries, cancellationToken);

        SqlResult Resolve(string table)
        {
            if (!tables.TryGetValue(table, out var local))
            {
                return Physical(SqlGrammar.Parse($"SELECT * FROM {table}"));
            }

            SqlExplain.Read(table);
            return local;
        }
    }

    /// <summary>Projects directly on stored rows when the positional bind has no dependent inputs.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="name">Physical relation name.</param>
    /// <param name="queries">Bound query scope.</param>
    /// <returns>Projected physical input.</returns>
    private SqlResult SelectPhysical(Match statement, string name, SqlSubqueries queries)
    {
        if (queries.Positional && !queries.HasOperands && projection.ProjectTable!(statement, queries) is { } direct)
        {
            return direct;
        }

        var mark = SqlExplain.Mark();
        var relation = Physical(SqlGrammar.Parse($"SELECT * FROM {name}"));
        if (relation.Rows is SqlDeferred pending)
        {
            // The columns of such a view exist only after its source was read.
            return pending.Then(found => SqlVirtualColumns.Select(found, statement, queries, cancellationToken));
        }

        relation = SqlSpatialScan.Narrow(relation, statement, bindings, mark, cancellationToken);
        return SqlVirtualColumns.Select(relation, statement, queries, cancellationToken);
    }

    /// <summary>Captures a physical leaf once during initial binding.</summary>
    /// <param name="statement">Selection on a physical source.</param>
    /// <returns>Reusable snapshot scan.</returns>
    private SqlResult Physical(Match statement)
    {
        ref var input = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_inputs, statement.Value, out var exists);
        if (exists)
        {
            SqlExplain.Reuse();
        }
        else
        {
            input = bind(statement);
        }

        return input;
    }
}
