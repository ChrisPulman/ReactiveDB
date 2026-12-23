// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named JSON COPY columns with typed nested destinations.</summary>
public sealed class CopyNestedColumnsTests
{
    /// <summary>Input filename shared by the fixtures.</summary>
    private const string Input = "nested.json";

    /// <summary>Honors explicit column order and defaults while preserving raw object text.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplicitColumnsPreserveNestedTypesAndDefaults()
    {
        using var root = new TransferRoot();
        const string json = """[{"id":1,"items":[2,null],"meta":{"n":3,"label":"three"},"raw":{"nested":[4,null]}}]""";
        await File.WriteAllTextAsync(root.Combine(Input), json, CancellationToken.None);
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, items INTEGER[], meta STRUCT(n INTEGER, label VARCHAR), raw VARCHAR, omitted INTEGER DEFAULT 7)");
        await Assert.That(await root.ExecuteAsync($"COPY t (raw, meta, items, id) FROM '{Input}'")).IsEqualTo(1L);
        const string sql = "SELECT id, items[1] AS item, items[2] AS missing, meta.n AS n, meta.label AS label, raw, omitted FROM t";
        var row = await root.Database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int item = 2;
        const int nested = 3;
        const int defaultValue = 7;
        await Assert.That(row["id"]).IsEqualTo(1);
        await Assert.That(row["item"]).IsEqualTo(item);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["n"]).IsEqualTo(nested);
        await Assert.That(row["label"]).IsEqualTo("three");
        await Assert.That(row["raw"]).IsEqualTo("""{"nested":[4,null]}""");
        await Assert.That(row["omitted"]).IsEqualTo(defaultValue);
    }

    /// <summary>Uses the last case-insensitive top-level property for nested and scalar columns.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LastCaseInsensitivePropertyWins()
    {
        using var root = new TransferRoot();
        const string json = """[{"id":1,"ID":2,"items":[1],"ITEMS":[7,null],"meta":{"n":1},"META":{"n":9}}]""";
        await File.WriteAllTextAsync(root.Combine(Input), json, CancellationToken.None);
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, items INTEGER[], meta STRUCT(n INTEGER))");
        _ = await root.ExecuteAsync($"COPY t FROM '{Input}'");
        var row = await root.Database.Current.QuerySql("SELECT id, items[1] AS item, items[2] AS missing, meta.n AS n FROM t", CancellationToken.None).SingleAsync();
        const int id = 2;
        const int item = 7;
        const int nested = 9;
        await Assert.That(row["id"]).IsEqualTo(id);
        await Assert.That(row["item"]).IsEqualTo(item);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["n"]).IsEqualTo(nested);
    }
}
