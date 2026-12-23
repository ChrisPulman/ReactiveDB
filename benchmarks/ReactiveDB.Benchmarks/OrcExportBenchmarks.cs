// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded-stripe ORC export of IoT telemetry into a reusable stream.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC export stripe rows={StripeRows}")]
public class OrcExportBenchmarks : IDisposable
{
    /// <summary>Number of telemetry records exported per operation.</summary>
    private const int RowCount = 8192;

    /// <summary>Schema shared by all stripe configurations.</summary>
    private static readonly OrcColumn[] Columns =
    [
        new("id", OrcColumnKind.Long),
        new("sensor", OrcColumnKind.String),
        new("reading", OrcColumnKind.Double),
        new("active", OrcColumnKind.Boolean),
    ];

    /// <summary>Output buffer whose allocated storage is reused between operations.</summary>
    private readonly MemoryStream _output = new();

    /// <summary>Prepared telemetry input arrays.</summary>
    private object?[][] _rows = [];

    /// <summary>Gets or sets the maximum records per stripe.</summary>
    [Params(256, 4096)]
    public int StripeRows { get; set; }

    /// <summary>Prepares records and verifies total rows and stripe boundaries in the output metadata.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Export metadata differs from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int sensors = 16;
        const int alternating = 2;
        const double scale = 8D;
        _rows = new object?[RowCount][];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = [(long)index, $"sensor-{index % sensors}", index / scale, index % alternating == 0];
        }

        _ = await Export();
        var metadata = OrcFile.ReadMetadata(_output.GetBuffer().AsSpan(0, (int)_output.Length));
        if (metadata.RowCount != RowCount || metadata.Stripes.Count != RowCount / StripeRows)
        {
            throw new InvalidOperationException("Unexpected ORC export metadata counts.");
        }
    }

    /// <summary>Disposes the reusable output buffer after measurement.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Writes the complete fixture while reusing output buffer capacity.</summary>
    /// <returns>Encoded ORC container length.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        _output.Position = 0;
        _output.SetLength(0);
        await OrcFile.WriteAsync(_output, Columns, Rows(), StripeRows, CancellationToken.None);
        return _output.Length;
    }

    /// <summary>Releases managed resources when explicitly disposed.</summary>
    /// <param name="disposing">Whether managed resources may be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _output.Dispose();
        }
    }

    /// <summary>Enumerates reusable telemetry records independently for each export.</summary>
    /// <returns>Telemetry record stream.</returns>
    private async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in _rows)
        {
            yield return row;
        }
    }
}
