// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;

namespace ReactiveDB.UI.Tests.Data.Hub;

/// <summary>Listings use the catalog visible to the editor that executes them.</summary>
public sealed class HubListingTests
{
    /// <summary>Name of the combined source.</summary>
    private const string HubName = "combined";

    /// <summary>Text appended when the listing includes the source.</summary>
    private const string HubSource = $"|{HubName}";

    /// <summary>Lists the visible table names.</summary>
    private const string ShowTables = "SHOW TABLES";

    /// <summary>Lists names and their sources.</summary>
    private const string ShowAllTables = "SHOW ALL TABLES";

    /// <summary>Opens a transaction and stages a table.</summary>
    private const string StageTable = "BEGIN; CREATE TABLE staged(id INTEGER)";

    /// <summary>Discards the open transaction.</summary>
    private const string Rollback = "ROLLBACK";

    /// <summary>DDL and rollback in one script affect each subsequent listing.</summary>
    /// <param name="sql">Listing statement.</param>
    /// <param name="suffix">Desktop source column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables, "")]
    [Arguments(ShowAllTables, HubSource)]
    public async Task ListsStagedChangesAndRollback(string sql, string suffix)
    {
        await using var hub = new HubSession(HubName);
        await using var channel = hub.OpenChannel();
        var results = await ListingsAsync(channel, $"CREATE TABLE kept(id INTEGER); BEGIN; CREATE TABLE staged(id INTEGER); {sql}; DROP TABLE kept; {sql}; ROLLBACK; {sql}");
        await Assert.That(results).IsEqualTo($"kept{suffix};staged{suffix}\nstaged{suffix}\nkept{suffix}");
    }

    /// <summary>An open transaction remains visible between separate executions in one editor.</summary>
    /// <param name="sql">Listing statement.</param>
    /// <param name="suffix">Desktop source column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables, "")]
    [Arguments(ShowAllTables, HubSource)]
    public async Task ListsOpenTransaction(string sql, string suffix)
    {
        await using var hub = new HubSession(HubName);
        await using var channel = hub.OpenChannel();
        _ = await ListingsAsync(channel, StageTable);
        await Assert.That(await ListingsAsync(channel, sql)).IsEqualTo($"staged{suffix}");
        _ = await ListingsAsync(channel, Rollback);
        await Assert.That(await ListingsAsync(channel, sql)).IsEmpty();
    }

    /// <summary>Temporary tables and escaped identifiers are read from engine metadata.</summary>
    /// <param name="sql">Listing statement.</param>
    /// <param name="suffix">Desktop source column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables, "")]
    [Arguments(ShowAllTables, HubSource)]
    public async Task ListsTemporaryAndQuotedNames(string sql, string suffix)
    {
        await using var hub = new HubSession(HubName);
        await using var channel = hub.OpenChannel();
        var results = await ListingsAsync(channel, $"CREATE TEMP TABLE temporary_rows(id INTEGER); CREATE TABLE \"a \"\"quoted\"\" table\"(id INTEGER); {sql}");
        await Assert.That(results).IsEqualTo($"a \"quoted\" table{suffix};temporary_rows{suffix}");
    }

    /// <summary>Each editor lists its own temporary tables and the shared persistent tables.</summary>
    /// <param name="sql">Listing statement.</param>
    /// <param name="suffix">Desktop source column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables, "")]
    [Arguments(ShowAllTables, HubSource)]
    public async Task ListsOnlyTemporaryTablesOfThisEditor(string sql, string suffix)
    {
        await using var hub = new HubSession(HubName);
        await using var first = hub.OpenChannel();
        await using var second = hub.OpenChannel();
        _ = await ListingsAsync(first, "CREATE TABLE shared(id INTEGER); CREATE TEMP TABLE first_temp(id INTEGER)");
        _ = await ListingsAsync(second, "CREATE TEMP TABLE second_temp(id INTEGER)");

        await Assert.That(await ListingsAsync(first, sql)).IsEqualTo($"first_temp{suffix};shared{suffix}");
        await Assert.That(await ListingsAsync(second, sql)).IsEqualTo($"second_temp{suffix};shared{suffix}");
        await using var third = hub.OpenChannel();
        await Assert.That(await ListingsAsync(third, sql)).IsEqualTo($"shared{suffix}");
    }

    /// <summary>File and database selections remain visible while engine tables change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsExternalSourcesDuringRollback()
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await using var channel = hub.OpenChannel();
        var before = await ListingsAsync(channel, ShowAllTables);
        _ = await ListingsAsync(channel, StageTable);
        await Assert.That(await ListingsAsync(channel, ShowTables)).IsEqualTo("customers;orders;regions;staged");
        await Assert.That(await ListingsAsync(channel, ShowAllTables)).IsEqualTo($"{before};staged{HubSource}");
        _ = await ListingsAsync(channel, Rollback);
        await Assert.That(await ListingsAsync(channel, ShowAllTables)).IsEqualTo(before);
    }

    /// <summary>A limited listing includes one extra row so callers can detect truncation.</summary>
    /// <param name="sql">Listing statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShowTables)]
    [Arguments(ShowAllTables)]
    public async Task LimitsMergedListing(string sql)
    {
        await using var sources = await HubSources.CreateAsync(Servers.Sqlite);
        await using var hub = await sources.CombineAsync();
        await using var channel = hub.OpenChannel();
        await Assert.That(await ChannelReader.CountAsync(channel, sql, 1)).IsEqualTo("2");
    }

    /// <summary>Internal attachments expose selected aliases without leaking their other relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HidesInternalAttachmentNames()
    {
        await using var source = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(source, "CREATE TABLE original(id INTEGER); CREATE TABLE hidden(id INTEGER)");
        await using var hub = new HubSession(HubName);
        await hub.SelectAsync([new(source, new(CatalogKind.Table, "original", "main"), "renamed")], CancellationToken.None);
        await using var channel = hub.OpenChannel();
        var expected = $"renamed|{source.Name}";
        await Assert.That(await ListingsAsync(channel, ShowAllTables)).IsEqualTo(expected);
        _ = await ListingsAsync(channel, StageTable);
        await Assert.That(await ListingsAsync(channel, ShowAllTables)).IsEqualTo($"{expected};staged{HubSource}");
        _ = await ListingsAsync(channel, Rollback);
        await Assert.That(await ListingsAsync(channel, ShowAllTables)).IsEqualTo(expected);
    }

    /// <summary>Reads listing results fully before the following statement runs.</summary>
    /// <param name="channel">The editor's channel.</param>
    /// <param name="sql">Script.</param>
    /// <returns>One line per query result.</returns>
    private static async Task<string> ListingsAsync(IQueryChannel channel, string sql)
    {
        var results = new List<string>();
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, CancellationToken.None))
        {
            if (result.Rows is { } rows)
            {
                results.Add(await SessionReader.TextAsync(rows.Rows));
            }
        }

        return string.Join('\n', results);
    }
}
