// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises integer set operations through public SQL table and query APIs.</summary>
public sealed class SqlIntegerSetIntegrationTests
{
    /// <summary>The second non-null input value.</summary>
    private const int Two = 2;

    /// <summary>The value present only in the left input.</summary>
    private const int Three = 3;

    /// <summary>The combined multiplicity of shared input values.</summary>
    private const int Five = 5;

    /// <summary>Checks duplicate and null equality while retaining the renamed left column.</summary>
    /// <param name="operation">The SQL set operation.</param>
    /// <param name="ones">Expected occurrences of one.</param>
    /// <param name="nulls">Expected occurrences of null.</param>
    /// <param name="twos">Expected occurrences of two.</param>
    /// <param name="threes">Expected occurrences of three.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1, 1, 1, 1)]
    [Arguments("UNION ALL", Five, Five, Two, 1)]
    [Arguments("INTERSECT", 1, 1, 0, 0)]
    [Arguments("INTERSECT ALL", Two, Two, 0, 0)]
    [Arguments("EXCEPT", 0, 0, 0, 1)]
    [Arguments("EXCEPT ALL", 1, 1, 0, 1)]
    public async Task IntegerTablesPreserveMultiplicityNullsAndLeftName(string operation, int ones, int nulls, int twos, int threes)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE left_values (value INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE right_values (other INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO left_values VALUES (1), (1), (1), (NULL), (NULL), (NULL), (3)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO right_values VALUES (1), (1), (NULL), (NULL), (2), (2)", CancellationToken.None);

        var rows = await database.Current.QuerySql(
            $"SELECT value AS result FROM left_values {operation} SELECT other AS ignored FROM right_values",
            CancellationToken.None).ToArrayAsync();
        var actualOnes = 0;
        var actualNulls = 0;
        var actualTwos = 0;
        var actualThrees = 0;
        foreach (var row in rows)
        {
            await Assert.That(row.ContainsKey("result")).IsTrue();
            await Assert.That(row.ContainsKey("ignored")).IsFalse();
            await Assert.That(row.ContainsKey("value")).IsFalse();
            await Assert.That(row.ContainsKey("other")).IsFalse();
            var value = row["result"];
            if (value is null)
            {
                actualNulls++;
            }
            else if (Equals(value, 1))
            {
                actualOnes++;
            }
            else if (Equals(value, Two))
            {
                actualTwos++;
            }
            else if (Equals(value, Three))
            {
                actualThrees++;
            }
        }

        await Assert.That(rows.Length).IsEqualTo(ones + nulls + twos + threes);
        await Assert.That(actualOnes).IsEqualTo(ones);
        await Assert.That(actualNulls).IsEqualTo(nulls);
        await Assert.That(actualTwos).IsEqualTo(twos);
        await Assert.That(actualThrees).IsEqualTo(threes);
    }
}
