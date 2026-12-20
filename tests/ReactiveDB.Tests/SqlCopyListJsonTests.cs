// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies COPY FROM lists of JSON files.</summary>
public sealed class SqlCopyListJsonTests
{
    /// <summary>Arrays, newline-delimited records, empty files and missing fields retain their JSON semantics across a list.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadsArraysAndLinesAcrossFiles()
    {
        const long expectedRows = 6;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("array.json"), "[{\"id\":1,\"doc\":{\"a\":[1,2]}},{\"ID\":2}]");
        await File.WriteAllTextAsync(root.Combine("empty.json"), "[]");
        await File.WriteAllTextAsync(root.Combine("blank.json"), string.Empty);
        await File.WriteAllTextAsync(root.Combine("lines.json"), "{\"id\":3,\"doc\":\"third\"}\n{\"id\":4}\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, doc VARCHAR)");

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['array.json', 'empty.json', 'blank.json', 'lines.json', 'array.json']")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;doc=String:{\"a\":[1,2]};", "id=Int32:1;doc=String:{\"a\":[1,2]};", "id=Int32:2;doc=null;", "id=Int32:2;doc=null;",
                "id=Int32:3;doc=String:third;", "id=Int32:4;doc=null;"]);
    }

    /// <summary>A malformed later record rolls back rows from every preceding file.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MalformedLaterFileRollsBackAllRows()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("first.json"), "[{\"id\":2},{\"id\":3}]");
        await File.WriteAllTextAsync(root.Combine("later.json"), "{\"id\":4}\n{\"id\":\n");
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)");
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (1)");
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM ['first.json', 'later.json']")).Throws<System.Text.Json.JsonException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t")).IsEquivalentTo(["id=Int32:1;"]);
    }
}
