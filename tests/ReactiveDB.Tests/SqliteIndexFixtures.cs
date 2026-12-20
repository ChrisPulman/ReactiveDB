// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Provides immutable SQLite-generated rollback database snapshots.</summary>
/// <remarks>Generated with Microsoft.Data.Sqlite 10.0.16. Each recipe starts with
/// <c>PRAGMA page_size=512; PRAGMA journal_mode=DELETE; CREATE TABLE events(value TEXT, sensor INTEGER, tick INTEGER, PRIMARY KEY(sensor,tick DESC)) WITHOUT ROWID;</c>
/// The events root is page 2; records store sensor, tick, value in physical order.
/// Each call returns an independent byte array.</remarks>
internal static class SqliteIndexFixtures
{
    /// <summary>Returns the small SQLite snapshot.</summary>
    /// <returns>A fresh database image with 512-byte pages.</returns>
    /// <remarks>INSERT INTO events VALUES('v1',1,1),('v2',1,2),('v1',2,1);</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Small() => Decode(
        "G/8DAI7DOBY8CwfVLShkzvsCuaqmrhJoIAwrQDU5OUXkKpycXDdkwuaz3AG1FaC1+1/BB62tgMLmgWSQ4C8OlMq8telRREVnv9Mz"
        + "5tLYbebHe/5Alz4GEoMkAQwz7AKssjh0g9oApC/1Ff3QmnKjOFZ7oIYZ4ZkMIYdJsk3GJaUPb7hHV0Lq6fr3AHHEIhKkfe2z6T6N"
        + "ljIImTy3LNOzNW9XO30SAKZ+6K/bp1wm15IfGs9ud75sz/FYeXYB");

    /// <summary>Returns the large SQLite snapshot.</summary>
    /// <returns>A fresh database image with 512-byte pages.</returns>
    /// <remarks>Insert ('v'||tick,sensor,tick) for sensors 1 through 4 and ticks 1 through 150.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Large() => Decode(
        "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"
        + "AQCwdb0GBADA426XGdROQAYAHg==");

    /// <summary>Returns the overflow SQLite snapshot.</summary>
    /// <returns>A fresh database image with 512-byte pages.</returns>
    /// <remarks>INSERT INTO events VALUES(replace(hex(zeroblob(1000)),'0','x'),1,1);</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Overflow() => Decode(
        "G/8LAI7TJTTlmjYI4tTPWpyLBdcCmRaaHVigRblagMqlKjSLnmDXnWJGESb/V/Cg1gqoLcNC/QLGwgsmmLlrU/iRrP2Oj1KcLMt0"
        + "BUJaQBBrRASBxvdBB6gUEwGQsURAFsm+O4AgvMmnqJtDEjTX84TjBg0hQjWKRA4jZZtk5wA+eMM93BJS76+/BwhTLFg8ta99dA28"
        + "OXGCkzy3MOSzNc31ymDik/80VzA5+2yKYfzS/a8FJEDe5dUCyhCAqLmqKB0ylwA=");

    /// <summary>Returns the empty SQLite snapshot.</summary>
    /// <returns>A fresh database image with 512-byte pages.</returns>
    /// <remarks>No INSERT statements.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Empty() => Decode(
        "G/8DAI6TJQYGeYPn/7d530c8c2hEs1B0STQtLi55WqMyYc12zlP9/W2wwaSAwkRj6BIOjFJNt4l4+Kmg+I3OQBbN63n3+O0PdNGj"
        + "EGGIY0AABQCgUl/0vVAZACJ/7BXlsGpihVEk6x0aIsJIReSwUrbJfiTw4Q339EpIe37+HiCOmHeM2tex3dyS6SiGsMlzT1M+W+ty"
        + "rL7ZxQVQJA==");

    /// <summary>Expands a compressed SQLite image.</summary>
    /// <param name="encoded">The Brotli image encoded as Base64.</param>
    /// <returns>The decompressed database bytes.</returns>
    private static byte[] Decode(string encoded)
    {
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var destination = new MemoryStream();
        compressed.CopyTo(destination);
        return destination.ToArray();
    }
}
