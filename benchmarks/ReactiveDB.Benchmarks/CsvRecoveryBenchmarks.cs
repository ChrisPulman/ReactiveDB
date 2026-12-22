// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures declared-schema telemetry ingestion with CSV row recovery.</summary>
[MemoryDiagnoser]
public class CsvRecoveryBenchmarks
{
    /// <summary>Number of telemetry records.</summary>
    private const int RowCount = 512;

    /// <summary>Spacing between rejected records.</summary>
    private const int RejectionInterval = 16;

    /// <summary>Range of generated sensor values.</summary>
    private const int ValueRange = 100;

    /// <summary>Expected number of rejected records.</summary>
    private const int RejectedCount = RowCount / RejectionInterval;

    /// <summary>Strict declared-schema query.</summary>
    private const string StrictSql = "SELECT * FROM read_csv_auto('input', header=true, columns={'id':'INTEGER','sensor':'VARCHAR','value':'INTEGER'})";

    /// <summary>Declared-schema query with recovery enabled.</summary>
    private const string RecoverySql = "SELECT * FROM read_csv_auto('input', header=true, columns={'id':'INTEGER','sensor':'VARCHAR','value':'INTEGER'}, ignore_errors=true)";

    /// <summary>Telemetry with valid record widths.</summary>
    private static readonly string ValidInput = CreateInput(false);

    /// <summary>Telemetry including excess-width records.</summary>
    private static readonly string RejectedInput = CreateInput(true);

    /// <summary>Checks complete enumeration and rejection counts before measurement.</summary>
    /// <returns>A task completing after validation.</returns>
    /// <exception cref="InvalidOperationException">The accepted count differs from the fixture.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        if (await Strict() != RowCount || await IgnoreErrors() != RowCount || await ObserveRejectedWidths() != RowCount - RejectedCount)
        {
            throw new InvalidOperationException("CSV recovery benchmark returned an unexpected row count.");
        }
    }

    /// <summary>Reads valid telemetry using strict width validation.</summary>
    /// <returns>The accepted record count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Strict() => ReadAsync(ValidInput, StrictSql, false);

    /// <summary>Reads valid telemetry with row recovery enabled.</summary>
    /// <returns>The accepted record count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> IgnoreErrors() => ReadAsync(ValidInput, RecoverySql, false);

    /// <summary>Reads telemetry with every sixteenth row rejected for excess width.</summary>
    /// <returns>The accepted record count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ObserveRejectedWidths() => ReadAsync(RejectedInput, RecoverySql, true);

    /// <summary>Enumerates a query and checks observed rejections.</summary>
    /// <param name="input">The CSV fixture.</param>
    /// <param name="sql">The query.</param>
    /// <param name="observe">Whether to observe rejections.</param>
    /// <returns>The accepted record count.</returns>
    /// <exception cref="InvalidOperationException">The rejection count differs from the fixture.</exception>
    private static async Task<int> ReadAsync(string input, string sql, bool observe)
    {
        using var reader = new StringReader(input);
        var rejected = 0;
        var rows = observe
            ? reader.QueryCsvWithRejectsAsync(sql, _ => rejected++, CancellationToken.None)
            : reader.QueryCsvAutoAsync(sql, CancellationToken.None);
        var count = 0;
        await foreach (var row in rows)
        {
            count++;
        }

        if (observe && rejected != RejectedCount)
        {
            throw new InvalidOperationException("CSV recovery benchmark returned an unexpected rejection count.");
        }

        return count;
    }

    /// <summary>Creates deterministic telemetry records.</summary>
    /// <param name="rejectWidths">Whether to include excess fields.</param>
    /// <returns>The CSV fixture.</returns>
    private static string CreateInput(bool rejectWidths)
    {
        var input = new StringBuilder("id,sensor,value\n");
        for (var i = 0; i < RowCount; i++)
        {
            _ = input.Append(i).Append(",temperature,").Append(i % ValueRange);
            if (rejectWidths && i % RejectionInterval == 0)
            {
                _ = input.Append(",extra");
            }

            _ = input.Append('\n');
        }

        return input.ToString();
    }
}
