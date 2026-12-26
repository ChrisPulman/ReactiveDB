// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises application aggregate delegates in the packaged Native AOT consumer.</summary>
internal static class ApplicationAggregateChecks
{
    /// <summary>Checks aggregate results, null input and callback failures through SQL.</summary>
    /// <returns>Completion of consumer verification.</returns>
    /// <exception cref="InvalidOperationException">An aggregate result or disposal is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        var states = new List<SumState>();
        var function = NullableSum(states);
        var database = new Database([], [], [new ApplicationAggregateExtension("aggregate_smoke", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD aggregate_smoke", CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE aggregate_input (value INTEGER)", CancellationToken.None).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO aggregate_input VALUES (2), (3), (NULL), (-1)", CancellationToken.None).ConfigureAwait(false);

        var row = await database.Current.QuerySql(
            "SELECT app_nullable_sum(value) AS total FROM aggregate_input WHERE value IS NULL OR value >= 0",
            CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expected = 5;
        if (row["total"] is not expected)
        {
            throw new InvalidOperationException("Application aggregate sum smoke failed.");
        }

        row = await database.Current.QuerySql(
            "SELECT app_nullable_sum(value) AS total FROM aggregate_input WHERE value IS NULL",
            CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["total"] is not null)
        {
            throw new InvalidOperationException("Application aggregate null smoke failed.");
        }

        try
        {
            _ = await database.Current.QuerySql(
                "SELECT app_nullable_sum(value) AS total FROM aggregate_input WHERE value < 0",
                CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            if (!states.Exists(static state => state.Failed) || states.Exists(static state => state.DisposeCount != 1))
            {
                throw new InvalidOperationException("Application aggregate states were not disposed exactly once.");
            }

            return;
        }

        throw new InvalidOperationException("Application aggregate callback failure was not propagated.");
    }

    /// <summary>Registers a nullable sum with observable state ownership.</summary>
    /// <param name="states">State inventory.</param>
    /// <returns>Aggregate registration.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationAggregateFunction NullableSum(List<SumState> states) =>
        ApplicationAggregateFunction.Create(
            "app_nullable_sum",
            ([typeof(int)], typeof(int)),
            () =>
            {
                var state = new SumState();
                states.Add(state);
                return state;
            },
            static (state, values, _) =>
            {
                var value = (int)values[0]!;
                if (value < 0)
                {
                    state.Failed = true;
                    throw new InvalidOperationException("Negative values are not accepted.");
                }

                state.Total += value;
                state.HasValue = true;
            },
            static (left, right, _) =>
            {
                left.Total += right.Total;
                left.HasValue |= right.HasValue;
            },
            static (state, _) => state.HasValue ? state.Total : null,
            (ScalarNullHandling.Strict, ScalarVolatility.Immutable));

    /// <summary>Mutable state owned by one aggregate partition.</summary>
    private sealed class SumState : IDisposable
    {
        /// <summary>Gets or sets the sum of non-null inputs.</summary>
        internal int Total { get; set; }

        /// <summary>Gets or sets a value indicating whether a non-null input was seen.</summary>
        internal bool HasValue { get; set; }

        /// <summary>Gets or sets a value indicating whether accumulation failed.</summary>
        internal bool Failed { get; set; }

        /// <summary>Gets the number of disposal calls.</summary>
        internal int DisposeCount { get; private set; }

        /// <inheritdoc/>
        public void Dispose() => DisposeCount++;
    }
}
