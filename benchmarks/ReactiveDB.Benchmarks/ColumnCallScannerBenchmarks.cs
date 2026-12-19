// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares bounded scanning with the former regular expression on identical SQL.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Repetitions = {Repetitions}")]
public class ColumnCallScannerBenchmarks
{
    /// <summary>Former matcher retained only as a measurement baseline.</summary>
    private readonly Regex _original = new(
        @"'(?:[^']|'')*'|(?:\bUNPACK|\bCOLUMNS)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>SQL input generated before measurement.</summary>
    private string _text = string.Empty;

    /// <summary>Gets or sets the number of repeated SQL fragments.</summary>
    [Params(1, 10_000)]
    public int Repetitions { get; set; }

    /// <summary>Builds identical input and verifies both matchers produce identical checksums.</summary>
    /// <exception cref="InvalidOperationException">The scanners produce different token checksums.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _text = string.Concat(Enumerable.Repeat("coalesce(UNPACK(COLUMNS(*))) + COLUMNS(lambda c: c LIKE 's%') + 'it''s COLUMNS(' + xCOLUMNS( + ", Repetitions));
        if (OriginalRegex() != SpanScanner())
        {
            throw new InvalidOperationException("Column call scanners disagree.");
        }
    }

    /// <summary>Consumes positions and lengths from the former regular expression.</summary>
    /// <returns>Checksum of all operation tokens.</returns>
    [Benchmark(Baseline = true)]
    public long OriginalRegex()
    {
        long result = 0;
        foreach (var token in _original.EnumerateMatches(_text))
        {
            if (_text[token.Index] != '\'')
            {
                result += token.Index + token.Length;
            }
        }

        return result;
    }

    /// <summary>Consumes the same token positions and lengths from the span scanner.</summary>
    /// <returns>Checksum of all operation tokens.</returns>
    [Benchmark]
    public long SpanScanner()
    {
        long result = 0;
        var cursor = 0;
        while (SqlColumnCalls.TryNext(_text, ref cursor, out _))
        {
            result += cursor;
        }

        return result;
    }

    /// <summary>Materializes a real query result using the replacement matcher.</summary>
    /// <returns>Expanded projection row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> LambdaProjection() => new Database().Current.QuerySql(
        "SELECT COLUMNS(lambda c: c LIKE 's%') FROM (VALUES (1, 2, 3)) t(sales, id, stock)",
        CancellationToken.None).SingleAsync();
}
