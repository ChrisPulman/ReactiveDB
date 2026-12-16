// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Shared assertions for grouped query results.</summary>
internal static class GroupingAssertions
{
    /// <summary>Checks every output cell in projection order, including a second enumeration.</summary>
    /// <param name="sql">Statement to execute.</param>
    /// <param name="expected">Expected values.</param>
    /// <param name="token">Reader cancellation.</param>
    /// <returns>Test completion.</returns>
    internal static async Task CheckAsync(string sql, object?[][] expected, CancellationToken token = default)
    {
        var query = new Database().Current.QuerySql(sql, token);
        const int passes = 2;
        for (var pass = 0; pass < passes; pass++)
        {
            var rows = await query.ToArrayAsync(token);
            await Assert.That(rows.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                var column = 0;
                foreach (var value in rows[index].Values)
                {
                    await Assert.That(value).IsEqualTo(expected[index][column]);
                    column++;
                }

                await Assert.That(column).IsEqualTo(expected[index].Length);
            }
        }
    }
}
