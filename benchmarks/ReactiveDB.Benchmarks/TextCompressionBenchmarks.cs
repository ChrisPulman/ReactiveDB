// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares GZip and Zstandard decoding during identical telemetry CSV stream queries.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Compressed telemetry CSV queries")]
public class TextCompressionBenchmarks
{
    /// <summary>Number of telemetry records.</summary>
    private const int RowCount = 8192;

    /// <summary>Decompressed input byte ceiling.</summary>
    private const int ByteLimit = 1_048_576;

    /// <summary>Shared aggregation query.</summary>
    private const string Query = "SELECT SUM(reading) AS total FROM read_csv_auto('input')";

    /// <summary>GZip representation of the telemetry payload.</summary>
    private byte[] _gzip = [];

    /// <summary>Zstandard representation of the same telemetry payload.</summary>
    private byte[] _zstandard = [];

    /// <summary>Creates both compressed inputs and checks independently calculated decoded totals.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A compressed query returns an incorrect total.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var text = new StringBuilder("sensor,reading\n");
        for (var index = 0; index < RowCount; index++)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"sensor-{index},{index}\n");
        }

        var bytes = Encoding.UTF8.GetBytes(text.ToString());
        await using var output = new MemoryStream();
        await using (var encoder = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
        {
            await encoder.WriteAsync(bytes);
        }

        _gzip = output.ToArray();
        using var compressor = new ZstdSharp.Compressor();
        _zstandard = compressor.Wrap(bytes).ToArray();
        const int divisor = 2;
        const long expected = (long)RowCount * (RowCount - 1) / divisor;
        if (await GZip() != expected || await Zstandard() != expected)
        {
            throw new InvalidOperationException("Unexpected compressed CSV telemetry total.");
        }
    }

    /// <summary>Decodes GZip CSV and materializes its aggregate.</summary>
    /// <returns>Telemetry reading total.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> GZip()
    {
        await using var stream = new MemoryStream(_gzip, writable: false);
        var row = await stream.QueryCsvAutoAsync(QueryCompression.GZip, ByteLimit, Query, CancellationToken.None).SingleAsync();
        return Convert.ToInt64(row["total"], CultureInfo.InvariantCulture);
    }

    /// <summary>Decodes Zstandard CSV and materializes the identical aggregate.</summary>
    /// <returns>Telemetry reading total.</returns>
    [Benchmark]
    public async Task<long> Zstandard()
    {
        await using var stream = new MemoryStream(_zstandard, writable: false);
        var row = await stream.QueryCsvAutoAsync(QueryCompression.Zstandard, ByteLimit, Query, CancellationToken.None).SingleAsync();
        return Convert.ToInt64(row["total"], CultureInfo.InvariantCulture);
    }
}
