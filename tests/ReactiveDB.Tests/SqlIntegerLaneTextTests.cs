// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct text values across SQL execution modes.</summary>
public sealed class SqlIntegerLaneTextTests
{
    /// <summary>The expected lowering for a direct distinct projection.</summary>
    private const string DistinctProjection = "scan, distinct, projection";

    /// <summary>Verifies ordinal distinctness for nullable TEXT and VARCHAR values across scan batches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctTextValuesMatchAllExecutionModes()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (text_value TEXT, varchar_value VARCHAR)", CancellationToken.None);
        const string Values = "CASE WHEN i % 9 = 0 THEN NULL WHEN i % 9 = 1 THEN '' "
            + "WHEN i % 9 = 2 THEN 'A' WHEN i % 9 = 3 THEN 'a' "
            + "WHEN i % 9 = 4 THEN 'é' WHEN i % 9 = 5 THEN 'e\u0301' "
            + "WHEN i % 9 = 6 THEN '漢' WHEN i % 9 = 7 THEN '😀' ELSE 'a ' END";
        _ = await database.ExecuteSqlAsync($"INSERT INTO t SELECT {Values} AS text_value, {Values} AS varchar_value FROM range(5000) r(i)", CancellationToken.None);

        foreach (var column in new[] { "text_value", "varchar_value" })
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT DISTINCT {column} FROM t", DistinctProjection);
            string[] expected =
            [
                $"{column}=:;",
                $"{column}=String:;",
                $"{column}=String:A;",
                $"{column}=String:a;",
                $"{column}=String:é;",
                $"{column}=String:e\u0301;",
                $"{column}=String:漢;",
                $"{column}=String:😀;",
                $"{column}=String:a ;",
            ];
            await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(expected);
        }
    }
}
