// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>SHA-256 SQL behavior.</summary>
public sealed class Sha256Tests
{
    /// <summary>Hashes text and binary data and propagates null.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Digests()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT sha256(''), sha256('abc'), sha256(encode('abc')), sha256(from_hex('AABB')), sha256(NULL)",
            [[
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
                "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                "d798d1fac6bd4bb1c11f50312760351013379a0ab6f0a8c0af8a506b96b2525a", null]]);
        await GroupingAssertions.CheckAsync("SELECT sha256('é') = sha256(encode('é'))", [[true]]);
        var hash = SqlBlob.Bind<object>("SHA256", [static row => row])!;
        await Assert.That(hash(Convert.FromHexString("AABB"))).IsEqualTo("d798d1fac6bd4bb1c11f50312760351013379a0ab6f0a8c0af8a506b96b2525a");
    }

    /// <summary>Rejects incorrect argument counts and types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT sha256()", "SELECT sha256('a', 'b')", "SELECT sha256(42)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
