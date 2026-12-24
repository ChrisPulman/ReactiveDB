// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks repeated text columns in distinct projections and keys.</summary>
public sealed class SqlIntegerLaneTextRepeatTests
{
    /// <summary>Plan for an unfiltered direct text key.</summary>
    private const string Plan = "scan, distinct, projection";

    /// <summary>Checks that two aliases of the same nullable text column retain the same values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctRepeatedTextProjectionPreservesBothAliases()
    {
        var database = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT DISTINCT s AS x, s AS y FROM t",
            Plan);

        await Assert.That(actual).IsEqualTo("x=String:alpha;y=String:alpha;\nx=:;y=:;\nx=String:;y=String:;\nx=String:Alpha;y=String:Alpha;\n");
    }

    /// <summary>Checks that repeating an unprojected text key retains the first payload for each value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctOnRepeatedHiddenTextKeyKeepsFirstPayload()
    {
        var database = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT DISTINCT ON (s, s) a FROM t",
            Plan);

        await Assert.That(actual).IsEqualTo("a=Int32:1;\na=Int32:2;\na=Int32:4;\na=Int32:5;\n");
    }

    /// <summary>Checks that wildcard projection preserves the text key when it is repeated in DISTINCT ON.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctOnRepeatedTextKeyProjectsWildcard()
    {
        var database = await CreateAsync();
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            "SELECT DISTINCT ON (s, s) * FROM t",
            Plan);

        const string expected =
            "a=Int32:1;b=:;d=:;k=:;g=:;n=:;s=String:alpha;\n"
            + "a=Int32:2;b=:;d=:;k=:;g=:;n=:;s=:;\n"
            + "a=Int32:4;b=:;d=:;k=:;g=:;n=:;s=String:;\n"
            + "a=Int32:5;b=:;d=:;k=:;g=:;n=:;s=String:Alpha;\n";
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Creates interleaved duplicate, null, empty and case-distinct text keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = await SqlVectorizedFixture.CreateAsync(0);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, NULL, NULL, NULL, NULL, NULL, 'alpha'), "
            + "(2, NULL, NULL, NULL, NULL, NULL, NULL), (3, NULL, NULL, NULL, NULL, NULL, 'alpha'), "
            + "(4, NULL, NULL, NULL, NULL, NULL, ''), (5, NULL, NULL, NULL, NULL, NULL, 'Alpha'), "
            + "(6, NULL, NULL, NULL, NULL, NULL, NULL), (7, NULL, NULL, NULL, NULL, NULL, '')",
            CancellationToken.None);
        return database;
    }
}
