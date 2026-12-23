// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares streaming CSV parsing with doubled quotes and a distinct escape character.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("CSV quote escaping")]
public class CsvEscapeBenchmarks
{
    /// <summary>Number of long records in each fixture.</summary>
    private const int RowCount = 32;

    /// <summary>Length of each plain segment surrounding embedded quotes.</summary>
    private const int SegmentLength = 4096;

    /// <summary>Options using a distinct backslash escape.</summary>
    private static readonly CsvOptions EscapedOptions = new(',', '"', string.Empty, '\\');

    /// <summary>Input using doubled quote escaping.</summary>
    private string _doubled = null!;

    /// <summary>Equivalent input using distinct escapes.</summary>
    private string _escaped = null!;

    /// <summary>Reads a fixture directly through the streaming parser.</summary>
    /// <param name="input">Encoded CSV text.</param>
    /// <param name="options">Quote and escape dialect.</param>
    /// <returns>Materialized decoded records.</returns>
    public static async Task<string?[][]> ParseAsync(string input, CsvOptions options)
    {
        using var reader = new StringReader(input);
        return await Csv.ReadAsync(reader, options, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Builds both encodings and verifies identical decoded long fields.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Decoded fields differ from the source data.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var segment = new string('x', SegmentLength);
        var expected = $"{segment}\"sensor\"\n{segment}";
        var doubled = new StringBuilder();
        var escaped = new StringBuilder();
        for (var index = 0; index < RowCount; index++)
        {
            _ = doubled.Append('"').Append(expected.Replace("\"", "\"\"", StringComparison.Ordinal)).Append("\",tail\n");
            _ = escaped.Append('"').Append(expected.Replace("\"", "\\\"", StringComparison.Ordinal)).Append("\",tail\n");
        }

        _doubled = doubled.ToString();
        _escaped = escaped.ToString();
        foreach (var rows in new[] { await DoubledQuotes(), await DistinctEscape() })
        {
            if (rows.Length != RowCount)
            {
                throw new InvalidOperationException("Unexpected CSV escape fixture row count.");
            }

            foreach (var row in rows)
            {
                const int columns = 2;
                if (row.Length != columns || row[0] != expected || row[1] != "tail")
                {
                    throw new InvalidOperationException("Unexpected CSV escape decoded field.");
                }
            }
        }
    }

    /// <summary>Parses long fields containing doubled quotes and embedded newlines.</summary>
    /// <returns>Materialized decoded rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<string?[][]> DoubledQuotes() => ParseAsync(_doubled, CsvOptions.Default);

    /// <summary>Parses the identical decoded data using backslash quote escapes.</summary>
    /// <returns>Materialized decoded rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<string?[][]> DistinctEscape() => ParseAsync(_escaped, EscapedOptions);
}
