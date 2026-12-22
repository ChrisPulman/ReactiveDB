// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares application table scans with and without advisory filter pushdown.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Application table pushdown")]
public class ApplicationTableBenchmarks
{
    /// <summary>Total source row count.</summary>
    private const int RowCount = 4096;

    /// <summary>Lower bound of the selected final quarter.</summary>
    private const int MinimumId = 3072;

    /// <summary>Database hosting both scan configurations.</summary>
    private Database _database = null!;

    /// <summary>Registers the same telemetry reader with pushdown enabled and disabled.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        ApplicationTableColumn[] columns = [new("id", typeof(int)), new("value", typeof(double))];
        var pushed = new ApplicationTableFunction("app_pushed", [], columns, Telemetry.ReadAsync) { EnablePushdown = true, EstimatedRows = RowCount };
        var unpushed = new ApplicationTableFunction("app_unpushed", [], columns, Telemetry.ReadAsync) { EnablePushdown = false, EstimatedRows = RowCount };
        _database = new([], [new ApplicationTableExtension("bench_tables", "1.0.0", [pushed, unpushed])]);
        _ = await _database.ExecuteSqlAsync("LOAD bench_tables", CancellationToken.None);
    }

    /// <summary>Materializes a filtered projection without provider pushdown.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Unpushed() => Execute("app_unpushed");

    /// <summary>Materializes the same projection with provider pushdown.</summary>
    /// <returns>Selected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Pushed() => Execute("app_pushed");

    /// <summary>Runs the common filter and projection.</summary>
    /// <param name="function">Registered source function.</param>
    /// <returns>Materialized rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<IReadOnlyDictionary<string, object?>[]> Execute(string function) =>
        _database.Current.QuerySql($"SELECT id FROM {function}() WHERE id >= {MinimumId}", CancellationToken.None).ToArrayAsync();

    /// <summary>Provides the shared benchmark reader.</summary>
    private static class Telemetry
    {
        /// <summary>Produces schema-width batches while honoring the supported lower-bound hint.</summary>
        /// <param name="scan">Advisory scan request.</param>
        /// <param name="cancellationToken">Scan cancellation.</param>
        /// <returns>Telemetry row batches.</returns>
        internal static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(ApplicationTableScan scan, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            var first = 0;
            foreach (var filter in scan.Filters)
            {
                if (filter.Column == 0 && filter.Operator == ">=" && filter.Value is int lower)
                {
                    first = Math.Max(first, lower);
                }
            }

            var batch = new List<object?[]>(ApplicationTableFunction.MaximumBatchSize);
            for (var id = first; id < RowCount; id++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                batch.Add([id, (double)id]);
                if (batch.Count != ApplicationTableFunction.MaximumBatchSize)
                {
                    continue;
                }

                yield return batch;
                batch.Clear();
            }

            if (batch.Count != 0)
            {
                yield return batch;
            }
        }
    }
}
