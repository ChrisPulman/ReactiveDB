// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named point reads of SQLite rowid tables.</summary>
public sealed class SqliteAccessNamedPointTests
{
    /// <summary>Fixture table name.</summary>
    private const string TableName = "readings";

    /// <summary>Second fixture row identifier.</summary>
    private const long SecondId = 2;

    /// <summary>First fixture row's raw value.</summary>
    private const long RawValue = 10;

    /// <summary>First fixture row's generated doubled value.</summary>
    private const long DoubledValue = 20;

    /// <summary>First fixture row's generated total value.</summary>
    private const long TotalValue = 21;

    /// <summary>Point reads materialize aliases and generated columns, preserving nulls and absent rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedPointReadsMaterializeGeneratedColumns()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);

        var first = await snapshot.ReadNamedRowAsync("READINGS", 1, CancellationToken.None);
        await Assert.That(first).IsNotNull();
        await Assert.That(string.Join(",", first!.Keys)).IsEqualTo("id,raw,doubled,tag,stamp,total");
        await Assert.That(first["ID"]).IsEqualTo((object)1L);
        await Assert.That(first["raw"]).IsEqualTo((object)RawValue);
        await Assert.That(first["doubled"]).IsEqualTo((object)DoubledValue);
        await Assert.That(first["tag"]).IsEqualTo((object)"ab");
        await Assert.That(first["stamp"]).IsEqualTo((object)"AB:1");
        await Assert.That(first["total"]).IsEqualTo((object)TotalValue);

        var second = await snapshot.ReadNamedRowAsync(TableName, SecondId, CancellationToken.None);
        await Assert.That(second).IsNotNull();
        await Assert.That(second!["id"]).IsEqualTo((object)SecondId);
        await Assert.That(second["raw"]).IsNull();
        await Assert.That(second["doubled"]).IsNull();
        await Assert.That(second["tag"]).IsEqualTo((object)"xy");
        await Assert.That(second["stamp"]).IsEqualTo((object)"XY:2");
        await Assert.That(second["total"]).IsNull();

        var missing = await snapshot.ReadNamedRowAsync(TableName, 0, CancellationToken.None);
        await Assert.That(missing).IsNull();
    }
}
