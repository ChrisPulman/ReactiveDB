// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Runs a join in memory while its build input fits, then continues from temporary storage.</summary>
internal static class SqlPackedJoin
{
    /// <summary>Gets a value indicating whether this statement bounds its general joins.</summary>
    internal static bool Enabled => SqlVectorization.Enabled && SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue;

    /// <summary>Lists the build columns that a condition or projection can read.</summary>
    /// <param name="right">Build relation.</param>
    /// <returns>Visible columns followed by virtual fields.</returns>
    internal static string[] Columns(SqlResult right) =>
        right.Origin?.Hidden is { } hidden ? [.. right.Names, .. hidden.Keys] : right.Names;

    /// <summary>Consumes the build input before reading the probe input.</summary>
    /// <param name="right">Build rows.</param>
    /// <param name="names">Build columns.</param>
    /// <param name="resident">Row operator for a build input that fits.</param>
    /// <param name="spill">Creates the storage for a larger build input.</param>
    /// <param name="token">Statement and reader cancellation.</param>
    /// <returns>Matching and preserved rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<SqlJoinPair> Execute(
        IAsyncEnumerable<Row> right,
        string[] names,
        Func<IAsyncEnumerable<Row>, IAsyncEnumerable<SqlJoinPair>> resident,
        Func<SqlQueryResources, ISqlJoinStore> spill,
        CancellationToken token) =>
        new Pairs((right, names), resident, spill, token);

    /// <summary>Describes one bounded join that can be enumerated repeatedly.</summary>
    /// <param name="build">Build rows and columns.</param>
    /// <param name="resident">Row operator for a build input that fits.</param>
    /// <param name="spill">Creates the storage for a larger build input.</param>
    /// <param name="statement">Statement cancellation.</param>
    private sealed class Pairs(
        (IAsyncEnumerable<Row> Rows, string[] Names) build,
        Func<IAsyncEnumerable<Row>, IAsyncEnumerable<SqlJoinPair>> resident,
        Func<SqlQueryResources, ISqlJoinStore> spill,
        CancellationToken statement) : IAsyncEnumerable<SqlJoinPair>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<SqlJoinPair> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new Cursor(build, resident, spill, (statement, cancellationToken));
    }

    /// <summary>Builds on the first read, then forwards to the selected operator without another iterator per pair.</summary>
    /// <param name="build">Build rows and columns.</param>
    /// <param name="resident">Row operator for a build input that fits.</param>
    /// <param name="spill">Creates the storage for a larger build input.</param>
    /// <param name="tokens">Statement and reader cancellation.</param>
    private sealed class Cursor(
        (IAsyncEnumerable<Row> Rows, string[] Names) build,
        Func<IAsyncEnumerable<Row>, IAsyncEnumerable<SqlJoinPair>> resident,
        Func<SqlQueryResources, ISqlJoinStore> spill,
        (CancellationToken Statement, CancellationToken Reader) tokens) : IAsyncEnumerator<SqlJoinPair>
    {
        /// <summary>Observes both cancellation sources.</summary>
        private readonly CancellationTokenSource _cancellation = CancellationTokenSource.CreateLinkedTokenSource(tokens.Statement, tokens.Reader);

        /// <summary>Resident build rows.</summary>
        private Prefix? _prefix;

        /// <summary>Storage for a larger build input.</summary>
        private ISqlJoinStore? _store;

        /// <summary>Selected operator after the build.</summary>
        private IAsyncEnumerator<SqlJoinPair>? _pairs;

        /// <inheritdoc/>
        public SqlJoinPair Current => _pairs!.Current;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask<bool> MoveNextAsync() => _pairs is { } pairs ? pairs.MoveNextAsync() : StartAsync();

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (_pairs is not null)
                {
                    await _pairs.DisposeAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _store?.Dispose();
                _prefix?.Dispose();
                _cancellation.Dispose();
            }
        }

        /// <summary>Consumes the build input and reads the first pair.</summary>
        /// <returns>Whether a pair is available.</returns>
        private async ValueTask<bool> StartAsync()
        {
            var token = _cancellation.Token;
            token.ThrowIfCancellationRequested();
            var resources = SqlStatementLimits.Resources!;
            var prefix = new Prefix(resources, build.Names);
            _prefix = prefix;
            var store = spill(resources);
            _store = store;
            var spilled = await prefix.FillAsync(build.Rows, store, token).ConfigureAwait(false);
            var rows = spilled ? store.ProbeAsync(token) : resident(prefix.Rows.ToAsyncEnumerable());
            var pairs = rows.GetAsyncEnumerator(token);
            _pairs = pairs;
            return await pairs.MoveNextAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Build rows retained before the first spill.</summary>
    /// <param name="resources">Statement account.</param>
    /// <param name="names">Build columns.</param>
    private sealed class Prefix(SqlQueryResources resources, string[] names) : IDisposable
    {
        /// <summary>Fraction of statement memory available to resident build rows.</summary>
        private const int RetentionDivisor = 8;

        /// <summary>Allowance for managed objects around logical cell bytes.</summary>
        private const int ObjectFactor = 2;

        /// <summary>Fixed charge for a row, its index entry and spare capacity.</summary>
        private const int RowOverhead = 128;

        /// <summary>Memory charged to the retained rows.</summary>
        private long _reserved;

        /// <summary>Gets the retained rows in encounter order.</summary>
        internal List<Row> Rows { get; } = [];

        /// <inheritdoc/>
        public void Dispose()
        {
            resources.Release(_reserved);
            _reserved = 0;
        }

        /// <summary>Retains rows until the allowance is used, then moves the complete input to storage.</summary>
        /// <param name="source">Build input.</param>
        /// <param name="store">Storage for a larger input.</param>
        /// <param name="token">Statement cancellation.</param>
        /// <returns>Whether the storage holds the build input.</returns>
        internal async ValueTask<bool> FillAsync(IAsyncEnumerable<Row> source, ISqlJoinStore store, CancellationToken token)
        {
            await using var cursor = source.GetAsyncEnumerator(token);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = cursor.Current;
                var charge = RowOverhead + (ObjectFactor * SqlRecursiveSize.Measure(names, row, long.MaxValue, token));
                if (charge > (resources.MemoryBudgetBytes / RetentionDivisor) - _reserved || !resources.TryReserve(charge))
                {
                    await store.BuildAsync(DrainAsync(cursor), token).ConfigureAwait(false);
                    return true;
                }

                _reserved += charge;
                Rows.Add(row);
            }

            return false;
        }

        /// <summary>Forwards the retained rows and then the rest of the input.</summary>
        /// <param name="cursor">Input positioned on the first row that did not fit.</param>
        /// <returns>All build rows in encounter order.</returns>
        private async IAsyncEnumerable<Row> DrainAsync(IAsyncEnumerator<Row> cursor)
        {
            foreach (var row in Rows)
            {
                yield return row;
            }

            Rows.Clear();
            Rows.TrimExcess();
            Dispose();
            do
            {
                yield return cursor.Current;
            }
            while (await cursor.MoveNextAsync().ConfigureAwait(false));
        }
    }
}
