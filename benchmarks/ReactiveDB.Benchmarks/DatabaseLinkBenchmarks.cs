// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded application framing separately from platform TLS and network latency.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Named operation framing")]
public class DatabaseLinkBenchmarks
{
    /// <summary>Measures request encoding and a complete bounded frame write/read.</summary>
    /// <returns>The decoded frame.</returns>
    [Benchmark]
    public async Task<byte[]> NamedOperationFrame()
    {
        await using var stream = new MemoryStream();
        await DatabaseLinkFrame.WriteAsync(stream, DatabaseLinkFrame.Request("sensor.snapshot"), CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        return await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumRequestLength, CancellationToken.None).ConfigureAwait(false);
    }
}
