// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks existing single-result queries never advance into later provider result sets.</summary>
public sealed class RelationalResultsLegacyTests
{
    /// <summary>The number of rows in the first fixture result.</summary>
    private const int Two = 2;

    /// <summary>The first fixture integer.</summary>
    private const int Ten = 10;

    /// <summary>The second fixture integer.</summary>
    private const int Twenty = 20;

    /// <summary>Dictionary and typed legacy queries return only the first result despite empty and incompatible later sets.</summary>
    /// <param name="typed">Whether to project provider records explicitly.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LegacyQueryStopsAfterFirstSet(bool typed)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        if (typed)
        {
            var rows = await database.QueryAsync(RelationalResultsFixture.Configure, null, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(Two);
            await Assert.That(rows[0]).IsEqualTo(Ten);
            await Assert.That(rows[1]).IsEqualTo(Twenty);
        }
        else
        {
            var rows = await database.QueryAsync(RelationalResultsFixture.Configure, null, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(Two);
            await Assert.That(rows[0]["Id"]).IsEqualTo(Ten);
            await Assert.That(rows[1]["Id"]).IsEqualTo(Twenty);
        }

        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>An empty first set remains empty across multiple empty sets and a populated trailing set.</summary>
    /// <param name="typed">Whether the empty-set projection is typed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyFirstDoesNotSearchForLaterRows(bool typed)
    {
        using var first = new DataTable();
        _ = first.Columns.Add("Id", typeof(int));
        using var middle = new DataTable();
        _ = middle.Columns.Add("Blank", typeof(int));
        using var populated = new DataTable();
        _ = populated.Columns.Add("Name", typeof(string));
        _ = populated.Rows.Add("must not appear");
        using var trailing = new DataTable();
        _ = trailing.Columns.Add("Last", typeof(int));
        var connection = new RecordingConnection { ReaderFactory = _ => new DataTableReader([first, middle, populated, trailing]) };
        var database = new RelationalDatabase(() => connection);
        if (typed)
        {
            var rows = await database.QueryAsync(RelationalResultsFixture.Configure, null, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
            await Assert.That(rows).IsEmpty();
        }
        else
        {
            var rows = await database.QueryAsync(RelationalResultsFixture.Configure, null, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows).IsEmpty();
        }

        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }
}
