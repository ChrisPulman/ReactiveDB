// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Immutable session limits captured together for binding and streaming.</summary>
internal sealed record SqlStatementLimits
{
    /// <summary>Budget inherited by asynchronous continuations of an evaluation step.</summary>
    private static readonly AsyncLocal<SqlStatementLimits?> Ambient = new();

    /// <summary>Resource account inherited by operators in one enumeration.</summary>
    private static readonly AsyncLocal<SqlQueryResources?> QueryAccount = new();

    /// <summary>Gets the limits for an unconfigured connection.</summary>
    internal static SqlStatementLimits Default { get; } = new();

    /// <summary>Gets the limits of the current statement.</summary>
    internal static SqlStatementLimits Active => Ambient.Value ?? Default;

    /// <summary>Gets the current enumeration's account when byte budgeting is enabled.</summary>
    internal static SqlQueryResources? Resources => QueryAccount.Value;

    /// <summary>Gets the retained query byte limit.</summary>
    internal long QueryMemoryBytes { get; init; } = long.MaxValue;

    /// <summary>Gets the budget shared with other statements, or null.</summary>
    internal MemoryBudget? SharedBudget { get; init; }

    /// <summary>Gets the temporary disk limit for an enumeration.</summary>
    internal long QuerySpillBytes { get; init; } = 1L << 30;

    /// <summary>Gets the optional absolute spill directory.</summary>
    internal string? QuerySpillDirectory { get; init; }

    /// <summary>Gets a value indicating whether temporary query files must be encrypted.</summary>
    internal bool ProtectSpill { get; init; }

    /// <summary>Gets the optional precision override.</summary>
    internal SqlBigNumberLimit? BigNumber { get; init; }

    /// <summary>Gets the session time zone, or null for UTC.</summary>
    internal SqlSessionZone? TimeZone { get; init; }

    /// <summary>Gets whether floating-point division uses IEEE infinity and NaN results.</summary>
    internal bool IeeeFloatingPointOps { get; init; } = true;

    /// <summary>Gets whether division of integral operands truncates to an integer.</summary>
    internal bool IntegerDivision { get; init; }

    /// <summary>Gets whether integer division and remainder use the v1 arithmetic rules.</summary>
    internal bool StrictArithmetic { get; init; }

    /// <summary>Gets the maximum retained rows per supported buffering operator.</summary>
    internal int BufferRows { get; init; } = int.MaxValue;

    /// <summary>Gets the number of workers that an eligible global reduction may use.</summary>
    internal int AggregateWorkers { get; init; } = 1;

    /// <summary>Gets the last permitted recursive generation.</summary>
    internal int Iterations { get; init; } = 1_000_000;

    /// <summary>Gets the maximum number of candidates.</summary>
    internal int Rows { get; init; } = 10_000_000;

    /// <summary>Gets the cumulative logical byte limit.</summary>
    internal int Bytes { get; init; } = 268_435_456;

    /// <summary>Gets the extension types known to the handle, or null when it has none.</summary>
    internal SqlExtensionTypes? Types { get; init; }

    /// <summary>Evaluates stored schema text in UTC with default arithmetic, so reopening a file gives the same result.</summary>
    /// <returns>Scope that keeps the other limits.</returns>
    internal static Scope EnterSchema()
    {
        var limits = Ambient.Value;
        return limits is null or { TimeZone: null, IeeeFloatingPointOps: true, IntegerDivision: false, StrictArithmetic: false }
            ? new(limits)
            : new(limits with
            {
                TimeZone = null,
                IeeeFloatingPointOps = Default.IeeeFloatingPointOps,
                IntegerDivision = Default.IntegerDivision,
                StrictArithmetic = Default.StrictArithmetic,
            });
    }

    /// <summary>Accepts unregistered extension types while checking syntax. Execution still requires their codecs.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Scope that is unchanged when the text cannot name an extension type.</returns>
    internal static Scope EnterParse(string sql) =>
        SqlExtensionTypes.Occurs(sql) ? new SqlExtensionTypes(SqlExtensionTypes.None).Enter() : new(Ambient.Value);

    /// <summary>Captures the zone offset for one statement.</summary>
    /// <returns>Limits for the statement.</returns>
    internal SqlStatementLimits Begin()
    {
        if (TimeZone is not { } zone)
        {
            return this;
        }

        var offset = zone.Offset(TimeProvider.System.GetUtcNow()) / SqlExtendedTemporal.NanosPerSecond;
        return this with { TimeZone = zone with { OffsetSeconds = (int)offset } };
    }

    /// <summary>Creates an account for an execution that needs one of its own.</summary>
    /// <returns>Owned resources for a finite budget at the outermost execution boundary.</returns>
    internal SqlQueryResources? CreateAccount() =>
        QueryMemoryBytes == long.MaxValue || QueryAccount.Value is not null
            ? null
            : new(QueryMemoryBytes, QuerySpillBytes, QuerySpillDirectory, ProtectSpill);

    /// <summary>Creates an account for an execution, with a lease when the statement shares a budget.</summary>
    /// <param name="token">Stops waiting for the lease.</param>
    /// <returns>Owned resources, or null like <see cref="CreateAccount"/>.</returns>
    internal async ValueTask<SqlQueryResources?> CreateAccountAsync(CancellationToken token) =>
        SharedBudget is null || QueryAccount.Value is not null ? CreateAccount() : await LeaseAccountAsync(token).ConfigureAwait(false);

    /// <summary>Creates an account with a lease. A caller that already holds one shares it instead of waiting.</summary>
    /// <param name="token">Stops waiting for the lease.</param>
    /// <returns>Owned resources that return the lease on disposal.</returns>
    internal async ValueTask<SqlQueryResources> LeaseAccountAsync(CancellationToken token)
    {
        var lease = MemoryFlow.Join() ?? await SharedBudget!.LeaseAsync(QueryMemoryBytes, token).ConfigureAwait(false);
        return new(Math.Min(QueryMemoryBytes, lease.Bytes), QuerySpillBytes, QuerySpillDirectory, ProtectSpill, lease);
    }

    /// <summary>Buffers one input, stopping before the first row beyond the configured limit.</summary>
    /// <typeparam name="T">Retained element type.</typeparam>
    /// <param name="source">Input stream.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completed buffer in encounter order.</returns>
    internal async ValueTask<List<T>> CollectAsync<T>(IAsyncEnumerable<T> source, CancellationToken token)
    {
        var rows = new List<T>();
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            await departure.Visit(token);
            CheckBuffer(rows.Count + 1L);
            rows.Add(cursor.Current);
        }

        return rows;
    }

    /// <summary>Inserts a distinct key without charging duplicate probes at capacity.</summary>
    /// <typeparam name="T">Physical key type.</typeparam>
    /// <param name="keys">Retained keys.</param>
    /// <param name="key">Candidate key.</param>
    /// <returns>Whether a new key was inserted.</returns>
    internal bool Retain<T>(HashSet<T> keys, T key)
    {
        if (keys.Count < BufferRows)
        {
            return keys.Add(key);
        }

        if (!keys.Contains(key))
        {
            CheckBuffer(keys.Count + 1L);
        }

        return false;
    }

    /// <summary>Checks a dictionary only when a new key would exceed its capacity.</summary>
    /// <typeparam name="TKey">Physical key type.</typeparam>
    /// <typeparam name="TValue">Stored value type.</typeparam>
    /// <param name="entries">Retained keys.</param>
    /// <param name="key">Candidate key.</param>
    internal void CheckKey<TKey, TValue>(Dictionary<TKey, TValue> entries, TKey key)
        where TKey : notnull
    {
        if (entries.Count >= BufferRows && !entries.ContainsKey(key))
        {
            CheckBuffer(entries.Count + 1L);
        }
    }

    /// <summary>Checks capacity before retaining a row or batch.</summary>
    /// <param name="retained">Number of row positions required after retention.</param>
    /// <exception cref="InvalidOperationException">The operator has filled its configured buffer.</exception>
    internal void CheckBuffer(long retained)
    {
        if (retained > BufferRows)
        {
            throw new InvalidOperationException("Query operator exceeded buffer_max_rows.");
        }
    }

    /// <summary>Temporarily installs a captured limit and restores the previous flow on exit.</summary>
    internal readonly record struct Scope : IDisposable
    {
        /// <summary>Previous evaluation context.</summary>
        private readonly SqlStatementLimits? _previous;

        /// <summary>Captured limit for deferred execution.</summary>
        private readonly SqlStatementLimits? _limit;

        /// <summary>Initializes a new instance of the <see cref="Scope"/> struct.</summary>
        /// <param name="limit">Budget for the current operation.</param>
        internal Scope(SqlStatementLimits? limit)
        {
            _previous = Ambient.Value;
            _limit = limit;
            if (!ReferenceEquals(_previous, limit))
            {
                Ambient.Value = limit;
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!ReferenceEquals(_previous, _limit))
            {
                Ambient.Value = _previous;
            }
        }

        /// <summary>Preserves the captured limit through deferred enumeration.</summary>
        /// <param name="rows">Bound query rows.</param>
        /// <param name="token">Statement cancellation, which also stops waiting for shared memory.</param>
        /// <returns>Original stream for default connections, otherwise scoped rows.</returns>
        internal IAsyncEnumerable<Row> Capture(IAsyncEnumerable<Row> rows, CancellationToken token) => _limit is null ? rows : new Stream(rows, _limit, token);
    }

    /// <summary>Restores the caller's account when leaving an enumeration step.</summary>
    internal readonly record struct AccountScope : IDisposable
    {
        /// <summary>Caller resources.</summary>
        private readonly SqlQueryResources? _previous;

        /// <summary>Whether this step installed its own account.</summary>
        private readonly bool _changed;

        /// <summary>Initializes a new instance of the <see cref="AccountScope"/> struct.</summary>
        /// <param name="account">Owned account, if any.</param>
        internal AccountScope(SqlQueryResources? account)
        {
            _changed = account is not null;
            if (!_changed)
            {
                return;
            }

            _previous = QueryAccount.Value;
            QueryAccount.Value = account;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_changed)
            {
                QueryAccount.Value = _previous;
            }
        }
    }

    /// <summary>Re-enters the statement context for each enumeration operation.</summary>
    /// <param name="rows">Bound rows.</param>
    /// <param name="limit">Captured limits.</param>
    /// <param name="token">Statement cancellation.</param>
    private sealed class Stream(IAsyncEnumerable<Row> rows, SqlStatementLimits limit, CancellationToken token) : IAsyncEnumerable<Row>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            if (limit.SharedBudget is not null && QueryAccount.Value is null)
            {
                return new SqlLeasedCursor(rows, limit, token, cancellationToken);
            }

            using var scope = new Scope(limit);
            var account = limit.CreateAccount();
            if (account is null)
            {
                return new Cursor(rows.GetAsyncEnumerator(cancellationToken), limit, null);
            }

            using var registration = new AccountScope(account);
            try
            {
                return new Cursor(rows.GetAsyncEnumerator(cancellationToken), limit, account);
            }
            catch
            {
                account.Dispose();
                throw;
            }
        }
    }

    /// <summary>Isolates the query budget from the consumer of the rows.</summary>
    /// <param name="inner">Bound enumerator.</param>
    /// <param name="limit">Captured limits.</param>
    /// <param name="account">Account owned by this cursor.</param>
    private sealed class Cursor(IAsyncEnumerator<Row> inner, SqlStatementLimits limit, SqlQueryResources? account) : IAsyncEnumerator<Row>
    {
        /// <inheritdoc/>
        public Row Current => inner.Current;

        /// <inheritdoc/>
        public async ValueTask<bool> MoveNextAsync()
        {
            using var scope = new Scope(limit);
            using var registration = new AccountScope(account);
            return await inner.MoveNextAsync().ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            using var scope = new Scope(limit);
            using var registration = new AccountScope(account);
            try
            {
                await inner.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                account?.Dispose();
            }
        }
    }
}
