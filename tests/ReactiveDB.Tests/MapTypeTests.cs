// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises declared map conversions through SQL.</summary>
public sealed class MapTypeTests
{
    /// <summary>Child keys.</summary>
    private static readonly object?[] ChildKeys = ["2"];

    /// <summary>Child values.</summary>
    private static readonly object?[] ChildValues = ["3"];

    /// <summary>Parent keys.</summary>
    private static readonly object?[] ParentKeys = ["1"];

    /// <summary>Keys colliding after conversion.</summary>
    private static readonly object?[] DuplicateKeys = ["1", "01"];

    /// <summary>Duplicate map values.</summary>
    private static readonly object?[] DuplicateValues = [1, 1];

    /// <summary>Converts keys and nested values in a typed table.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        const int expected = 2;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE typed (m MAP(INTEGER, INTEGER[]))", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO typed VALUES (MAP(['1'], [['2', '3']]))", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT MAP_EXTRACT_VALUE(m, 1)[1] AS v FROM typed", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid map declarations and converted duplicate keys.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE bad (m MAP(INTEGER))")]
    [Arguments("CREATE TABLE bad (m MAP(INTEGER, INTEGER, INTEGER))")]
    [Arguments("CREATE TABLE bad (m MAP(INTEGER NOT NULL, INTEGER))")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () =>
        {
            var db = new Database();
            _ = await db.ExecuteSqlAsync(sql, CancellationToken.None);
        }).Throws<FormatException>();

    /// <summary>Rejects malformed persisted map envelopes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidStoredEntries()
    {
        var column = new SqlColumn("m MAP(INTEGER, INTEGER)", [], []);
        await Assert.That(() => column.ConvertValue(1)).Throws<FormatException>();
        foreach (var entry in new object?[] { null, new object?[] { 1 }, new object?[] { null, 1 } })
        {
            var envelope = new Dictionary<string, object?> { ["$map"] = new object?[] { entry } };
            await Assert.That(() => column.ConvertValue(envelope)).Throws<FormatException>();
        }
    }

    /// <summary>Converts nested maps and validates nesting bounds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nested()
    {
        var column = new SqlColumn("m MAP(INTEGER, MAP(INTEGER, INTEGER))", [], []);
        var child = SqlMap.Create(ChildKeys, ChildValues);
        var input = SqlMap.Create(ParentKeys, new object?[] { child });
        await Assert.That(column.ConvertValue(input)).IsTypeOf<SqlMap>();
        var duplicate = SqlMap.Create(DuplicateKeys, DuplicateValues);
        var scalar = new SqlColumn("m MAP(INTEGER, INTEGER)", [], []);
        await Assert.That(() => scalar.ConvertValue(duplicate)).Throws<FormatException>();
        var type = "INTEGER";
        for (var i = 0; i <= SqlListType.MaximumDepth; i++)
        {
            type = $"MAP(INTEGER, {type})";
        }

        await Assert.That(() => new SqlColumn($"m {type}", [], [])).Throws<FormatException>();
    }
}
