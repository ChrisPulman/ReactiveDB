// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks null filtering and escaped LIKE patterns against SQLite.</summary>
public sealed class LiveRealNullLikeTests
{
    /// <summary>Shared fixture table.</summary>
    private const string Table = "items";

    /// <summary>SQLite main schema.</summary>
    private const string Schema = "main";

    /// <summary>Identifier column.</summary>
    private const string Id = "id";

    /// <summary>Text column.</summary>
    private const string Text = "label";

    /// <summary>Number of non-null values, including the empty string.</summary>
    private const int NonNullCount = 7;

    /// <summary>Identifier of the empty-string row.</summary>
    private const long EmptyId = 8;

    /// <summary>Live scan equality and inequality on null distinguish null from empty text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructuredNullFilters()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await PopulateAsync(anchor);
        var database = LiveRealFixture.Database(anchor);
        var missing = new RelationalScan { Filters = [new(Text, RelationalComparison.Equal, null)], OrderBy = [new(Id, false)] };
        var present = new RelationalScan { Filters = [new(Text, RelationalComparison.NotEqual, DBNull.Value)], OrderBy = [new(Id, false)] };
        var nullRows = await SqliteLive.ScanAsync(database, Table, Schema, missing, CancellationToken.None).ToArrayAsync();
        await Assert.That(nullRows.Length).IsEqualTo(1);
        await Assert.That(nullRows[0][Id]).IsEqualTo(1L);
        await Assert.That(nullRows[0][Text]).IsNull();
        var nonNullRows = await SqliteLive.ScanAsync(database, Table, Schema, present, CancellationToken.None).ToArrayAsync();
        await Assert.That(nonNullRows.Length).IsEqualTo(NonNullCount);
        await Assert.That(nonNullRows[^1][Id]).IsEqualTo(EmptyId);
        await Assert.That(nonNullRows[^1][Text]).IsEqualTo(string.Empty);
    }

    /// <summary>Parameterized patterns escape percent, underscore and the escape marker itself.</summary>
    /// <param name="pattern">Bound SQLite LIKE pattern.</param>
    /// <param name="negated">Whether to use NOT LIKE.</param>
    /// <param name="expected">Expected matching identifiers in order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a!%b", false, "2,5")]
    [Arguments("a!_b", false, "3")]
    [Arguments("a!!b", false, "6")]
    [Arguments("a!%b", true, "3,4,6,7,8")]
    public async Task EscapedPatternsAndNulls(string pattern, bool negated, string expected)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await PopulateAsync(anchor);
        var database = LiveRealFixture.Database(anchor);
        var parameters = new Dictionary<string, object?> { ["@pattern"] = pattern };
        var stream = negated
            ? database.QueryAsync(static command => command.CommandText = "SELECT id, label FROM items WHERE label NOT LIKE @pattern ESCAPE '!' ORDER BY id", parameters, CancellationToken.None)
            : database.QueryAsync(static command => command.CommandText = "SELECT id, label FROM items WHERE label LIKE @pattern ESCAPE '!' ORDER BY id", parameters, CancellationToken.None);
        var rows = await stream.ToArrayAsync();
        var ids = new List<long>(rows.Length);
        foreach (var row in rows)
        {
            ids.Add((long)row[Id]!);
            await Assert.That(row[Text]).IsNotNull();
        }

        await Assert.That(string.Join(",", ids)).IsEqualTo(expected);
    }

    /// <summary>Populates a shared in-memory database with nulls and wildcard characters.</summary>
    /// <param name="anchor">Open fixture connection.</param>
    /// <returns>Setup completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task PopulateAsync(SqliteConnection anchor) => LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
        "CREATE TABLE items(id INTEGER PRIMARY KEY, label TEXT); "
        + "INSERT INTO items VALUES (1,NULL),(2,'a%b'),(3,'a_b'),(4,'axb'),(5,'A%B'),(6,'a!b'),(7,'a%zz'),(8,'')");
}
