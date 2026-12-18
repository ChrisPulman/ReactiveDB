// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded checkpoint page reads.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Checkpoint page read")]
public class CheckpointPageReadBenchmarks : IDisposable
{
    /// <summary>Input page stream.</summary>
    private MemoryStream _stream = null!;

    /// <summary>Builds a valid single-page fixture.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int pageSize = 4096;
        const int signedSize = 4064;
        const int totalOffset = 20;
        const int lengthOffset = 28;
        const int countOffset = 16;
        const int versionOffset = 8;
        const int payloadLength = 64;
        var page = new byte[pageSize];
        "RDBPAGE1"u8.CopyTo(page);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(versionOffset), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(countOffset), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(totalOffset), payloadLength);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(lengthOffset), payloadLength);
        _ = System.Security.Cryptography.SHA256.HashData(page.AsSpan(0, signedSize), page.AsSpan(signedSize));
        _stream = new(page);
    }

    /// <summary>Releases the fixture stream.</summary>
    [GlobalCleanup]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Materializes the requested payload.</summary>
    /// <returns>The page payload.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<ReadOnlyMemory<byte>> ReadPage() => DatabaseCheckpointPages.ReadAsync(_stream, 0, CancellationToken.None);

    /// <summary>Releases the fixture stream when disposing.</summary>
    /// <param name="disposing">Whether managed resources should be released.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stream?.Dispose();
        }
    }
}
