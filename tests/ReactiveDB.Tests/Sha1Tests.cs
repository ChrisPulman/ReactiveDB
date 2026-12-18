// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>SHA-1 SQL behavior.</summary>
public sealed class Sha1Tests
{
    /// <summary>Hashes text and binary data and propagates null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Digests()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT sha1(''), sha1('abc'), sha1(encode('abc')), sha1(from_hex('AABB')), sha1(NULL)",
            [[
                "da39a3ee5e6b4b0d3255bfef95601890afd80709",
                "a9993e364706816aba3e25717850c26c9cd0d89d",
                "a9993e364706816aba3e25717850c26c9cd0d89d",
                "65b1e351a6cbfeb41c927222bc9ef53aad3396b0", null]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('é') = sha1(encode('é'))", [[true]]);
        var hash = SqlBlob.Bind<object>("SHA1", [static row => row])!;
        await Assert.That(hash(Convert.FromHexString("AABB"))).IsEqualTo("65b1e351a6cbfeb41c927222bc9ef53aad3396b0");
    }

    /// <summary>Rejects incorrect argument counts and types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT sha1()", "SELECT sha1('a', 'b')", "SELECT sha1(42)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks padding boundaries and Unicode byte lengths against fixed vectors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PaddingVectors()
    {
        const int million = 1_000_000;
        await Assert.That(SqlSha1.Hash(new string('a', million))).IsEqualTo("34aa973cd4c4daa4f61eeb2bdbad27316534016f");
        await GroupingAssertions.CheckAsync("SELECT sha1('é😀é😀é😀é😀é😀é😀é😀é😀é😀é😀é😀é😀')", [["ad28f99b59feac255be9361ec194062e397919dd"]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')", [["c1c8bbdc22796e28c0e15163d20899b65621d65a"]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')", [["c2db330f6083854c99d4b5bfb6e8f29f201be699"]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')", [["03f09f5b158a7a8cdad920bddc29b81c18a551f5"]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')", [["0098ba824b5c16427bd7a1122a5a442a25ec644d"]]);
        await GroupingAssertions.CheckAsync("SELECT sha1('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')", [["11655326c708d70319be2610e8a57d9a5b959d3b"]]);
        const int twoBlockBoundary = 120;
        await Assert.That(SqlSha1.Hash(new string('a', twoBlockBoundary))).IsEqualTo("f34c1488385346a55709ba056ddd08280dd4c6d6");
    }
}
