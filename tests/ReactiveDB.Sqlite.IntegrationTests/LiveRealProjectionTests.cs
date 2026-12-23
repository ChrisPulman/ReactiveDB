// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks typed projection over actual SQLite storage classes.</summary>
public sealed class LiveRealProjectionTests
{
    /// <summary>Typed scans retain SQLite storage values and respect offset and limit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedProjectionPreservesStorageClasses()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE samples (id INTEGER PRIMARY KEY, payload); "
            + "INSERT INTO samples VALUES (1,NULL),(2,9223372036854775807),(3,1.25),(4,'héllo'),(5,X'00FF')");
        var database = LiveRealFixture.Database(anchor);
        var options = new RelationalScan { Columns = ["id", "payload"], OrderBy = [new("id", false)] };
        var rows = await SqliteLive.ScanAsync(database, "samples", "main", options, Project, CancellationToken.None).ToArrayAsync();
        const int rowCount = 5;
        const int realIndex = 2;
        const int textIndex = 3;
        const int blobIndex = 4;
        const double realValue = 1.25;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0].Value).IsNull();
        await Assert.That(rows[1].Value).IsEqualTo(long.MaxValue);
        await Assert.That(rows[realIndex].Value).IsEqualTo(realValue);
        await Assert.That(rows[textIndex].Value).IsEqualTo("héllo");
        await Assert.That(Convert.ToHexString((byte[])rows[blobIndex].Value!)).IsEqualTo("00FF");

        const long offset = 2;
        const long limit = 2;
        var window = options with { Offset = offset, Limit = limit };
        var bounded = await SqliteLive.ScanAsync(database, "samples", "main", window, Project, CancellationToken.None).ToArrayAsync();
        const int boundedCount = 2;
        const long realId = 3;
        const long textId = 4;
        await Assert.That(bounded.Length).IsEqualTo(boundedCount);
        await Assert.That(bounded[0].Id).IsEqualTo(realId);
        await Assert.That(bounded[0].Value).IsEqualTo(realValue);
        await Assert.That(bounded[1].Id).IsEqualTo(textId);
        await Assert.That(bounded[1].Value).IsEqualTo("héllo");
    }

    /// <summary>Projects a detached SQLite row using its native provider value.</summary>
    /// <param name="record">Current provider row.</param>
    /// <returns>Identifier and nullable storage value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (long Id, object? Value) Project(IDataRecord record) =>
        (record.GetInt64(0), record.IsDBNull(1) ? null : record.GetValue(1));
}
