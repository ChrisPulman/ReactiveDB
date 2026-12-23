// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite generated and virtual-table hidden columns against actual provider metadata.</summary>
public sealed class LiveRealGeneratedColumnsTests
{
    /// <summary>The metadata hidden-status field.</summary>
    private const string Hidden = "hidden";

    /// <summary>The provider schema.</summary>
    private const string Schema = "main";

    /// <summary>The expected generated-table column count.</summary>
    private const int Four = 4;

    /// <summary>The metadata column-name field.</summary>
    private const string Name = "name";

    /// <summary>The virtual table name.</summary>
    private const string Documents = "documents";

    /// <summary>Expected normal, virtual and stored generated flags.</summary>
    private static readonly long[] Statuses = [0, 0, 2, 3];

    /// <summary>Expected physical declaration order.</summary>
    private static readonly string[] Names = ["id", "x", "doubled", "shifted"];

    /// <summary>Virtual and stored generated columns have distinct hidden flags while remaining visible in wildcard scans.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedColumnsExposeKindsAndValues()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE calculated(id INTEGER PRIMARY KEY, x INTEGER, doubled INTEGER AS (x*2) VIRTUAL, shifted INTEGER AS (x+3) STORED);"
            + " INSERT INTO calculated(id,x) VALUES(1,4);");
        var database = LiveRealFixture.Database(anchor);
        var metadata = await SqliteLive.ColumnsAsync(database, "calculated", Schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(metadata.Length).IsEqualTo(Four);
        for (var index = 0; index < metadata.Length; index++)
        {
            await Assert.That(metadata[index]["cid"]).IsEqualTo((long)index);
            await Assert.That(metadata[index][Name]).IsEqualTo(Names[index]);
            await Assert.That(metadata[index][Hidden]).IsEqualTo(Statuses[index]);
        }

        var row = await SqliteLive.ScanAsync(database, "calculated", Schema, new(), CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(Four);
        const long doubled = 8;
        const long shifted = 7;
        await Assert.That(row["doubled"]).IsEqualTo(doubled);
        await Assert.That(row["shifted"]).IsEqualTo(shifted);
    }

    /// <summary>Virtual-table hidden columns appear in table_xinfo metadata while wildcard scans omit them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VirtualTableHiddenColumnsAreMetadataOnly()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE VIRTUAL TABLE documents USING fts5(body); INSERT INTO documents(body) VALUES('red fox');");
        var database = LiveRealFixture.Database(anchor);
        var metadata = await SqliteLive.ColumnsAsync(database, Documents, Schema, CancellationToken.None).ToArrayAsync();
        const int three = 3;
        await Assert.That(metadata.Length).IsEqualTo(three);
        await Assert.That(metadata[0][Name]).IsEqualTo("body");
        await Assert.That(metadata[0][Hidden]).IsEqualTo(0L);
        await Assert.That(metadata[1][Name]).IsEqualTo(Documents);
        await Assert.That(metadata[1][Hidden]).IsEqualTo(1L);
        await Assert.That(metadata[2][Name]).IsEqualTo("rank");
        await Assert.That(metadata[2][Hidden]).IsEqualTo(1L);
        var row = await SqliteLive.ScanAsync(database, Documents, Schema, new(), CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        await Assert.That(row["body"]).IsEqualTo("red fox");
    }
}
