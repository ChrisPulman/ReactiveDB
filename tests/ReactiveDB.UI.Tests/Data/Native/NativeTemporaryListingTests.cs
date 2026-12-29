// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Temporary relations belong to the editor that created them.</summary>
public sealed class NativeTemporaryListingTests
{
    /// <summary>Lists visible relations.</summary>
    private const string ShowTables = "SHOW TABLES";

    /// <summary>Reads the temporary view.</summary>
    private const string ReadVisible = "SELECT id FROM visible";

    /// <summary>Each editor lists only its own temporary table alongside shared tables.</summary>
    /// <param name="sql">Catalog listing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables)]
    [Arguments("SHOW ALL TABLES")]
    public async Task ListsOnlyThisEditorsTemporaryTables(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var second = session.OpenChannel();
        await using (var first = session.OpenChannel())
        {
            _ = await ScriptReader.RunAsync(first, "CREATE TABLE shared(id INTEGER); CREATE TEMP TABLE first_temp(id INTEGER); INSERT INTO first_temp VALUES (1)");
            _ = await ScriptReader.RunAsync(second, "CREATE TEMP TABLE second_temp(id INTEGER); INSERT INTO second_temp VALUES (2)");
            await Assert.That(await NamesAsync(first, sql)).IsEqualTo("first_temp;shared");
            await Assert.That(await NamesAsync(second, sql)).IsEqualTo("second_temp;shared");
            await Assert.That(await ScriptReader.RunAsync(first, "SELECT id FROM first_temp")).IsEqualTo("1");
            await Assert.That(await ScriptReader.RunAsync(second, "SELECT id FROM second_temp")).IsEqualTo("2");
            var parameters = ExecutionOptions.Everything with { Parameters = new Dictionary<string, object?> { ["id"] = 1 } };
            await Assert.That(await ScriptReader.RunAsync(first, "SELECT id FROM first_temp WHERE id = $id", parameters)).IsEqualTo("1");
        }

        await using var third = session.OpenChannel();
        await Assert.That(await NamesAsync(third, sql)).IsEqualTo("shared");
        await Assert.That(await NamesAsync(second, sql)).IsEqualTo("second_temp;shared");
    }

    /// <summary>Changing schema does not close the editor's temporary session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsTemporaryTablesAfterChangingSchema()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE SCHEMA other; CREATE TEMP TABLE scratch(id INTEGER); INSERT INTO scratch VALUES (7); USE other; USE main");
        await Assert.That(await NamesAsync(channel, ShowTables)).IsEqualTo("scratch");
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT id FROM scratch")).IsEqualTo("7");
    }

    /// <summary>Quoted temporary names also route writes to the editor's connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesQuotedTemporaryTable()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TEMP TABLE \"quoted table\"(id INTEGER); INSERT INTO \"quoted table\" VALUES (3)");
        await Assert.That(await NamesAsync(channel, ShowTables)).IsEqualTo("quoted table");
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT id FROM \"quoted table\"")).IsEqualTo("3");
    }

    /// <summary>Transactions stage and roll back the editor's own temporary tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollsBackTemporaryChangesInEditor()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        await using var other = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TEMP TABLE scratch(id INTEGER); INSERT INTO scratch VALUES (1)");
        _ = await ScriptReader.RunAsync(channel, "BEGIN; INSERT INTO scratch VALUES (2)");
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT id FROM scratch ORDER BY id")).IsEqualTo("1;2");
        await Assert.That(await NamesAsync(other, ShowTables)).IsEmpty();
        _ = await ScriptReader.RunAsync(channel, "ROLLBACK");
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT id FROM scratch")).IsEqualTo("1");
    }

    /// <summary>Temporary views and macros resolve and disappear in their own editor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporaryViewsAndMacrosStayPrivate()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var first = session.OpenChannel();
        await using var second = session.OpenChannel();
        _ = await ScriptReader.RunAsync(first, "CREATE TEMP MACRO adjust(x) AS x + 10; CREATE TEMP VIEW visible AS SELECT adjust(1) AS id");
        _ = await ScriptReader.RunAsync(second, "CREATE TEMP MACRO adjust(x) AS x + 20; CREATE TEMP VIEW visible AS SELECT adjust(1) AS id");
        var parameters = ExecutionOptions.Everything with { Parameters = new Dictionary<string, object?> { ["id"] = 1 } };
        await Assert.That(await ScriptReader.RunAsync(first, "SELECT adjust($id) AS id", parameters)).IsEqualTo("11");
        await Assert.That(await ScriptReader.RunAsync(first, ReadVisible)).IsEqualTo("11");
        await Assert.That(await ScriptReader.RunAsync(second, ReadVisible)).IsEqualTo("21");
        _ = await ScriptReader.RunAsync(first, "DROP VIEW visible; DROP MACRO adjust");
        await Assert.That(await ScriptReader.RunAsync(second, ReadVisible)).IsEqualTo("21");
    }

    /// <summary>Reads only the name column of a listing.</summary>
    /// <param name="channel">Editor channel.</param>
    /// <param name="sql">Listing statement.</param>
    /// <returns>Names in listing order.</returns>
    private static async Task<string> NamesAsync(IQueryChannel channel, string sql)
    {
        var names = new List<string>();
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, CancellationToken.None))
        {
            if (result.Rows is not { } rows)
            {
                continue;
            }

            await foreach (var row in rows.Rows)
            {
                var index = Array.IndexOf(rows.Columns.Current, "name");
                names.Add((string)row[index]!);
            }
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(';', names);
    }
}
