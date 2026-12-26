// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks diagnostics for names shared by join inputs.</summary>
public sealed class SqlJoinAmbiguityTests
{
    /// <summary>Only unresolved names with multiple qualified join bindings are ambiguous.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task CandidateLookupRequiresMultipleJoinBindings()
    {
        var columns = new Dictionary<string, Func<SqlJoinPair, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["a.id"] = static _ => null,
            ["b.id"] = static _ => null,
            ["a.other"] = static _ => null,
            ["plain"] = static _ => null,
        };
        await Assert.That(SqlJoinAmbiguity.Candidates(columns, "missing")).IsNull();
        await Assert.That(SqlJoinAmbiguity.Candidates(columns, "other")).IsNull();
        await Assert.That(SqlJoinAmbiguity.Candidates(columns, "a.id")).IsNull();
        await Assert.That(SqlJoinAmbiguity.Candidates(new Dictionary<string, Func<int, object?>>(), "id")).IsNull();
        var candidates = SqlJoinAmbiguity.Candidates(columns, "\"ID\"");
        await Assert.That(candidates![0]).IsEqualTo("a.id");
        await Assert.That(candidates[1]).IsEqualTo("b.id");
    }

    /// <summary>Lists every matching source in a chained join while qualified references remain usable.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ProjectionListsQualifiedCandidates()
    {
        const string from = " FROM range(1) a(id) JOIN range(1) b(id) ON a.id = b.id JOIN range(1) c(id) ON b.id = c.id";
        const string sql = $"SELECT id{from}";
        var database = new Database();
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(error!.Message).Contains("a.id");
        await Assert.That(error.Message).Contains("b.id");
        await Assert.That(error.Message).Contains("c.id");
        await Assert.That(SqlDiagnostic.Get(error)!.Code).IsEqualTo("SQL_BIND_AMBIGUOUS");
        await Assert.That(SqlDiagnostic.Get(error)!.Start).IsEqualTo(sql.IndexOf("id", StringComparison.Ordinal));
        var row = await database.Current.QuerySql($"SELECT a.id AS first_id, b.id AS second_id, c.id AS third_id{from}", CancellationToken.None).SingleAsync();
        await Assert.That(row["first_id"]).IsEqualTo(0L);
        await Assert.That(row["second_id"]).IsEqualTo(0L);
        await Assert.That(row["third_id"]).IsEqualTo(0L);
    }

    /// <summary>Reports the predicate error at its own token and retains the predicate exception type.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task PredicateListsQualifiedCandidates()
    {
        const string sql = "SELECT a.id FROM range(1) a(id) JOIN range(1) b(id) ON id = b.id";
        var database = new Database();
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("a.id");
        await Assert.That(error.Message).Contains("b.id");
        await Assert.That(SqlDiagnostic.Get(error)!.Code).IsEqualTo("SQL_BIND_AMBIGUOUS");
        await Assert.That(SqlDiagnostic.Get(error)!.Start).IsEqualTo(sql.IndexOf("id = b.id", StringComparison.Ordinal));
        var row = await database.Current.QuerySql("SELECT id FROM range(1) a(id) JOIN range(1) b(id) USING (id)", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(0L);
    }
}
