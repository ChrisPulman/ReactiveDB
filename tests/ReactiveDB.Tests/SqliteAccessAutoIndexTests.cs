// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical records of automatic SQLite unique indexes.</summary>
public sealed class SqliteAccessAutoIndexTests
{
    /// <summary>Automatic index created for the fixture unique constraint.</summary>
    private const string IndexName = "sqlite_autoindex_automatic_1";

    /// <summary>Number of records in the automatic index.</summary>
    private const int RecordCount = 2;

    /// <summary>Physical columns include the unique value and row identifier.</summary>
    private const int ColumnCount = 2;

    /// <summary>Identifier of the second source row.</summary>
    private const long SecondRowId = 2L;

    /// <summary>Reads automatic unique index records despite its absent SQL declaration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsAutomaticUniqueIndexPhysicalRecords()
    {
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        SqliteSchemaEntry? automaticIndex = null;
        await foreach (var entry in snapshot.ReadSchemaAsync(CancellationToken.None))
        {
            if (entry.Name == IndexName)
            {
                automaticIndex = entry;
            }
        }

        await Assert.That(automaticIndex).IsNotNull();
        await Assert.That(automaticIndex!.Sql).IsNull();
        var records = new List<IReadOnlyList<object?>>();
        await foreach (var record in snapshot.ReadIndexAsync(IndexName, CancellationToken.None))
        {
            records.Add(record);
        }

        await Assert.That(records.Count).IsEqualTo(RecordCount);
        await Assert.That(records[0].Count).IsEqualTo(ColumnCount);
        await Assert.That(records[0][0]).IsEqualTo("one");
        await Assert.That(records[0][1]).IsEqualTo(1L);
        await Assert.That(records[1].Count).IsEqualTo(ColumnCount);
        await Assert.That(records[1][0]).IsEqualTo("two");
        await Assert.That(records[1][1]).IsEqualTo(SecondRowId);
    }
}
