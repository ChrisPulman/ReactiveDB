// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that text distinct membership belongs to each query enumeration.</summary>
public sealed class SqlIntegerLaneTextReuseTests
{
    /// <summary>Repeated enumeration after an early break returns every distinct text value and null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctText_RepeatedEnumeration_HasFreshMembership()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES ('alpha'), (NULL), ('beta'), ('alpha'), (''), (NULL), ('beta'), ('')", token);
        var query = database.Current.QuerySql("SELECT DISTINCT s FROM t", token);
        object?[] expected = ["alpha", null, "beta", string.Empty];

        const int repetitions = 3;
        const int stopAfter = 2;
        for (var repetition = 0; repetition < repetitions; repetition++)
        {
            var visited = 0;
            await foreach (var row in query)
            {
                visited++;
                if (visited == stopAfter)
                {
                    break;
                }
            }

            await Assert.That(visited).IsEqualTo(stopAfter);
            var values = new List<object?>();
            await foreach (var row in query)
            {
                values.Add(row["s"]);
            }

            await Assert.That(values).IsEquivalentTo(expected);
        }
    }

    /// <summary>Overlapping readers retain independent membership when one reader finishes first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctText_OverlappingEnumerations_HaveIndependentMembership()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (s VARCHAR)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES ('alpha'), (NULL), ('beta'), ('alpha'), (''), (NULL), ('beta'), ('')", token);
        var query = database.Current.QuerySql("SELECT DISTINCT s FROM t", token);
        object?[] expected = ["alpha", null, "beta", string.Empty];
        var firstValues = new List<object?>();
        var secondValues = new List<object?>();

        await using var first = query.GetAsyncEnumerator(token);
        await using var second = query.GetAsyncEnumerator(token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        firstValues.Add(first.Current["s"]);
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        secondValues.Add(second.Current["s"]);
        while (await first.MoveNextAsync())
        {
            firstValues.Add(first.Current["s"]);
        }

        while (await second.MoveNextAsync())
        {
            secondValues.Add(second.Current["s"]);
        }

        await Assert.That(firstValues).IsEquivalentTo(expected);
        await Assert.That(secondValues).IsEquivalentTo(expected);
    }
}
