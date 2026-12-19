// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Verifies JSON interchange encoding, exactness, depth and missing-versus-null contracts.</summary>
public sealed class JsonInterchangeTests
{
    /// <summary>Sampled record count.</summary>
    private const int SampleSize = 16;

    /// <summary>Record byte bound.</summary>
    private const int Limit = 4096;

    /// <summary>Parser nesting bound documented for JSON readers.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Integer beyond the exact double range.</summary>
    private const long LargeInteger = 9_007_199_254_740_993;

    /// <summary>Decimal with more digits than a double preserves.</summary>
    private const decimal ExactDecimal = 1_234_567_890.123456789M;

    /// <summary>Rows in multi-record fixtures.</summary>
    private const int TwoRows = 2;

    /// <summary>Rows in the missing-versus-null fixture.</summary>
    private const int ThreeRows = 3;

    /// <summary>Automatic relational query.</summary>
    private const string AutoSql = "SELECT * FROM read_json_auto('input')";

    /// <summary>Raw object query.</summary>
    private const string ObjectSql = "SELECT json FROM read_json_objects('input')";

    /// <summary>Large integers and exact decimals keep their lexical value without a floating intermediate.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PreservesExactNumbers()
    {
        await using var stream = new MemoryStream("{\"id\":9007199254740993,\"amount\":1234567890.123456789}"u8.ToArray());
        var row = await stream.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(LargeInteger);
        await Assert.That(row["amount"]).IsEqualTo(ExactDecimal);
    }

    /// <summary>One leading UTF-8 byte order mark is accepted in every framing mode.</summary>
    /// <param name="reader">The reader name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_json_objects")]
    [Arguments("read_ndjson_objects")]
    public async Task AcceptsLeadingByteOrderMark(string reader)
    {
        await using var stream = new MemoryStream([.. "﻿"u8, .. "{\"a\":1}\n{\"a\":2}\n"u8]);
        var rows = await stream.QueryJsonObjectsAsync(Limit, $"SELECT json FROM {reader}('input')", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoRows);
        await Assert.That(rows[0]["json"]).IsEqualTo("{\"a\":1}");
        await using var automatic = new MemoryStream([.. "﻿"u8, .. "[{\"a\":1}]"u8]);
        var row = await automatic.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(1L);
        await using var trickle = new TrickleStream([.. "﻿"u8, .. "{\"a\":3}"u8]);
        var trickled = await trickle.QueryJsonObjectsAsync(Limit, ObjectSql, CancellationToken.None).SingleAsync();
        await Assert.That(trickled["json"]).IsEqualTo("{\"a\":3}");
    }

    /// <summary>A repeated or misplaced byte order mark and invalid UTF-8 fail instead of becoming replacement characters.</summary>
    /// <param name="hex">The complete input bytes.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("EFBBBFEFBBBF7B7D")]
    [Arguments("7B7DEFBBBF7B7D")]
    [Arguments("7B2261223A2280227D")]
    [Arguments("7B2261223A22C0AF227D")]
    [Arguments("7B2261223A22EDA080227D")]
    [Arguments("EFBB7B7D")]
    public async Task RejectsInvalidEncoding(string hex)
    {
        await using var stream = new MemoryStream(Convert.FromHexString(hex));
        await Assert.That(async () => await stream.QueryJsonObjectsAsync(Limit, ObjectSql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        stream.Position = 0;
        await Assert.That(async () => await stream.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>The parser depth bound applies to raw objects and inferred records alike.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundsDepth()
    {
        await using var accepted = new MemoryStream(Nested(MaximumDepth));
        await Assert.That((await accepted.QueryJsonObjectsAsync(Limit, ObjectSql, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(1);
        accepted.Position = 0;
        await Assert.That((await accepted.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(1);
        await using var rejected = new MemoryStream(Nested(MaximumDepth + 1));
        await Assert.That(async () => await rejected.QueryJsonObjectsAsync(Limit, ObjectSql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        rejected.Position = 0;
        await Assert.That(async () => await rejected.QueryJsonAutoAsync(SampleSize, Limit, AutoSql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Relational projection maps missing and JSON null to SQL null while raw objects keep the distinction.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DistinguishesMissingFromNullInRawMode()
    {
        var input = "{\"id\":1,\"tag\":null}\n{\"id\":2}\n{\"id\":3,\"tag\":\"x\"}\n"u8.ToArray();
        await using var relational = new MemoryStream(input);
        var rows = await relational.QueryJsonAutoAsync(SampleSize, Limit, "SELECT id, tag FROM read_ndjson_auto('input') ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ThreeRows);
        await Assert.That(rows[0]["tag"]).IsNull();
        await Assert.That(rows[1]["tag"]).IsNull();
        await Assert.That(rows[ThreeRows - 1]["tag"]).IsEqualTo("x");
        await using var raw = new MemoryStream(input);
        var documents = await raw.QueryJsonObjectsAsync(Limit, "SELECT json FROM read_ndjson_objects('input')", CancellationToken.None).ToArrayAsync();
        await Assert.That(documents[0]["json"]).IsEqualTo("{\"id\":1,\"tag\":null}");
        await Assert.That(documents[1]["json"]).IsEqualTo("{\"id\":2}");
    }

    /// <summary>Builds an object containing nested arrays at the requested total depth.</summary>
    /// <param name="depth">Total container depth including the outer object.</param>
    /// <returns>UTF-8 JSON bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Nested(int depth) =>
        Encoding.UTF8.GetBytes($"{{\"a\":{new string('[', depth - 1)}{new string(']', depth - 1)}}}");

    /// <summary>Returns one byte per read to split the byte order mark across reads.</summary>
    /// <param name="bytes">The stream content.</param>
    private sealed class TrickleStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
