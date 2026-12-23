// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks durable CASE-produced tagged union declarations and values.</summary>
public sealed class TaggedPersistenceTests
{
    /// <summary>Number of CASE result rows.</summary>
    private const int RowCount = 4;

    /// <summary>Field count and third row index.</summary>
    private const int Pair = 2;

    /// <summary>Fourth row index.</summary>
    private const int Last = 3;

    /// <summary>Numeric value stored in the first union member.</summary>
    private const int Number = 7;

    /// <summary>CASE output column.</summary>
    private const string Choice = "choice";

    /// <summary>Tag output column.</summary>
    private const string Tag = "tag";

    /// <summary>Numeric member output column.</summary>
    private const string IntegerMember = "integer_member";

    /// <summary>Text member output column.</summary>
    private const string TextMember = "text_member";

    /// <summary>Null union indicator.</summary>
    private const string Missing = "missing";

    /// <summary>Persists inferred tagged CASE results through journal replay and a checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaseUnionCtasSurvivesReopen()
    {
        using var root = new TransferRoot();
        var path = root.Combine("tagged-case.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1), (2), (3), (4)", token);
            _ = await database.ExecuteSqlAsync(
                "CREATE TABLE saved AS SELECT id, CASE WHEN id = 1 THEN union_value(i := 7) "
                + "WHEN id = 2 THEN union_value(s := 'hello') WHEN id = 3 THEN union_value(s := CAST(NULL AS VARCHAR)) "
                + "ELSE NULL END AS choice FROM source",
                token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks the persisted declaration and both active and inactive member projections.</summary>
    /// <param name="database">Database file to inspect.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        var schema = await database.Current.QuerySql("DESCRIBE saved", token).ToArrayAsync();
        await Assert.That(schema.Length).IsEqualTo(Pair);
        await Assert.That(schema[1]["column_name"]).IsEqualTo(Choice);
        await Assert.That(schema[1]["column_type"]).IsEqualTo("UNION(i INTEGER, s VARCHAR)");
        const string sql = "SELECT id, choice IS NULL AS missing, union_tag(choice) AS tag, "
            + "union_extract(choice, 'i') AS integer_member, union_extract(choice, 's') AS text_member FROM saved ORDER BY id";
        var rows = await database.Current.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That((bool)rows[0][Missing]!).IsFalse();
        await Assert.That(rows[0][Tag]).IsEqualTo("i");
        await Assert.That(rows[0][IntegerMember]).IsEqualTo(Number);
        await Assert.That(rows[0][TextMember]).IsNull();
        await Assert.That((bool)rows[1][Missing]!).IsFalse();
        await Assert.That(rows[1][Tag]).IsEqualTo("s");
        await Assert.That(rows[1][IntegerMember]).IsNull();
        await Assert.That(rows[1][TextMember]).IsEqualTo("hello");
        await Assert.That((bool)rows[Pair][Missing]!).IsFalse();
        await Assert.That(rows[Pair][Tag]).IsEqualTo("s");
        await Assert.That(rows[Pair][IntegerMember]).IsNull();
        await Assert.That(rows[Pair][TextMember]).IsNull();
        await Assert.That((bool)rows[Last][Missing]!).IsTrue();
        await Assert.That(rows[Last][Tag]).IsNull();
        await Assert.That(rows[Last][IntegerMember]).IsNull();
        await Assert.That(rows[Last][TextMember]).IsNull();
    }
}
