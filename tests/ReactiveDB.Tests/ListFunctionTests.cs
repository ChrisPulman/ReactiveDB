// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks sorting and set list operations.</summary>
public sealed class ListFunctionTests
{
    /// <summary>Expected list length.</summary>
    private const int Six = 6;

    /// <summary>Expected distinct count.</summary>
    private const int Two = 2;

    /// <summary>Checks default ordering and set semantics.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SortsAndDeduplicates()
    {
        const string sql = "SELECT list_sort([2,NULL,1,2]) AS sorted, list_distinct([2,NULL,1,2]) AS distincts, "
            + "list_unique([2,NULL,1,2]) AS uniques";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var sorted = (IList)rows[0]["sorted"]!;
        await Assert.That(sorted[0]).IsEqualTo(1);
        await Assert.That(sorted[sorted.Count - 1]).IsNull();
        await Assert.That(sorted.IsReadOnly).IsTrue();
        await Assert.That(((IList)rows[0]["distincts"]!).Count).IsEqualTo(Two);
        await Assert.That(rows[0]["uniques"]).IsEqualTo(Two);
    }

    /// <summary>Checks ordering options and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OrderingMatrix()
    {
        foreach (var function in new[] { "list_sort", "array_sort", "list_reverse_sort", "array_reverse_sort" })
        {
            foreach (var option in new[] { string.Empty, ", 'NULLS FIRST'", ", 'NULLS LAST'" })
            {
                var direction = function.EndsWith("reverse_sort", StringComparison.Ordinal) ? string.Empty : ", 'DESC'";
                var sql = $"SELECT {function}([NULL,2,NULL,1,3,NULL]{direction}{option}) AS value";
                var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
                var sorted = (IList)rows[0]["value"]!;
                await Assert.That(sorted.Count).IsEqualTo(Six);
                const int largest = 3;
                var first = option.Contains("FIRST", StringComparison.Ordinal);
                await Assert.That(sorted[first ? largest : 0]).IsEqualTo(largest);
                await Assert.That(sorted[first ? 0 : largest]).IsNull();
            }
        }

        var nulls = await new Database().Current.QuerySql("SELECT array_sort(NULL) AS value, array_unique([]) AS empty", CancellationToken.None).ToArrayAsync();
        await Assert.That(nulls[0]["value"]).IsNull();
        await Assert.That(nulls[0]["empty"]).IsEqualTo(0);
    }

    /// <summary>Checks aliases and invalid arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ValidatesArguments()
    {
        var snapshot = new Database().Current;
        var rows = await snapshot.QuerySql("SELECT array_distinct([1,1]) AS value, array_unique([1,1]) AS count", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["count"]).IsEqualTo(1);
        foreach (var sql in new[] { "SELECT list_sort()", "SELECT list_unique([], 1)", "SELECT list_sort([], 'BAD')" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks numeric coercion, structural equality, null options and first occurrence order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ContentEquality()
    {
        var snapshot = new Database().Current;
        const string sql = "SELECT list_unique([[1],[1],[2]]) AS n, list_distinct([2,1,NULL,2.0,1]) AS d, list_unique(NULL) AS missing, "
            + "list_sort([1],NULL) AS direction, list_sort([2],'ASC',NULL) AS placement";
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(Two);
        var items = (IList)row["d"]!;
        await Assert.That(items.Count).IsEqualTo(Two);
        await Assert.That(items[0]).IsEqualTo(Two);
        await Assert.That(items[1]).IsEqualTo(1);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["direction"]).IsNull();
        await Assert.That(row["placement"]).IsNull();
    }
}
