// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks configurable UTF-8 binary decoding.</summary>
public sealed class BlobDecodePolicyTests
{
    /// <summary>Handles malformed sequences, valid Unicode, and null operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Policies()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT decode(unhex('61FF62'), 'replace'), decode(unhex('61FF62'), 'ignore'), decode(encode('é😀'), 'strict'), "
            + "decode(encode(''), 'REPLACE'), decode(NULL, 'strict'), decode(encode('a'), NULL)",
            [["a?b", "ab", "é😀", string.Empty, null, null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT decode(encode('éЛ€😀'), 'replace'), decode(unhex('E282'), 'replace'), decode(unhex('E24141'), 'replace'), "
            + "decode(unhex('C080EDA080F4908080'), 'replace'), decode(unhex('C241'), 'replace'), decode(unhex('E28241'), 'replace'), "
            + "decode(unhex('F0908041'), 'replace')",
            [["éЛ€😀", "??", "??A", "?????????", "??", "???", "????"]]);
    }

    /// <summary>Rejects unsupported policies, wrong kinds, wrong arities, and strict malformed input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidPolicies()
    {
        foreach (var sql in new[]
        {
            "SELECT decode(encode('a'), 'other')",
            "SELECT decode(encode('a'), 1)",
            "SELECT decode(1, 'ignore')",
            "SELECT decode()",
            "SELECT decode(encode('a'), 'strict', 'ignore')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT decode(unhex('FF'), 'strict')",
            CancellationToken.None).SingleAsync()).Throws<System.Text.DecoderFallbackException>();
    }
}
