// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures schema discovery over identical IoT records without generating fixtures during measurement.</summary>
[System.Diagnostics.DebuggerDisplay("Stream inference: 4096 IoT rows")]
[MemoryDiagnoser]
public class StreamInferenceBenchmarks
{
    /// <summary>Number of telemetry records.</summary>
    private const int RowCount = 4096;

    /// <summary>Bounded JSON sample count.</summary>
    private const int SampleRows = 128;

    /// <summary>Maximum individual JSON record size.</summary>
    private const int ObjectLimit = 1024;

    /// <summary>Prepared CSV fixture.</summary>
    private string _csv = string.Empty;

    /// <summary>Prepared UTF-8 JSON fixture.</summary>
    private byte[] _json = [];

    /// <summary>Builds matching CSV and JSON telemetry fixtures outside measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var csv = new StringBuilder("id,name\n");
        var json = new StringBuilder("[");
        for (var index = 0; index < RowCount; index++)
        {
            var id = index.ToString(CultureInfo.InvariantCulture);
            _ = csv.Append(id).Append(",sensor").Append(id).Append('\n');
            if (index != 0)
            {
                _ = json.Append(',');
            }

            _ = json.Append("{\"id\":").Append(id).Append(",\"name\":\"sensor").Append(id).Append("\"}");
        }

        _ = json.Append(']');
        _csv = csv.ToString();
        _json = Encoding.UTF8.GetBytes(json.ToString());
    }

    /// <summary>Measures automatic CSV header and type inference.</summary>
    /// <returns>Number of consumed rows.</returns>
    [Benchmark]
    public async Task<int> CsvInferred()
    {
        using var reader = new StringReader(_csv);
        return await CountAsync(reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input')", CancellationToken.None));
    }

    /// <summary>Measures CSV discovery bypass with declared SQL options.</summary>
    /// <returns>Number of consumed rows.</returns>
    [Benchmark]
    public async Task<int> CsvExplicit()
    {
        using var reader = new StringReader(_csv);
        return await CountAsync(reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input',header=true,sep=',',columns={'id':'BIGINT','name':'VARCHAR'})", CancellationToken.None));
    }

    /// <summary>Measures bounded discovery from a seekable JSON source.</summary>
    /// <returns>Number of consumed rows.</returns>
    [Benchmark]
    public async Task<int> JsonBounded()
    {
        await using var stream = new MemoryStream(_json, writable: false);
        return await CountAsync(stream.QueryJsonAutoAsync(SampleRows, ObjectLimit, "SELECT * FROM read_json_auto('input')", CancellationToken.None));
    }

    /// <summary>Measures complete discovery and replay from a seekable JSON source.</summary>
    /// <returns>Number of consumed rows.</returns>
    [Benchmark]
    public async Task<int> JsonFullSample()
    {
        const int fullSample = -1;
        await using var stream = new MemoryStream(_json, writable: false);
        return await CountAsync(stream.QueryJsonAutoAsync(fullSample, ObjectLimit, "SELECT * FROM read_json_auto('input')", CancellationToken.None));
    }

    /// <summary>Consumes query output without allocating an otherwise unused result array.</summary>
    /// <param name="rows">Query rows.</param>
    /// <returns>Consumed row count.</returns>
    private static async Task<int> CountAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        var count = 0;
        await foreach (var row in rows.ConfigureAwait(false))
        {
            _ = row;
            count++;
        }

        return count;
    }
}
