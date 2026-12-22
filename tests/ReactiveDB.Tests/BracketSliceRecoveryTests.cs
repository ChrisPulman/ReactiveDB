// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable list and Unicode text bracket slices.</summary>
public sealed class BracketSliceRecoveryTests
{
    /// <summary>CTAS expressions reused for a later journaled insert.</summary>
    private const string Projection = "id, items[2:3] AS segment, label[2:3] AS text_slice, items[:-:-1] AS reversed, label[:-:-1] AS reverse_text";

    /// <summary>Number of initial rows.</summary>
    private const int InitialRows = 3;

    /// <summary>Number of rows after the journaled insert.</summary>
    private const int FinalRows = 4;

    /// <summary>Index of the empty source row.</summary>
    private const int EmptyRow = 2;

    /// <summary>Slice length output column.</summary>
    private const string CountColumn = "n";

    /// <summary>Text slice output column.</summary>
    private const string TextColumn = "text";

    /// <summary>Expected list length.</summary>
    private const long PairLength = 2L;

    /// <summary>Expected initial first list element.</summary>
    private const long Twenty = 20L;

    /// <summary>Expected initial reversed list element.</summary>
    private const long Forty = 40L;

    /// <summary>Expected later first list element.</summary>
    private const long Nine = 9L;

    /// <summary>Expected later last list element.</summary>
    private const long Ten = 10L;

    /// <summary>Retains slice values and declarations through replay and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CtasSlicesSurviveRecovery()
    {
        using var root = new TransferRoot();
        var path = root.Combine("slices.dbrx");
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE samples (id INTEGER, items BIGINT[], label VARCHAR)", token);
            _ = await file.ExecuteSqlAsync("INSERT INTO samples VALUES (1,[10,20,NULL,40],'a😀βz'), (2,NULL,NULL), (3,[],'')", token);
            _ = await file.ExecuteSqlAsync($"CREATE TABLE slices AS SELECT {Projection} FROM samples", token);
            await CheckAsync(file.Current, false);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckAsync(replayed.Current, false);
            await replayed.CheckpointAsync(token);
            _ = await replayed.ExecuteSqlAsync("INSERT INTO samples VALUES (4,[8,9,10],'x😄q')", token);
            _ = await replayed.ExecuteSqlAsync($"INSERT INTO slices SELECT {Projection} FROM samples WHERE id = 4", token);
            await CheckAsync(replayed.Current, true);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await CheckAsync(replayed.Current, true);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await CheckAsync(restored.Current, true);
    }

    /// <summary>Checks stored schema, nulls, empty slices and Unicode scalar boundaries.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="hasLaterRow">Whether the post-checkpoint insert is present.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot, bool hasLaterRow)
    {
        var token = CancellationToken.None;
        var types = await snapshot.QuerySql("SELECT type FROM pragma_table_info('slices') WHERE name IN ('segment','reversed')", token).ToArrayAsync();
        const int listColumns = 2;
        await Assert.That(types.Length).IsEqualTo(listColumns);
        foreach (var type in types)
        {
            await Assert.That(type["type"]).IsEqualTo("BIGINT[]");
        }

        const string sql = "SELECT id, len(segment) AS n, segment[1] AS first, segment[2] AS second, text_slice AS text, "
            + "reversed[1] AS reverse_first, reverse_text FROM slices ORDER BY id";
        var rows = await snapshot.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(hasLaterRow ? FinalRows : InitialRows);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(PairLength);
        await Assert.That(rows[0]["first"]).IsEqualTo(Twenty);
        await Assert.That(rows[0]["second"]).IsNull();
        await Assert.That(rows[0][TextColumn]).IsEqualTo("😀β");
        await Assert.That(rows[0]["reverse_first"]).IsEqualTo(Forty);
        await Assert.That(rows[0]["reverse_text"]).IsEqualTo("zβ😀a");
        await Assert.That(rows[1][CountColumn]).IsNull();
        await Assert.That(rows[1][TextColumn]).IsNull();
        await Assert.That(rows[EmptyRow][CountColumn]).IsEqualTo(0L);
        await Assert.That(rows[EmptyRow][TextColumn]).IsEqualTo(string.Empty);
        if (!hasLaterRow)
        {
            return;
        }

        await Assert.That(rows[InitialRows][CountColumn]).IsEqualTo(PairLength);
        await Assert.That(rows[InitialRows]["first"]).IsEqualTo(Nine);
        await Assert.That(rows[InitialRows]["second"]).IsEqualTo(Ten);
        await Assert.That(rows[InitialRows][TextColumn]).IsEqualTo("😄q");
        await Assert.That(rows[InitialRows]["reverse_first"]).IsEqualTo(Ten);
        await Assert.That(rows[InitialRows]["reverse_text"]).IsEqualTo("q😄x");
    }
}
