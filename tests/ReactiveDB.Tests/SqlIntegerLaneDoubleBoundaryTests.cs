// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable double DISTINCT ON keys at scan batch boundaries.</summary>
public sealed class SqlIntegerLaneDoubleBoundaryTests
{
    /// <summary>The lowered operators for the distinct projection.</summary>
    private const string DistinctProjection = "scan, distinct, projection";

    /// <summary>The source table with nullable double keys and integer payloads.</summary>
    private const string Schema = "CREATE TABLE double_boundary (k DOUBLE, payload INTEGER)";

    /// <summary>Duplicates both keys while changing from null to a value at 2048 and back at 4096.</summary>
    private const string Data = "INSERT INTO double_boundary SELECT CASE WHEN i = 1 OR i = 2047 OR i = 4096 THEN NULL ELSE 1.5 END, i FROM range(4098) r(i)";

    /// <summary>The query keeps the first payload for each double key.</summary>
    private const string Query = "SELECT DISTINCT ON (k) k, payload FROM double_boundary";

    /// <summary>The first occurrences of the non-null and null keys, in source order.</summary>
    private const string Expected = "k=Double:1.5;payload=Int32:0;\nk=:;payload=Int32:1;\n";

    /// <summary>Checks duplicate keys and first-row retention across both boundary transitions.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task NullAndNonNullDoubleKeysAcrossBatchesKeepFirstPayload()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Data, CancellationToken.None);

        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query, DistinctProjection);

        await Assert.That(actual).IsEqualTo(Expected);
    }
}
