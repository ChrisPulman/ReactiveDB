// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Combines null, empty and populated nested values in durable acceptance fixtures.</summary>
public sealed class NestedCombinedRecoveryTests
{
    /// <summary>Preserves typed null lists, empty lists and null children together through both recovery paths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CombinedListAndStructRecovery()
    {
        using var root = new TransferRoot();
        var path = root.Combine("combined-lists.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, values_list BIGINT[], payload STRUCT(missing BIGINT[], empty_list BIGINT[], null_child BIGINT[]))", token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO t VALUES (1, CAST([1,NULL] AS BIGINT[]), struct_pack(missing := NULL, empty_list := [], null_child := [NULL])), "
                + "(2, NULL, NULL), (3, [], NULL)", token);
            await VerifyListsAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyListsAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyListsAsync(restored);
    }

    /// <summary>Restores case-normalized tags inside nested tuple lists, retaining null unions and active nulls.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NestedTupleUnionListRecovery()
    {
        using var root = new TransferRoot();
        var path = root.Combine("combined-tagged.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(
                "CREATE TABLE t (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR), "
                + "nested TUPLE(TUPLE(INTEGER, VARCHAR), UNION(i INTEGER, s VARCHAR))[])", token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO t VALUES (1, ROW(1,'a'), union_value(S := 'a'), "
                + "[ROW(ROW(1,'a'),union_value(S := 'a')), ROW(ROW(2,NULL),NULL), ROW(NULL,union_value(S := NULL)), NULL]), "
                + "(2, NULL, NULL, []), (3, NULL, union_value(S := NULL), NULL)", token);
            await VerifyTaggedAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyTaggedAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyTaggedAsync(restored);
    }

    /// <summary>Checks each list value and its retained child declaration.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyListsAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        var rows = await database.Current.QuerySql("SELECT values_list, payload FROM t ORDER BY id", token).ToArrayAsync();
        const string listName = "values_list";
        const int rowCount = 3;
        const int pairCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        var populated = rows[0];
        var list = (IReadOnlyList<object?>)populated[listName]!;
        await Assert.That(list.Count).IsEqualTo(pairCount);
        await Assert.That(list[0]).IsEqualTo(1L);
        await Assert.That(list[1]).IsNull();
        await Assert.That(rows[1][listName]).IsNull();
        await Assert.That((IReadOnlyList<object?>)rows[pairCount][listName]!).IsEmpty();
        var payload = (IReadOnlyDictionary<string, object?>)populated["payload"]!;
        await Assert.That(payload["missing"]).IsNull();
        await Assert.That((IReadOnlyList<object?>)payload["empty_list"]!).IsEmpty();
        var nullChild = (IReadOnlyList<object?>)payload["null_child"]!;
        await Assert.That(nullChild.Count).IsEqualTo(1);
        await Assert.That(nullChild[0]).IsNull();
        var descriptor = await database.Current.QuerySql("SELECT typeof(values_list) AS declaration FROM t WHERE payload IS NOT NULL", token).SingleAsync();
        await Assert.That(descriptor["declaration"]).IsEqualTo("BIGINT[]");
        var sequence = await database.Current.QuerySql("SELECT range(1,5,2) = [1,3] AND generate_series(1,5,2) = [1,3,5] AS ok", token).SingleAsync();
        await Assert.That((bool)sequence["ok"]!).IsTrue();
    }

    /// <summary>Checks every tuple position, union payload and null distinction through SQL.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyTaggedAsync(DatabaseFile database)
    {
        const string sql = "SELECT pair[1] = 1 AND pair[2] = 'a' AND union_tag(choice) = 's' AND union_extract(choice,'s') = 'a' "
            + "AND nested[1][1][1] = 1 AND nested[1][1][2] = 'a' AND union_tag(nested[1][2]) = 's' "
            + "AND union_extract(nested[1][2],'s') = 'a' AND nested[2][1][1] = 2 AND nested[2][1][2] IS NULL "
            + "AND nested[2][2] IS NULL AND nested[3][1] IS NULL AND nested[3][2] IS NOT NULL "
            + "AND union_tag(nested[3][2]) = 's' AND union_extract(nested[3][2],'s') IS NULL "
            + "AND nested[4] IS NULL AND len(nested) = 4 AS ok FROM t WHERE id = 1";
        var token = CancellationToken.None;
        var row = await database.Current.QuerySql(sql, token).SingleAsync();
        await Assert.That((bool)row["ok"]!).IsTrue();
        var nullUnion = await database.Current.QuerySql("SELECT choice IS NULL AND union_tag(choice) IS NULL AND len(nested) = 0 AS ok FROM t WHERE id = 2", token).SingleAsync();
        await Assert.That((bool)nullUnion["ok"]!).IsTrue();
        var activeNull = await database.Current.QuerySql(
            "SELECT choice IS NOT NULL AND union_tag(choice) = 's' AND union_extract(choice,'s') IS NULL AND nested IS NULL AS ok FROM t WHERE id = 3",
            token).SingleAsync();
        await Assert.That((bool)activeNull["ok"]!).IsTrue();
    }
}
