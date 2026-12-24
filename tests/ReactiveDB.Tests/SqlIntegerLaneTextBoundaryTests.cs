// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text DISTINCT ON keys across scan batch boundaries.</summary>
public sealed class SqlIntegerLaneTextBoundaryTests
{
    /// <summary>Checks that a null in the first slot of a new batch does not reuse the preceding text key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task NullTextKeyAtBatchBoundaryKeepsFirstPayload()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE text_boundary (k VARCHAR, payload INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO text_boundary SELECT CASE WHEN i = 2048 OR i = 2050 THEN NULL ELSE 'same' END, i FROM range(2052) r(i)",
            CancellationToken.None);

        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT DISTINCT ON (k) k, payload FROM text_boundary",
            "scan, distinct, projection");

        await Assert.That(actual).IsEqualTo("k=String:same;payload=Int32:0;\nk=:;payload=Int32:2048;\n");
    }
}
