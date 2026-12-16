// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binary SQL conversions.</summary>
public sealed class BlobFunctionTests
{
    /// <summary>Round trips Unicode, base64 and binary concatenation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrips()
    {
        const long bytes = 6;
        await GroupingAssertions.CheckAsync(
            "SELECT decode(encode('é😀')), octet_length(encode('é😀')), base64(encode('hi')), to_base64(encode('hi')), "
            + "decode(from_base64('aGk=')), decode(encode('a') || encode('b')), decode(from_base64('')), encode(NULL), decode(NULL)",
            [["é😀", bytes, "aGk=", "aGk=", "hi", "ab", string.Empty, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT octet_length(NULL), base64(NULL), to_base64(NULL), from_base64(NULL)", [[null, null, null, null]]);
    }

    /// <summary>Rejects malformed input and invalid operand kinds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT encode()", "SELECT decode(1)", "SELECT encode(1)", "SELECT from_base64('!')", "SELECT octet_length('hi')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT decode(from_base64('/w=='))",
            CancellationToken.None).SingleAsync()).Throws<System.Text.DecoderFallbackException>();
    }

    /// <summary>Returns an independent concatenation buffer.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Detached()
    {
        byte[][] inputs = [[1]];
        var columns = new Dictionary<string, Func<byte[], object?>> { ["v"] = static row => row };
        var row = await inputs.ToAsyncEnumerable().QuerySql("SELECT v || v AS b FROM inputs", columns).SingleAsync();
        var output = (Blob)row["b"]!;
        inputs[0][0] = 0;
        await Assert.That(output.Bytes[0]).IsEqualTo((byte)1);
        await Assert.That(output.Bytes[1]).IsEqualTo((byte)1);
    }
}
