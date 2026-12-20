// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the grammar for COPY input path lists.</summary>
public sealed class SqlCopyListGrammarTests
{
    /// <summary>Rejects malformed lists, nonliteral members, and lists in invalid COPY positions.</summary>
    /// <param name="sql">Invalid COPY statement.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("COPY t FROM []")]
    [Arguments("COPY t FROM ['a.csv',]")]
    [Arguments("COPY t FROM [, 'a.csv']")]
    [Arguments("COPY t FROM ['a.csv' 'b.csv']")]
    [Arguments("COPY t FROM ['a.csv',, 'b.csv']")]
    [Arguments("COPY t FROM ['a.csv'")]
    [Arguments("COPY t FROM ['a.csv', 1]")]
    [Arguments("COPY t FROM [path]")]
    [Arguments("COPY t TO ['a.csv']")]
    [Arguments("COPY (SELECT 1 AS id) FROM ['a.csv']")]
    public async Task RejectsInvalidPathLists(string sql)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>A single quoted path in a list loads the same data as a scalar path.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LoadsOneItemList()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("it's.csv"), "id\n42\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER)");

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['it''s.csv'] (HEADER true)")).IsEqualTo(1L);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t"))
            .IsEquivalentTo(["id=Int32:42;"]);
    }
}
