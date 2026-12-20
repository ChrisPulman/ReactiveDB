// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit lists of CSV inputs for SQL COPY FROM.</summary>
public sealed class SqlCopyListCsvTests
{
    /// <summary>Explicit paths retain their order and repeated paths are read again.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsExplicitPathsInOrderIncludingRepeats()
    {
        const long expectedRows = 4;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("first.csv"), "label\nfirst-a\nfirst-b\n");
        await File.WriteAllTextAsync(root.Combine("second.csv"), "label\nsecond\n");
        _ = await root.ExecuteAsync("CREATE SEQUENCE ids START 1");
        _ = await root.ExecuteAsync("CREATE TABLE t (id BIGINT DEFAULT nextval('ids'), label VARCHAR)");

        await Assert.That(await root.ExecuteAsync("COPY t (label) FROM ['second.csv', 'first.csv', 'second.csv'] (HEADER true)")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id, label FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int64:1;label=String:second;", "id=Int64:2;label=String:first-a;", "id=Int64:3;label=String:first-b;", "id=Int64:4;label=String:second;"]);
    }

    /// <summary>SQL-escaped apostrophes and commas remain part of each filename.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsQuotedAndCommaContainingPaths()
    {
        const long expectedRows = 2;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("it's,one.csv"), "id\n1\n");
        await File.WriteAllTextAsync(root.Combine("two,parts.csv"), "id\n2\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['it''s,one.csv', 'two,parts.csv'] (HEADER true)")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;"]);
    }

    /// <summary>Each file has its own header and values map through the requested target columns.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AppliesColumnMappingAndSkipsEveryHeader()
    {
        const long expectedRows = 2;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "value,id\nalpha,10\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "value,id\nbeta,20\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, value VARCHAR, note VARCHAR DEFAULT 'fallback')");

        await Assert.That(await root.ExecuteAsync("COPY t (value, id) FROM ['a.csv', 'b.csv'] (HEADER true)")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:10;value=String:alpha;note=String:fallback;", "id=Int32:20;value=String:beta;note=String:fallback;"]);
    }
}
