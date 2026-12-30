// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Binary text decoding.</summary>
public sealed class UnbinTests
{
    /// <summary>Checks aliases, byte alignment, empty and null values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Decode()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT unbin('0110') AS a, from_binary('100000001') AS b, unbin('0100000101000010') AS c, unbin('') AS d, unbin(NULL) AS e",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(Convert.ToHexString(((Blob)rows[0]["a"]!).Bytes)).IsEqualTo("06");
        await Assert.That(Convert.ToHexString(((Blob)rows[0]["b"]!).Bytes)).IsEqualTo("0101");
        await Assert.That(Convert.ToHexString(((Blob)rows[0]["c"]!).Bytes)).IsEqualTo("4142");
        await Assert.That(((Blob)rows[0]["d"]!).Bytes.Length).IsEqualTo(0);
        await Assert.That(rows[0]["e"]).IsNull();
    }

    /// <summary>Rejects invalid arity and operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT unbin()", "SELECT from_binary('1','0')", "SELECT unbin('012')", "SELECT unbin(1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
