// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
// Embedded Apache parquet-testing fixture bytes retain Apache-2.0 terms.
// See tests/ReactiveDB.Tests/Fixtures/ParquetDecimal/PROVENANCE.md and LICENSE.txt.

namespace ReactiveDB.Tests;

/// <summary>Independent public format decimal fixtures.</summary>
public sealed class ParquetDecimalFixturesTests
{
    /// <summary>Independent byte_array_decimal.parquet fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ByteArrayDecimal()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(
        "UEFSMRUAFaoCFaoCLBUwFQAVBhUGAAACAAAAMAEBAAAAZAIAAAAAyAIAAAABLAIAAAABkAIAAAAB9AIAAAACWAIAAAACvAIAAAADIAIAAAADhAIAAAAD6AIA"
        + "AAAETAIAAAAEsAIAAAAFFAIAAAAFeAIAAAAF3AIAAAAGQAIAAAAGpAIAAAAHCAIAAAAHbAIAAAAH0AIAAAAINAIAAAAImAIAAAAI/AIAAAAJYBUMGQUZGAV2"
        + "YWx1ZRUAFjAW0AIW0AImCAAVAhksNQAYBnNjaGVtYRUCABUMJQIYBXZhbHVlJQoVBBUIFQwAFjAZHBkcJggcFQwZBRkYBXZhbHVlFQAWMBbQAhbQAiYIAAAW"
        + "0AIWMAAoJkhWUiA1LjMuMC85IChsaW51eF9nbGliYzIuNS14NjQtNjRiaXQpAHcAAABQQVIx"));
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                await Assert.That(value).IsTypeOf<decimal>();
            }

            count++;
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Independent fixed_length_decimal.parquet fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FixedLengthDecimal()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(
        "UEFSMRUAFZwEFZwELBUwFQAVBhUIHBgLAAAAAAAAAAAACWAYCwAAAAAAAAAAAADIFgAAAAACAAAAMAEAAAAAAAAAAAAAZAAAAAAAAAAAAADIAAAAAAAAAAAA"
        + "ASwAAAAAAAAAAAABkAAAAAAAAAAAAAH0AAAAAAAAAAAAAlgAAAAAAAAAAAACvAAAAAAAAAAAAAMgAAAAAAAAAAAAA4QAAAAAAAAAAAAD6AAAAAAAAAAAAARM"
        + "AAAAAAAAAAAABLAAAAAAAAAAAAAFFAAAAAAAAAAAAAV4AAAAAAAAAAAABdwAAAAAAAAAAAAGQAAAAAAAAAAAAAakAAAAAAAAAAAABwgAAAAAAAAAAAAHbAAA"
        + "AAAAAAAAAAfQAAAAAAAAAAAACDQAAAAAAAAAAAAImAAAAAAAAAAAAAj8AAAAAAAAAAAACWAVAhksSAxzcGFya19zY2hlbWEVAgAVDhUWFQIYBXZhbHVlJQoV"
        + "BBUyABYwGRwZHCYIHBUOGTUIBgAZGAV2YWx1ZRUAFjAW/gQW/gQmCDwYCwAAAAAAAAAAAAlgGAsAAAAAAAAAAAAAyBYAABkcFQAVABUCAAAAFv4EFjAAGRwY"
        + "KW9yZy5hcGFjaGUuc3Bhcmsuc3FsLnBhcnF1ZXQucm93Lm1ldGFkYXRhGGJ7InR5cGUiOiJzdHJ1Y3QiLCJmaWVsZHMiOlt7Im5hbWUiOiJ2YWx1ZSIsInR5"
        + "cGUiOiJkZWNpbWFsKDI1LDIpIiwibnVsbGFibGUiOnRydWUsIm1ldGFkYXRhIjp7fX1dfQAYSXBhcnF1ZXQtbXIgdmVyc2lvbiAxLjguMiAoYnVpbGQgYzY1"
        + "MjI3ODg2MjllNTkwYTUzZWI3OTg3NGI5NWY2YzNmZjExZjE2YykAWgEAAFBBUjE="));
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                await Assert.That(value).IsTypeOf<decimal>();
            }

            count++;
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Independent int32_decimal.parquet fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Int32Decimal()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(
        "UEFSMRUAFcwBFcwBLBUwFQAVBhUIHBgEYAkAABgEZAAAABYAAAAAAgAAADABZAAAAMgAAAAsAQAAkAEAAPQBAABYAgAAvAIAACADAACEAwAA6AMAAEwEAACw"
        + "BAAAFAUAAHgFAADcBQAAQAYAAKQGAAAIBwAAbAcAANAHAAA0CAAAmAgAAPwIAABgCQAAFQIZLEgMc3Bhcmtfc2NoZW1hFQIAFQIlAhgFdmFsdWUlChUEFQgA"
        + "FjAZHBkcJggcFQIZNQgGABkYBXZhbHVlFQAWMBaSAhaSAiYIPBgEYAkAABgEZAAAABYAABkcFQAVABUCAAAAFpICFjAAGRwYKW9yZy5hcGFjaGUuc3Bhcmsu"
        + "c3FsLnBhcnF1ZXQucm93Lm1ldGFkYXRhGGF7InR5cGUiOiJzdHJ1Y3QiLCJmaWVsZHMiOlt7Im5hbWUiOiJ2YWx1ZSIsInR5cGUiOiJkZWNpbWFsKDQsMiki"
        + "LCJudWxsYWJsZSI6dHJ1ZSwibWV0YWRhdGEiOnt9fV19ABhJcGFycXVldC1tciB2ZXJzaW9uIDEuOC4yIChidWlsZCBjNjUyMjc4ODYyOWU1OTBhNTNlYjc5"
        + "ODc0Yjk1ZjZjM2ZmMTFmMTZjKQBJAQAAUEFSMQ=="));
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                await Assert.That(value).IsTypeOf<decimal>();
            }

            count++;
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Independent int64_decimal.parquet fixture.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Int64Decimal()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(
        "UEFSMRUAFYwDFYwDLBUwFQAVBhUIHBgIYAkAAAAAAAAYCGQAAAAAAAAAFgAAAAACAAAAMAFkAAAAAAAAAMgAAAAAAAAALAEAAAAAAACQAQAAAAAAAPQBAAAA"
        + "AAAAWAIAAAAAAAC8AgAAAAAAACADAAAAAAAAhAMAAAAAAADoAwAAAAAAAEwEAAAAAAAAsAQAAAAAAAAUBQAAAAAAAHgFAAAAAAAA3AUAAAAAAABABgAAAAAA"
        + "AKQGAAAAAAAACAcAAAAAAABsBwAAAAAAANAHAAAAAAAANAgAAAAAAACYCAAAAAAAAPwIAAAAAAAAYAkAAAAAAAAVAhksSAxzcGFya19zY2hlbWEVAgAVBCUC"
        + "GAV2YWx1ZSUKFQQVFAAWMBkcGRwmCBwVBBk1CAYAGRgFdmFsdWUVABYwFuIDFuIDJgg8GAhgCQAAAAAAABgIZAAAAAAAAAAWAAAZHBUAFQAVAgAAABbiAxYw"
        + "ABkcGClvcmcuYXBhY2hlLnNwYXJrLnNxbC5wYXJxdWV0LnJvdy5tZXRhZGF0YRhieyJ0eXBlIjoic3RydWN0IiwiZmllbGRzIjpbeyJuYW1lIjoidmFsdWUi"
        + "LCJ0eXBlIjoiZGVjaW1hbCgxMCwyKSIsIm51bGxhYmxlIjp0cnVlLCJtZXRhZGF0YSI6e319XX0AGElwYXJxdWV0LW1yIHZlcnNpb24gMS44LjIgKGJ1aWxk"
        + "IGM2NTIyNzg4NjI5ZTU5MGE1M2ViNzk4NzRiOTVmNmMzZmYxMWYxNmMpAFIBAABQQVIx"));
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            foreach (var value in row.Values)
            {
                await Assert.That(value).IsTypeOf<decimal>();
            }

            count++;
        }

        await Assert.That(count).IsGreaterThan(0);
    }
}
