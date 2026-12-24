// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares IoT document tokenization with and without Porter stemming.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Full-text IoT analyzer")]
public class FullTextAnalyzerBenchmarks
{
    /// <summary>Representative telemetry and maintenance documents.</summary>
    private static readonly string[] Documents =
    [
        "Sensors running near Café gateways reported temperatures rising above 42 degrees during scheduled monitoring.",
        "Controllers restarted after connectivity failures while technicians checked cooling fans and measured vibration.",
        "Device 12 transmitted readings every 30 seconds and battery warnings cleared after charging completed.",
        "Pressure sensors detected fluctuating valves in zone 北 and maintenance teams replaced damaged fittings.",
    ];

    /// <summary>Normalizes without stemming or stopword filtering.</summary>
    private readonly FullTextTokenizer _plain = new(FullTextTokenizer.CurrentVersion, true, true, [], porter: false);

    /// <summary>Applies the same normalization with Porter stemming.</summary>
    private readonly FullTextTokenizer _porter = new(FullTextTokenizer.CurrentVersion, true, true, [], porter: true);

    /// <summary>Gets or sets the number of corpus passes per invocation.</summary>
    [Params(1, 32)]
    public int Passes { get; set; }

    /// <summary>Checks the expected stem and matching source positions before timing.</summary>
    /// <exception cref="InvalidOperationException">The analyzer output differs from the fixture contract.</exception>
    [GlobalSetup]
    public void Validate()
    {
        foreach (var document in Documents)
        {
            var plain = _plain.Tokenize(document, CancellationToken.None);
            var stemmed = _porter.Tokenize(document, CancellationToken.None);
            if (plain.Count != stemmed.Count)
            {
                throw new InvalidOperationException("Stemming changed the token count.");
            }

            for (var index = 0; index < plain.Count; index++)
            {
                if (plain[index].Offset != stemmed[index].Offset
                    || plain[index].Length != stemmed[index].Length
                    || plain[index].Position != stemmed[index].Position)
                {
                    throw new InvalidOperationException("Stemming changed the token locations.");
                }
            }
        }

        CheckStems();
    }

    /// <summary>Tokenizes the corpus without stemming.</summary>
    /// <returns>The number of tokens materialized.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WithoutStemming() => Count(_plain);

    /// <summary>Tokenizes the same corpus with Porter stemming.</summary>
    /// <returns>The number of tokens materialized.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int WithStemming() => Count(_porter);

    /// <summary>Checks known stem outputs before measurement.</summary>
    /// <exception cref="InvalidOperationException">Unexpected fixture stems.</exception>
    private void CheckStems()
    {
        var original = _plain.Tokenize(Documents[0], CancellationToken.None);
        var result = _porter.Tokenize(Documents[0], CancellationToken.None);
        if (original[0].Text != "sensors" || result[0].Text != "sensor"
            || original[1].Text != "running" || result[1].Text != "run")
        {
            throw new InvalidOperationException("Expected fixture stems were not produced.");
        }
    }

    /// <summary>Counts the tokens from repeated corpus passes.</summary>
    /// <param name="tokenizer">Analyzer configuration under measurement.</param>
    /// <returns>The number of materialized tokens.</returns>
    private int Count(FullTextTokenizer tokenizer)
    {
        var count = 0;
        for (var pass = 0; pass < Passes; pass++)
        {
            foreach (var document in Documents)
            {
                count += tokenizer.Tokenize(document, CancellationToken.None).Count;
            }
        }

        return count;
    }
}
