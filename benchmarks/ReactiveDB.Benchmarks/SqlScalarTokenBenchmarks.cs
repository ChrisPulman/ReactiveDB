// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures complete token walks over representative scalar expressions.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Scalar tokenization")]
public class SqlScalarTokenBenchmarks
{
    /// <summary>Mixture of bitwise, qualified, numeric and literal tokens.</summary>
    private const string Expression = "CAST(1 AS HUGEINT) << 126, -4 >> 1, sensor_id + readings.amount * 2.0e-3, coalesce(label, 'unknown')";

    /// <summary>Reads all tokens through the original bounded grammar.</summary>
    /// <returns>Consumed characters excluding whitespace.</returns>
    [Benchmark(Baseline = true)]
    public int Grammar()
    {
        var text = Expression.AsSpan();
        var count = 0;
        while (!text.IsEmpty)
        {
            var matches = SqlGrammar.ScalarToken.EnumerateMatches(text);
            _ = matches.MoveNext();
            var token = text[..matches.Current.Length].ToString();
            count += token.Length;
            text = text[token.Length..].TrimStart();
        }

        return count;
    }

    /// <summary>Reads identical input using the shared scalar scanner.</summary>
    /// <returns>Consumed characters excluding whitespace.</returns>
    [Benchmark]
    public int Scanner()
    {
        var text = Expression.AsSpan();
        var count = 0;
        while (!text.IsEmpty)
        {
            var token = SqlScalarToken.Read(text);
            count += token.Length;
            text = text[token.Length..].TrimStart();
        }

        return count;
    }
}
