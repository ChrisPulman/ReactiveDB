// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares percentage paging buffers with identical source references and offsets.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Percentage paging buffers")]
public class PercentageBufferBenchmarks
{
    /// <summary>Number of input rows.</summary>
    private const int Population = 65_536;

    /// <summary>Number of rows in a quarter page.</summary>
    private const int Page = Population / 4;

    /// <summary>Source reference reused to isolate buffer costs.</summary>
    private readonly object _row = new();

    /// <summary>Gets or sets the skipped prefix length.</summary>
    [Params(0, Population - Page)]
    public int Offset { get; set; }

    /// <summary>Grows a contiguous list after skipping the prefix.</summary>
    /// <returns>Number of expected references read.</returns>
    [Benchmark(Baseline = true)]
    public int Contiguous()
    {
        var rows = new List<object>();
        for (var i = 0; i < Population; i++)
        {
            if (i >= Offset)
            {
                rows.Add(_row);
            }
        }

        var found = 0;
        for (var i = 0; i < Page; i++)
        {
            if (ReferenceEquals(rows[i], _row))
            {
                found++;
            }
        }

        return found;
    }

    /// <summary>Skips the prefix while counting, then releases unused and consumed blocks.</summary>
    /// <returns>Number of expected references read.</returns>
    [Benchmark]
    public int Segmented()
    {
        using var rows = new SqlPercentageBuffer<object>();
        for (var i = 0; i < Population; i++)
        {
            if (i >= Offset)
            {
                rows.Add(_row);
            }
        }

        rows.KeepPrefix(Page);
        var found = 0;
        for (var i = 0; i < Page; i++)
        {
            if (ReferenceEquals(rows.Take(i, i), _row))
            {
                found++;
            }
        }

        return found;
    }
}
