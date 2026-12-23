// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks COPY CSV round trips with independent escape, quote and delimiter settings.</summary>
public sealed class CsvEscapeCopyTests
{
    /// <summary>Escaped multiline input text.</summary>
    private const string Text = "a;|b|!\nline";

    /// <summary>Custom CSV dialect shared by export and import.</summary>
    private const string Options = "(FORMAT CSV, HEADER true, DELIMITER ';', QUOTE '|', ESCAPE '!', NULL 'NA')";

    /// <summary>Exported filename.</summary>
    private const string Filename = "escaped.csv";

    /// <summary>Projected text field.</summary>
    private const string ValueColumn = "v";

    /// <summary>Number of exported rows.</summary>
    private const int RowCount = 3;

    /// <summary>Persists custom escaping and restores multiline text, nulls and literal null markers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CustomDialectPersistsAndRoundTrips()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE source(id INTEGER,v VARCHAR)");
        _ = await root.ExecuteAsync($"INSERT INTO source VALUES (1,'{Text}'),(2,NULL),(3,'NA')");
        var count = await root.ExecuteAsync($"COPY (SELECT id,v FROM source ORDER BY id) TO 'escaped.csv' {Options}");
        await Assert.That(count).IsEqualTo((long)RowCount);
        var persisted = await File.ReadAllTextAsync(root.Combine(Filename));
        await Assert.That(persisted.Contains("id;v", StringComparison.Ordinal)).IsTrue();
        await Assert.That(persisted.Contains("1;|a;!|b!|!!\nline|", StringComparison.Ordinal)).IsTrue();
        await Assert.That(persisted.Contains("2;NA", StringComparison.Ordinal)).IsTrue();
        await Assert.That(persisted.Contains("3;|NA|", StringComparison.Ordinal)).IsTrue();
        _ = await root.ExecuteAsync("CREATE TABLE restored(id INTEGER,v VARCHAR)");
        await Assert.That(await root.ExecuteAsync($"COPY restored FROM 'escaped.csv' {Options}")).IsEqualTo((long)RowCount);
        var rows = await root.Database.Current.QuerySql("SELECT id,v FROM restored ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(Text);
        await Assert.That(rows[1][ValueColumn]).IsNull();
        await Assert.That(rows[2][ValueColumn]).IsEqualTo("NA");
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([root.Combine(Filename)]);
    }
}
