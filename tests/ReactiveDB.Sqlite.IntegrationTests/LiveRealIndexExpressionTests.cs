// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks expression and partial index catalogs against an actual in-memory SQLite provider.</summary>
public sealed class LiveRealIndexExpressionTests
{
    /// <summary>Catalog object name alias.</summary>
    private const string Name = "name";

    /// <summary>Partial expression index name.</summary>
    private const string ExpressionIndex = "ix_expression";

    /// <summary>Schema containing the fixture.</summary>
    private const string Schema = "main";

    /// <summary>Provider column alias for a physical column ordinal.</summary>
    private const string ColumnId = "cid";

    /// <summary>Provider alias distinguishing key columns from auxiliary columns.</summary>
    private const string Key = "key";

    /// <summary>Expression column marker.</summary>
    private const long ExpressionId = -2;

    /// <summary>Score column ordinal.</summary>
    private const long ScoreId = 2;

    /// <summary>Index catalogs preserve expression markers, key order, descending flags and partial/unique flags.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionAndPartialIndexMetadataMatchesProvider()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE records(id INTEGER PRIMARY KEY,name TEXT,score INTEGER,active INTEGER);"
            + "CREATE INDEX ix_expression ON records(lower(name) DESC,score ASC) WHERE active=1;"
            + "CREATE UNIQUE INDEX ix_unique ON records(name);");
        var indexes = await SqliteLive.IndexesAsync(database, "records", Schema, CancellationToken.None).ToArrayAsync();
        const int indexCount = 2;
        await Assert.That(indexes.Length).IsEqualTo(indexCount);
        var partialFound = false;
        var uniqueFound = false;
        foreach (var index in indexes)
        {
            if (Equals(index[Name], ExpressionIndex))
            {
                partialFound = true;
                await Assert.That(Number(index, "partial")).IsEqualTo(1L);
                await Assert.That(Number(index, "unique")).IsEqualTo(0L);
            }
            else if (Equals(index[Name], "ix_unique"))
            {
                uniqueFound = true;
                await Assert.That(Number(index, "partial")).IsEqualTo(0L);
                await Assert.That(Number(index, "unique")).IsEqualTo(1L);
            }
        }

        await Assert.That(partialFound).IsTrue();
        await Assert.That(uniqueFound).IsTrue();
        var columns = await SqliteLive.IndexColumnsAsync(database, ExpressionIndex, Schema, CancellationToken.None).ToArrayAsync();
        const int columnCount = 3;
        await Assert.That(columns.Length).IsEqualTo(columnCount);
        await Assert.That(Number(columns[0], ColumnId)).IsEqualTo(ExpressionId);
        await Assert.That(columns[0][Name]).IsNull();
        await Assert.That(Number(columns[0], "desc")).IsEqualTo(1L);
        await Assert.That(Number(columns[0], Key)).IsEqualTo(1L);
        await Assert.That(Number(columns[1], ColumnId)).IsEqualTo(ScoreId);
        await Assert.That(columns[1][Name]).IsEqualTo("score");
        await Assert.That(Number(columns[1], "desc")).IsEqualTo(0L);
        await Assert.That(Number(columns[1], Key)).IsEqualTo(1L);
        await Assert.That(Number(columns[^1], ColumnId)).IsEqualTo(-1L);
        await Assert.That(Number(columns[^1], Key)).IsEqualTo(0L);
    }

    /// <summary>Reads SQLite's integer metadata without depending on a boxed integer width.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="key">Catalog alias.</param>
    /// <returns>Integer catalog value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Number(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToInt64(row[key], CultureInfo.InvariantCulture);
}
