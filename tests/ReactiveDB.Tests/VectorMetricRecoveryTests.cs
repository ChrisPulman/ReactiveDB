// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extended numeric list metrics across journal and checkpoint recovery.</summary>
public sealed class VectorMetricRecoveryTests
{
    /// <summary>Euclidean norm of the fixture vector.</summary>
    private const double Norm = 5;

    /// <summary>Squared norm and self inner product.</summary>
    private const double SquaredNorm = 25;

    /// <summary>Expected fixture row count.</summary>
    private const int RowCount = 3;

    /// <summary>Distance output column.</summary>
    private const string Distance = "distance";

    /// <summary>Inner product output column.</summary>
    private const string Product = "product";

    /// <summary>Persists extended list carriers and retains double metric results after each recovery.</summary>
    /// <param name="type">Extended numeric element type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIGNUM")]
    [Arguments("UHUGEINT")]
    [Arguments("HUGEINT")]
    public async Task MetricsSurviveJournalAndCheckpoint(string type)
    {
        using var root = new TransferRoot();
        var path = root.Combine("vector-metrics.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE vectors(id INTEGER, a {type}[], b {type}[])", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO vectors VALUES (1,[3,4],[0,0]),(2,[3,4],[3,4]),(3,NULL,[0,0])", CancellationToken.None);
            await CheckAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await CheckAsync(replayed.Current);
            await replayed.CheckpointAsync(CancellationToken.None);
        }

        await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await CheckAsync(recovered.Current);
    }

    /// <summary>Checks independent metric values and strict null propagation.</summary>
    /// <param name="snapshot">Recovered or live catalog.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot)
    {
        const string sql = "SELECT list_distance(a,b) AS distance, list_inner_product(a,b) AS product FROM vectors ORDER BY id";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Distance]).IsEqualTo(Norm);
        await Assert.That(rows[0][Product]).IsEqualTo(0D);
        await Assert.That(rows[1][Distance]).IsEqualTo(0D);
        await Assert.That(rows[1][Product]).IsEqualTo(SquaredNorm);
        await Assert.That(rows[2][Distance]).IsNull();
        await Assert.That(rows[2][Product]).IsNull();
    }
}
