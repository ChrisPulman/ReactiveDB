// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies persisted variant aggregates across journal and checkpoint recovery.</summary>
public sealed class SqlVariantAggregateRecoveryTests
{
    /// <summary>Materialized object and array aggregates retain nested values and scalar types.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RecoversMaterializedAggregates()
    {
        using var root = new TransferRoot();
        var path = root.Combine("variant-aggregates.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE source (name VARCHAR, value VARIANT)", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE materialized (object_value VARIANT, array_value VARIANT)", token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO source VALUES ('nested', CAST(struct_pack(items := [1, NULL, 3]) AS VARIANT)), "
                + "('number', CAST(7 AS VARIANT)), ('text', CAST('7' AS VARIANT)), ('flag', CAST(true AS VARIANT))",
                token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO materialized SELECT VARIANT_GROUP_OBJECT(name, value), VARIANT_GROUP_ARRAY(value) FROM source",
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

    /// <summary>Checks aggregate contents, null semantics and retained scalar categories.</summary>
    /// <param name="database">Database containing the materialized aggregates.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        const int lastItem = 3;
        const int number = 7;
        const int aggregateCount = 4;
        const string query = "SELECT object_value, array_value FROM materialized";
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var expected = Variant.Create(new Dictionary<string, object?>
        {
            ["nested"] = new Dictionary<string, object?> { ["items"] = new object?[] { 1, null, lastItem } },
            ["number"] = number,
            ["text"] = "7",
            ["flag"] = true,
        });
        await Assert.That(rows[0]["object_value"]).IsEqualTo(expected);
        const string details = "SELECT variant_type(variant_extract(object_value, 'number')) AS number_type, "
            + "variant_type(variant_extract(object_value, 'text')) AS text_type, "
            + "variant_type(variant_extract(object_value, 'flag')) AS flag_type, "
            + "variant_exists(object_value, '$.nested.items[1]') AS embedded, "
            + "variant_exists(object_value, '$.absent') AS absent FROM materialized";
        var detailRows = await database.Current.QuerySql(details, CancellationToken.None).ToArrayAsync();
        await Assert.That(detailRows[0]["number_type"]).IsNotEqualTo(detailRows[0]["text_type"]);
        await Assert.That(detailRows[0]["flag_type"]).IsNotEqualTo(detailRows[0]["number_type"]);
        await Assert.That((bool)detailRows[0]["embedded"]!).IsTrue();
        await Assert.That((bool)detailRows[0]["absent"]!).IsFalse();
        var array = (Variant)rows[0]["array_value"]!;
        var values = (IReadOnlyList<object?>)array.Value!;
        await Assert.That(values.Count).IsEqualTo(aggregateCount);
        var actual = new List<Variant>();
        foreach (var value in values)
        {
            actual.Add(Variant.Create(value));
        }

        await Assert.That(actual).IsEquivalentTo(new[]
        {
            Variant.Create(new Dictionary<string, object?> { ["items"] = new object?[] { 1, null, lastItem } }),
            Variant.Create(number),
            Variant.Create("7"),
            Variant.Create(true),
        });
    }
}
