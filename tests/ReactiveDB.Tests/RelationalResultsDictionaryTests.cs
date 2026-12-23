// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks detached dictionary rows across multiple relational result sets.</summary>
public sealed class RelationalResultsDictionaryTests
{
    /// <summary>Materializes all result sets through an owned connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseRowsPreserveSetAndRowIndexes()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var rows = await database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, CancellationToken.None).ToArrayAsync();

        await Assert.That(connection.Disposed).IsTrue();
        await CheckRowsAsync(rows);
    }

    /// <summary>Materializes all result sets inside a transaction and keeps rows after it closes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionRowsRemainDetachedAfterTransaction()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        RelationalResult<IReadOnlyDictionary<string, object?>>[]? rows = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                rows = await session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).ToArrayAsync(token);
            },
            CancellationToken.None);

        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
        await CheckRowsAsync(rows!);
    }

    /// <summary>Checks index transitions, nulls, case-insensitive names and independent row values.</summary>
    /// <param name="rows">Fully materialized results.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRowsAsync(RelationalResult<IReadOnlyDictionary<string, object?>>[] rows)
    {
        const int rowCount = 4;
        const int firstValue = 10;
        const int secondValue = 20;
        const int lastSet = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[0].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[0].Value["ID"]).IsEqualTo(firstValue);
        await Assert.That(rows[1].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[1].RowIndex).IsEqualTo(1L);
        await Assert.That(rows[1].Value["id"]).IsEqualTo(secondValue);
        await Assert.That(rows[2].ResultIndex).IsEqualTo(lastSet);
        await Assert.That(rows[2].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[2].Value["NAME"]).IsEqualTo("third");
        await Assert.That(rows[3].ResultIndex).IsEqualTo(lastSet);
        await Assert.That(rows[3].RowIndex).IsEqualTo(1L);
        await Assert.That(rows[3].Value["name"]).IsNull();
        await Assert.That(ReferenceEquals(rows[0].Value, rows[1].Value)).IsFalse();
        await Assert.That(ReferenceEquals(rows[2].Value, rows[3].Value)).IsFalse();
    }
}
