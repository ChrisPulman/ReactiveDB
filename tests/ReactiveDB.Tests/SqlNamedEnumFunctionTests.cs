// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks named enum null inspection and assignment boundaries.</summary>
public sealed class SqlNamedEnumFunctionTests
{
    /// <summary>Expected label order.</summary>
    private static readonly string[] Labels = ["low", "high"];

    /// <summary>Null casts and null columns retain the enum declaration for inspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedNullInspection()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TYPE mood AS ENUM ('low', 'high'); CREATE TABLE moods (v mood); INSERT INTO moods VALUES (NULL)");
        foreach (var source in new[] { "CAST(NULL AS mood)", "v" })
        {
            var suffix = source == "v" ? " FROM moods" : string.Empty;
            var query = $"SELECT enum_code({source}) AS code, enum_first({source}) AS first, enum_last({source}) AS last, "
                + $"enum_range({source}) AS labels, enum_range_boundary({source},{source}) AS bounds{suffix}";
            var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
            await Assert.That(row["code"]).IsNull();
            await Assert.That(row["first"]).IsEqualTo("low");
            await Assert.That(row["last"]).IsEqualTo("high");
            await Assert.That((IReadOnlyList<string>)row["labels"]!).IsEquivalentTo(Labels);
            await Assert.That((IReadOnlyList<string>)row["bounds"]!).IsEquivalentTo(Labels);
        }

        await Assert.That(async () => await ReadAsync(database.Current, "SELECT enum_first(CAST(NULL AS INTEGER))")).Throws<FormatException>();
        await Assert.That(async () => await ReadAsync(database.Current, "SELECT enum_range_boundary(NULL,NULL)")).Throws<FormatException>();
    }

    /// <summary>Text comparisons work in both directions and reject invalid operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TextComparisons()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TYPE mood AS ENUM ('low', 'high'); CREATE TYPE other_mood AS ENUM ('low', 'high')");
        foreach (var sql in new[] { "SELECT CAST('low' AS mood) = 'low'", "SELECT 'low' = CAST('low' AS mood)" })
        {
            await Assert.That(await ReadAsync(database.Current, sql)).IsEqualTo("True");
        }

        foreach (var sql in new[]
        {
            "SELECT CAST('low' AS mood) = 'missing'",
            "SELECT 'missing' = CAST('low' AS mood)",
            "SELECT CAST('low' AS mood) = 1",
            "SELECT 1 = CAST('low' AS mood)",
            "SELECT CAST('low' AS mood) = CAST('low' AS other_mood)",
        })
        {
            await Assert.That(async () => await ReadAsync(database.Current, sql)).Throws<Exception>();
        }
    }

    /// <summary>Matching labels do not allow assignment between distinct enum identities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DistinctEnumAssignment()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TYPE mood AS ENUM ('low', 'high'); CREATE TYPE other_mood AS ENUM ('low', 'high'); "
            + "CREATE TABLE moods (v mood); INSERT INTO moods VALUES (CAST('low' AS mood))");
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO moods VALUES (CAST('low' AS other_mood))", CancellationToken.None)).Throws<Exception>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(await ReadAsync(database.Current, "SELECT CAST(v AS VARCHAR) FROM moods")).IsEqualTo("low");
    }
}
