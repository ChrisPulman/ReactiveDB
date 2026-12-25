// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Verifies that copied tables keep indexes on functions of text and on some of the rows wherever the destination can have them.</summary>
public sealed class IndexCopyTests
{
    /// <summary>Copied table.</summary>
    private const string Members = "members";

    /// <summary>Table with such indexes.</summary>
    private const string Script = """
        CREATE TABLE members (id INTEGER PRIMARY KEY, name VARCHAR(40), city VARCHAR(40), closed DATE, state INTEGER);
        CREATE UNIQUE INDEX members_open ON members (lower(name), city) WHERE closed IS NULL;
        CREATE INDEX members_new ON members (trim(city), upper(name)) WHERE state = -7;
        CREATE INDEX members_closed ON members (closed) WHERE closed IS NOT NULL;
        INSERT INTO members VALUES (1, 'Ann', 'Oslo', NULL, 1), (2, 'ANN', 'Oslo', DATE '2024-01-01', -7);
        """;

    /// <summary>The same indexes in the spelling of ReactiveDB.</summary>
    private const string Expected = """
        members_closed: closed where closed IS NOT NULL
        members_new: TRIM(city), UPPER(name) where state = -7
        unique members_open: LOWER(name), city where closed IS NULL
        """;

    /// <summary>A copy into another engine and back has the same indexes.</summary>
    /// <param name="adapter">Adapter between two ReactiveDB databases, or an empty string for a third ReactiveDB database.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("")]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    public async Task IndexesSurviveBothWays(string adapter)
    {
        await using var scope = adapter.Length == 0 ? null : await Servers.TryOpenAsync(adapter);
        if (scope is null && adapter.Length != 0)
        {
            return;
        }

        await using var source = SourceFactory.CreateMemory(1);
        await using var memory = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        var between = scope?.Session ?? (IDataSession)memory;
        _ = await source.ExecuteAsync(Script, CancellationToken.None);
        await Assert.That((await CopyAsync(source, "main", between, scope?.Schema)).Notes).IsEmpty();
        await Assert.That((await CopyAsync(between, scope?.Schema, target, null)).Notes).IsEmpty();
        await Assert.That(await DescribeAsync(target, "main")).IsEqualTo(Expected);
        var there = between.Dialect.Relation(new(CatalogKind.Table, Members, scope?.Schema));
        _ = await between.ExecuteAsync($"INSERT INTO {there} VALUES (3, 'aNN', 'Oslo', '2024-02-02', 2)", CancellationToken.None);
        await Assert.That(async () => await between.ExecuteAsync($"INSERT INTO {there} VALUES (4, 'aNN', 'Oslo', NULL, 2)", CancellationToken.None)).Throws<Exception>();
    }

    /// <summary>An engine without such indexes gets the others, and the user learns which ones are missing.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task MissingIndexesAreExplained()
    {
        if (await Servers.TryOpenAsync(Servers.MySql) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync($"{Script} CREATE INDEX members_city ON members (city);", CancellationToken.None);
        var result = await CopyAsync(source, "main", scope.Session, scope.Schema);
        await Assert.That(string.Join('\n', result.Notes)).IsEqualTo("""
            members: the index members_closed was left out, because the new table cannot have an index with the condition closed IS NOT NULL.
            members: the index members_new was left out, because the new table cannot have an index on TRIM(city).
            members: the index members_open was left out, because the new table cannot have an index on LOWER(name).
            """);
        await Assert.That(await DescribeAsync(scope.Session, scope.Schema)).IsEqualTo("members_city: city");
    }

    /// <summary>What ReactiveDB cannot index is left out with its reason, and directions are not needed.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherExpressionsAreExplained()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        await using var target = SourceFactory.CreateMemory(1);
        const string script = """
            CREATE TABLE members (id INTEGER PRIMARY KEY, name TEXT, price REAL, state INTEGER, closed TEXT);
            CREATE INDEX a_order ON members (name DESC, lower("name"));
            CREATE INDEX b_length ON members (length(name));
            CREATE INDEX c_number ON members (lower(price));
            CREATE INDEX d_large ON members (name) WHERE state > 1;
            CREATE INDEX e_real ON members (name) WHERE price = 1;
            CREATE INDEX f_closed ON members (name) WHERE "closed" IS NULL;
            """;
        _ = await scope.Session.ExecuteAsync(script, CancellationToken.None);
        var result = await CopyAsync(scope.Session, scope.Schema, target, null);
        await Assert.That(string.Join('\n', result.Notes)).IsEqualTo("""
            members: the index b_length was left out, because the new table cannot have an index on length(name).
            members: the index c_number was left out, because the new table cannot have an index on lower(price).
            members: the index d_large was left out, because the new table cannot have an index with the condition state > 1.
            members: the index e_real was left out, because the new table cannot have an index with the condition price = 1.
            """);
        await Assert.That(await DescribeAsync(target, "main")).IsEqualTo("a_order: name, LOWER(name)\nf_closed: name where closed IS NULL");
    }

    /// <summary>A database that is written as a folder and read again keeps the indexes.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FoldersKeepIndexes()
    {
        using var directory = new TemporaryDirectory();
        await using var source = SourceFactory.CreateMemory(1);
        await using var target = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(Script, CancellationToken.None);
        var folder = directory.File("folder");
        _ = await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None);
        _ = await DatabaseFolder.ImportAsync(target, folder, CancellationToken.None);
        await Assert.That(await DescribeAsync(target, "main")).IsEqualTo(Expected);
    }

    /// <summary>Copies the table.</summary>
    /// <param name="source">Source.</param>
    /// <param name="from">Schema of the source, or null.</param>
    /// <param name="target">Destination.</param>
    /// <param name="to">Schema of the destination, or null.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<CopyResult> CopyAsync(IDataSession source, string? from, IDataSession target, string? to) => CopyRun.RunAsync(
        new(source, [new(CatalogKind.Table, Members, from)], target, to, ExistingTables.Stop, true, false),
        new Progress<WorkProgress>(),
        CancellationToken.None);

    /// <summary>Writes the indexes of the table, sorted by name.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>One line for each index.</returns>
    private static async Task<string> DescribeAsync(IDataSession session, string? schema)
    {
        var table = await session.DescribeAsync(new(CatalogKind.Table, Members, schema), CancellationToken.None);
        return string.Join('\n', SqlList.Map(
            table.Indexes,
            static index => $"{(index.IsUnique ? "unique " : string.Empty)}{index.Name}: {string.Join(", ", index.Parts)}{(index.Filter is { } filter ? $" where {filter}" : string.Empty)}"));
    }
}
