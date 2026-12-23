// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ranked extrema retention with the previous sorted-list algorithm on increasing maxima.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Ranked extrema, retained={Count}")]
public class RankedExtremaBenchmarks
{
    /// <summary>Number of strictly improving candidates.</summary>
    private const int InputCount = 4096;

    /// <summary>Preboxed candidate values shared by both algorithms.</summary>
    private object[] _values = [];

    /// <summary>Gets or sets the retained rank count.</summary>
    [Params(8, 512)]
    public int Count { get; set; }

    /// <summary>Gets or sets a value indicating whether to permute the candidate order.</summary>
    [Params(false, true)]
    public bool Shuffled { get; set; }

    /// <summary>Boxes increasing or permuted inputs outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int stride = 1597;
        _values = new object[InputCount];
        for (var index = 0; index < _values.Length; index++)
        {
            _values[index] = Shuffled ? index * stride % InputCount : index;
        }
    }

    /// <summary>Runs the previous sorted-list retention algorithm including stable binary insertion.</summary>
    /// <returns>Detached selected arguments in descending order.</returns>
    [Benchmark(Baseline = true)]
    public object PreviousSortedList()
    {
        var best = new List<Entry>();
        foreach (var value in _values)
        {
            var candidate = new Entry(value, value, null);
            if (best.Count == Count)
            {
                if (SqlComparison.Compare(candidate.Value, best[^1].Value) <= 0)
                {
                    continue;
                }

                best.RemoveAt(Count - 1);
            }

            if (best.Count == 0 || SqlComparison.Compare(candidate.Value, best[0].Value) > 0)
            {
                best.Insert(0, candidate);
                continue;
            }

            var lower = 1;
            var upper = best.Count;
            const int halves = 2;
            while (lower < upper)
            {
                var middle = lower + ((upper - lower) / halves);
                if (SqlComparison.Compare(candidate.Value, best[middle].Value) <= 0)
                {
                    lower = middle + 1;
                }
                else
                {
                    upper = middle;
                }
            }

            best.Insert(lower, candidate);
        }

        return best.ConvertAll(static entry => entry.Argument).AsReadOnly();
    }

    /// <summary>Runs the production ranked extrema state on identical boxed candidates.</summary>
    /// <returns>Detached selected arguments in descending order.</returns>
    [Benchmark]
    public object? RankedState()
    {
        var state = new SqlArgExtremaState<int>("ARG_MAX", Count, false, null);
        for (var index = 0; index < _values.Length; index++)
        {
            state.Add(_values[index], _values[index], index);
        }

        return state.Result();
    }

    /// <summary>Previous algorithm's retained entry layout.</summary>
    /// <param name="Argument">Returned argument.</param>
    /// <param name="Value">Comparison key.</param>
    /// <param name="Keys">Optional local ordering keys.</param>
    private readonly record struct Entry(object? Argument, object? Value, object?[]? Keys);
}
