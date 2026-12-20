// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises union values through declared SQL columns.</summary>
public sealed class SqlUnionColumnTests
{
    /// <summary>Converts members and preserves declared tag spelling, including for null members.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredTagsAndNulls()
    {
        const int number = 42;
        const string member = "member";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE choices (id INTEGER PRIMARY KEY, choice UNION(Count INTEGER, Text VARCHAR))", token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO choices VALUES (1, union_value(count := '42')), (2, union_value(TEXT := 'hello')), "
            + "(3, union_value(text := NULL)), (4, NULL)", token);

        const string query = "SELECT union_tag(choice) AS tag, union_extract(choice, 'COUNT') AS member FROM choices WHERE id = 1";
        var numeric = await database.Current.QuerySql(query, token).SingleAsync();
        await Assert.That(numeric["tag"]).IsEqualTo("Count");
        await Assert.That(numeric[member]).IsEqualTo(number);

        const string textQuery =
            "SELECT union_tag(choice) AS tag, union_extract(choice, 'text') AS member FROM choices WHERE id = 2";
        var text = await database.Current.QuerySql(textQuery, token).SingleAsync();
        await Assert.That(text["tag"]).IsEqualTo("Text");
        await Assert.That(text[member]).IsEqualTo("hello");

        const string nullQuery = "SELECT choice IS NULL AS missing, union_tag(choice) AS tag, union_extract(choice, 'TEXT') AS member FROM choices WHERE id = ";
        var activeNull = await database.Current.QuerySql($"{nullQuery}3", token).SingleAsync();
        await Assert.That((bool)activeNull["missing"]!).IsFalse();
        await Assert.That(activeNull["tag"]).IsEqualTo("Text");
        await Assert.That(activeNull[member]).IsNull();
        var nullColumn = await database.Current.QuerySql($"{nullQuery}4", token).SingleAsync();
        await Assert.That((bool)nullColumn["missing"]!).IsTrue();
        await Assert.That(nullColumn["tag"]).IsNull();
        await Assert.That(nullColumn[member]).IsNull();
    }

    /// <summary>Invalid tags and members reject a complete write without changing the snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidWritesAreAtomic()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE choices (id INTEGER PRIMARY KEY, choice UNION(i INTEGER, s VARCHAR))", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO choices VALUES (1, union_value(i := 1))", token);
        var before = database.Current;
        foreach (var sql in new[]
        {
            "INSERT INTO choices VALUES (2, union_value(s := 'ok')), (3, union_value(other := 1))",
            "INSERT INTO choices VALUES (2, union_value(i := 'not a number'))",
            "UPDATE choices SET choice = union_value(other := 1)",
        })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
            await Assert.That(database.Current).IsSameReferenceAs(before);
        }
    }
}
