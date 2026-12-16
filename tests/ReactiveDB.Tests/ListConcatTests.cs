// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks concatenation of lists and text.</summary>
public sealed class ListConcatTests
{
    /// <summary>Expected count and value.</summary>
    private const int Two = 2;

    /// <summary>Checks operator and function behavior for lists and nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Lists()
    {
        const string sql = "SELECT ([1,NULL] || [2])[1], ([1,NULL] || [2])[2], ([1,NULL] || [2])[3], "
            + "list_count([] || [1]), [1] || NULL, NULL || [1], "
            + "list_count(concat([1],NULL,[2])), concat(NULL,NULL), 'a' || 'b', concat('a',NULL,'b')";
        await GroupingAssertions.CheckAsync(sql, [[1, null, Two, 1, null, null, Two, string.Empty, "ab", "ab"]]);
    }

    /// <summary>Checks all supported list function aliases and read-only results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Aliases()
    {
        foreach (var name in new[] { "list_concat", "list_cat", "array_concat", "array_cat" })
        {
            var rows = await new Database().Current.QuerySql($"SELECT {name}([1],NULL,[2]) AS v", CancellationToken.None).ToArrayAsync();
            var value = (IList)rows[0]["v"]!;
            await Assert.That(value.Count).IsEqualTo(Two);
            await Assert.That(value[0]).IsEqualTo(1);
            await Assert.That(value[1]).IsEqualTo(Two);
            await Assert.That(value.IsReadOnly).IsTrue();
        }
    }

    /// <summary>Rejects scalar and list mixtures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "SELECT [1] || 2", "SELECT 2 || [1]", "SELECT concat([1],2)", "SELECT concat(2,[1])" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
