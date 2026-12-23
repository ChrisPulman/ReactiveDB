// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tagged UNION declarations and null members across relational boundaries.</summary>
public sealed class TaggedViewTests
{
    /// <summary>Canonical declared tagged union.</summary>
    private const string ChoiceType = "UNION(i INTEGER, s VARCHAR)";

    /// <summary>Projected tag column.</summary>
    private const string TagColumn = "tag";

    /// <summary>Projected integer member column.</summary>
    private const string NumberColumn = "number";

    /// <summary>Projected text member column.</summary>
    private const string TextColumn = "text";

    /// <summary>Projection shared by schema and value checks.</summary>
    private const string Projection = "SELECT id, choice FROM tagged";

    /// <summary>Metadata survives empty views, CTEs and derived projections.</summary>
    /// <param name="query">Relation boundary to describe.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT choice FROM tagged_view WHERE FALSE")]
    [Arguments("WITH c AS (SELECT choice FROM tagged_view) SELECT choice FROM c WHERE FALSE")]
    [Arguments("SELECT renamed FROM (SELECT choice AS renamed FROM tagged_view) d WHERE FALSE")]
    public async Task EmptyBoundaryPreservesUnionSchema(string query)
    {
        var database = await CreateAsync();
        var schema = await database.Current.QuerySql($"DESCRIBE {query}", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(ChoiceType);
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Inactive extraction differs from an active null member only through its tag.</summary>
    /// <param name="relation">Relational wrapper preserving the tagged column.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT id, choice FROM tagged_view")]
    [Arguments("WITH c AS (SELECT id, choice FROM tagged_view) SELECT id, choice FROM c")]
    [Arguments("SELECT id, renamed AS choice FROM (SELECT id, choice AS renamed FROM tagged_view) d")]
    public async Task BoundaryPreservesTagsAndInactiveNulls(string relation)
    {
        var database = await CreateAsync();
        var sql = $"SELECT id, union_tag(choice) AS tag, union_extract(choice,'i') AS number, union_extract(choice,'s') AS text FROM ({relation}) q ORDER BY id";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 4;
        const int activeNull = 2;
        const int wholeNull = 3;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0][TagColumn]).IsEqualTo("i");
        await Assert.That(rows[0][NumberColumn]).IsEqualTo((object)1);
        await Assert.That(rows[0][TextColumn]).IsNull();
        await Assert.That(rows[1][TagColumn]).IsEqualTo("s");
        await Assert.That(rows[1][NumberColumn]).IsNull();
        await Assert.That(rows[1][TextColumn]).IsEqualTo("hello");
        await Assert.That(rows[activeNull][TagColumn]).IsEqualTo("i");
        await Assert.That(rows[activeNull][NumberColumn]).IsNull();
        await Assert.That(rows[activeNull][TextColumn]).IsNull();
        await Assert.That(rows[wholeNull][TagColumn]).IsNull();
        await Assert.That(rows[wholeNull][NumberColumn]).IsNull();
        await Assert.That(rows[wholeNull][TextColumn]).IsNull();
    }

    /// <summary>Creates a declared union and a reusable view with active and whole-value nulls.</summary>
    /// <returns>Fixture database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE tagged (id INTEGER, choice {ChoiceType})", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO tagged VALUES (1,union_value(i := 1)), (2,union_value(s := 'hello')), "
            + "(3,union_value(i := CAST(NULL AS INTEGER))), (4,CAST(NULL AS UNION(i INTEGER,s VARCHAR)))",
            CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE VIEW tagged_view AS {Projection}", CancellationToken.None);
        return database;
    }
}
