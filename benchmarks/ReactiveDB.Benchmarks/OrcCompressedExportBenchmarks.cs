// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures complete compressed ORC exports of repetitive IoT telemetry across every writer codec.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC export {Compression}, stripe rows={StripeRows}")]
public class OrcCompressedExportBenchmarks
{
    /// <summary>Telemetry records per measured export.</summary>
    private const int RowCount = 8192;

    /// <summary>Compression block size shared by all codecs.</summary>
    private const int BlockSize = 65_536;

    /// <summary>Fixed telemetry schema.</summary>
    private static readonly OrcColumn[] Columns =
    [
        new("id", OrcColumnKind.Long),
        new("sensor", OrcColumnKind.String),
        new("reading", OrcColumnKind.Double),
        new("active", OrcColumnKind.Boolean),
        new("site", OrcColumnKind.String),
    ];

    /// <summary>Reusable input records prepared outside timing.</summary>
    private object?[][] _rows = [];

    /// <summary>Validated writer settings for the current parameter combination.</summary>
    private OrcWriteOptions _options = new();

    /// <summary>Gets or sets the compression framing used for the entire container.</summary>
    [Params(OrcCompression.None, OrcCompression.Zlib, OrcCompression.Snappy, OrcCompression.Lzo, OrcCompression.Lz4, OrcCompression.Zstandard)]
    public OrcCompression Compression { get; set; }

    /// <summary>Gets or sets the maximum records per stripe.</summary>
    [Params(1024, 4096)]
    public int StripeRows { get; set; }

    /// <summary>Prepares repetitive records and verifies a complete public write/read round trip before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The exported telemetry does not match its source.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int sensors = 8;
        const int readingPeriod = 16;
        const double scale = 8;
        _rows = new object?[RowCount][];
        for (var index = 0; index < RowCount; index++)
        {
            _rows[index] = [(long)index, $"sensor-{index % sensors}", index % readingPeriod / scale, true, "north plant telemetry station"];
        }

        _options = new() { Compression = Compression, BlockSize = BlockSize, StripeRows = StripeRows };
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, Columns, Rows(), _options, CancellationToken.None).ConfigureAwait(false);
        output.Position = 0;
        var count = 0;
        await foreach (var row in OrcFile.ReadAsync(output, CancellationToken.None).ConfigureAwait(false))
        {
            if (!Equals(row["id"], (long)count) || !Equals(row["reading"], _rows[count][2]))
            {
                throw new InvalidOperationException("Unexpected compressed telemetry payload.");
            }

            count++;
        }

        if (count != RowCount)
        {
            throw new InvalidOperationException("Unexpected compressed telemetry row count.");
        }
    }

    /// <summary>Writes every record, encodes compression and completes a fresh caller-owned memory destination.</summary>
    /// <returns>Encoded container byte length, keeping output size observable.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, Columns, Rows(), _options, CancellationToken.None).ConfigureAwait(false);
        return output.Length;
    }

    /// <summary>Enumerates stable preallocated telemetry arrays independently for each export.</summary>
    /// <returns>The source records.</returns>
    private async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in _rows)
        {
            yield return row;
        }
    }
}
