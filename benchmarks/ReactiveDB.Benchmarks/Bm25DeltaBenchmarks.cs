// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares rebuilding an index with replacing one document incrementally.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Documents = {Documents}")]
public class Bm25DeltaBenchmarks
{
    /// <summary>Alternating document pattern period.</summary>
    private const int PatternPeriod = 2;

    /// <summary>BM25 saturation parameter.</summary>
    private const double Saturation = 1.2;

    /// <summary>BM25 length normalization parameter.</summary>
    private const double Normalization = 0.75;

    /// <summary>Allowed floating-point score difference in setup validation.</summary>
    private const double ScoreTolerance = 1e-12;

    /// <summary>Searches covering common, removed, added and positional terms.</summary>
    private static readonly string[] Expressions = ["sensor", "obsolete", "overheat", "\"cooling alert\""];

    /// <summary>Tokenizer shared by both construction paths.</summary>
    private readonly FullTextTokenizer _tokenizer = new(FullTextTokenizer.CurrentVersion, true, true, []);

    /// <summary>Unchanged source index used for every incremental invocation.</summary>
    private FullTextExpressionIndex _original = null!;

    /// <summary>Complete replacement corpus prepared outside the timed methods.</summary>
    private KeyValuePair<object, string>[] _updated = [];

    /// <summary>Existing key removed before replacement.</summary>
    private object[] _removed = [];

    /// <summary>Replacement document with the same key.</summary>
    private KeyValuePair<object, string>[] _added = [];

    /// <summary>Gets or sets the corpus size.</summary>
    [Params(128, 4096)]
    public int Documents { get; set; }

    /// <summary>Prepares both paths and verifies equivalent ranked search results.</summary>
    /// <exception cref="InvalidOperationException">The rebuilt and updated indexes differ.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var source = new KeyValuePair<object, string>[Documents];
        var replacement = Documents / PatternPeriod;
        for (var index = 0; index < source.Length; index++)
        {
            var text = index % PatternPeriod == 0
                ? "sensor temperature stable pressure reading"
                : "controller warning cooling maintenance reading";
            source[index] = new(index, index == replacement ? "obsolete sensor temperature calibration" : text);
        }

        _updated = (KeyValuePair<object, string>[])source.Clone();
        _updated[replacement] = new(source[replacement].Key, "sensor cooling alert overheat warning");
        _removed = [source[replacement].Key];
        _added = [_updated[replacement]];
        _original = new(source, _tokenizer, CancellationToken.None);

        Validate();
    }

    /// <summary>Builds a complete index over the replacement corpus.</summary>
    /// <returns>The rebuilt index.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object Rebuild() => new FullTextExpressionIndex(_updated, _tokenizer, CancellationToken.None);

    /// <summary>Replaces one document in the original immutable index.</summary>
    /// <returns>The updated index.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object Update() => _original.Apply(_removed, _added, CancellationToken.None);

    /// <summary>Compares ranked search results before timing.</summary>
    /// <exception cref="InvalidOperationException">The two snapshots disagree.</exception>
    private void Validate()
    {
        var rebuilt = (FullTextExpressionIndex)Rebuild();
        var changed = (FullTextExpressionIndex)Update();
        foreach (var expression in Expressions)
        {
            var query = FullTextQueryParser.Parse(expression, CancellationToken.None);
            var expected = rebuilt.Search(query, Saturation, Normalization, CancellationToken.None);
            var actual = changed.Search(query, Saturation, Normalization, CancellationToken.None);
            if (expected.Count != actual.Count
                || (expression == "overheat" && expected.Count != 1)
                || (expression == "obsolete" && expected.Count != 0))
            {
                throw new InvalidOperationException("Rebuilt and updated indexes returned different counts.");
            }

            for (var index = 0; index < expected.Count; index++)
            {
                if (!Equals(expected[index].Key, actual[index].Key)
                    || Math.Abs(expected[index].Value - actual[index].Value) > ScoreTolerance)
                {
                    throw new InvalidOperationException("Rebuilt and updated index results differ.");
                }
            }
        }
    }
}
