// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks DML-14: a late merge failure leaves tables, indexes and observers unchanged.</summary>
public sealed class SqlMergeFailureTests
{
    /// <summary>Quantities before and after the staged actions.</summary>
    private static readonly string[] _quantities = ["10", "20", "25", "40", "50"];

    /// <summary>Fails while inserting, after a delete and an update have been staged.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ThirdActionFailureRestoresTableAndIndex() => WithPathAsync(static async path =>
    {
        const string merge = "MERGE INTO t USING s ON t.id = s.id WHEN MATCHED AND s.qty = 0 THEN DELETE "
            + "WHEN MATCHED THEN UPDATE SET qty = t.qty + s.qty WHEN NOT MATCHED THEN INSERT (id, qty) VALUES (s.id, s.qty)";
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteBatchAsync(
                "CREATE TABLE t (id INTEGER PRIMARY KEY, qty INTEGER CHECK (qty >= 0)); CREATE INDEX by_qty ON t(qty); CREATE TABLE s (id INTEGER, qty INTEGER); "
                    + "INSERT INTO t VALUES (1,10),(2,20),(4,40); INSERT INTO s VALUES (1,0),(2,5),(3,-1)",
                token);
            var before = file.Current;
            await using var watch = file.WatchAsync(token).GetAsyncEnumerator();
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
            var pending = watch.MoveNextAsync().AsTask();
            var error = await Assert.That(async () => await file.ExecuteSqlAsync(merge, token)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("CHECK");
            await Assert.That(file.Current).IsSameReferenceAs(before);
            await Assert.That(pending.IsCompleted).IsFalse();
            await AssertLookupsAsync(file, "10=1;20=2;25=;40=4;50=");
            _ = await file.ExecuteSqlAsync("INSERT INTO t VALUES (5,50)", token);
            await Assert.That(await pending).IsTrue();
            await Assert.That(watch.Current.Version).IsEqualTo(before.Version + 1);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertLookupsAsync(reopened, "10=1;20=2;25=;40=4;50=5");
        await Assert.That(await SqlCriterionRows.ReadAsync(reopened.Current, "SELECT id, qty FROM t ORDER BY id")).IsEqualTo("1|10;2|20;4|40;5|50");
    });

    /// <summary>Compares indexed equality lookups for old, staged and later quantities.</summary>
    /// <param name="file">Open file.</param>
    /// <param name="expected">Quantity and matching identifier pairs.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertLookupsAsync(DatabaseFile file, string expected)
    {
        var actual = new List<string>(_quantities.Length);
        foreach (var quantity in _quantities)
        {
            var id = await SqlCriterionRows.ReadAsync(file.Current, $"SELECT id FROM t WHERE qty = {quantity}");
            actual.Add($"{quantity}={id}");
        }

        await Assert.That(string.Join(';', actual)).IsEqualTo(expected);
    }
}
