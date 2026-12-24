// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that nullable integer distinct membership belongs to each enumeration.</summary>
public sealed class SqlIntegerLaneReuseTests
{
    /// <summary>Overlapping readers and readers restarted after a break each see every distinct device.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DistinctDeviceReadersHaveIndependentMembership()
    {
        const string DeviceColumn = "device";
        const int Repetitions = 3;
        const int EarlyBreakCount = 2;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE devices (device INTEGER)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO devices VALUES (7), (7), (NULL), (11), (NULL), (-3), (11), (-3)", token);
        var query = database.Current.QuerySql("SELECT DISTINCT device FROM devices", token);
        object?[] expected = [7, null, 11, -3];

        await using (var first = query.GetAsyncEnumerator(token))
        await using (var second = query.GetAsyncEnumerator(token))
        {
            var firstValues = new List<object?>();
            var secondValues = new List<object?>();
            while (await first.MoveNextAsync())
            {
                firstValues.Add(first.Current[DeviceColumn]);
                await Assert.That(await second.MoveNextAsync()).IsTrue();
                secondValues.Add(second.Current[DeviceColumn]);
            }

            await Assert.That(await second.MoveNextAsync()).IsFalse();
            await Assert.That(firstValues).IsEquivalentTo(expected);
            await Assert.That(secondValues).IsEquivalentTo(expected);
        }

        for (var repetition = 0; repetition < Repetitions; repetition++)
        {
            var visited = 0;
            await foreach (var row in query)
            {
                visited++;
                if (visited == EarlyBreakCount)
                {
                    break;
                }
            }

            await Assert.That(visited).IsEqualTo(EarlyBreakCount);
            var values = new List<object?>();
            await foreach (var row in query)
            {
                values.Add(row[DeviceColumn]);
            }

            await Assert.That(values).IsEquivalentTo(expected);
        }
    }
}
