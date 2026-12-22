// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks source nullability without requiring materialized join rows.</summary>
public sealed class QueryJoinSourceTests
{
    /// <summary>Declaration with a primary key, a required field and an optional field.</summary>
    private const string Declaration = "id INTEGER PRIMARY KEY, required INTEGER NOT NULL, optional INTEGER";

    /// <summary>Reuses complete annotations produced by an earlier binding stage.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MatchingAnnotationsAreReused()
    {
        var source = Bind("SELECT id, optional FROM t");
        bool?[] known = [false, true];
        source = source with { Origin = source.Origin! with { Nullable = known } };

        await Assert.That(SqlJoinNullability.Source(source)).IsSameReferenceAs(known);
    }

    /// <summary>Ignores stale annotation widths and resolves direct source declarations.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MismatchedAnnotationsAreRebuilt()
    {
        var source = Bind("SELECT id, optional FROM t");
        bool?[] known = [true];
        source = source with { Origin = source.Origin! with { Nullable = known } };
        var result = SqlJoinNullability.Source(source);

        await Assert.That(ReferenceEquals(result, known)).IsFalse();
        await Assert.That(result[0] is false).IsTrue();
        await Assert.That(result[1] is true).IsTrue();
    }

    /// <summary>Resolves aliases, primary keys and required columns while leaving expressions unknown.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DirectReferencesRetainRequiredAndKeyMetadata()
    {
        const int optionalPosition = 2;
        const int expressionPosition = 3;
        var source = Bind("SELECT t.id AS key_alias, required, optional AS nullable_alias, optional + 1 AS calculated FROM t");
        var result = SqlJoinNullability.Source(source);

        await Assert.That(result[0] is false).IsTrue();
        await Assert.That(result[1] is false).IsTrue();
        await Assert.That(result[optionalPosition] is true).IsTrue();
        await Assert.That(result[expressionPosition]).IsNull();
    }

    /// <summary>Preserves source nullability through a derived join followed by another join.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ChainedJoinRetainsDirectSourceMetadata()
    {
        const string sql = "SELECT x.id, x.optional FROM "
            + "(SELECT a.id, a.optional FROM t a JOIN t b ON a.id = b.id) x JOIN t c ON x.id = c.id";
        var source = Bind(sql);
        var result = SqlJoinNullability.Source(source);

        await Assert.That(result[0] is false).IsTrue();
        await Assert.That(result[1] is true).IsTrue();
        await Assert.That(await source.Rows.CountAsync()).IsEqualTo(0);
    }

    /// <summary>Binds an empty SQL table through the catalog query pipeline.</summary>
    /// <param name="sql">Selection to bind.</param>
    /// <returns>The bound result including declaration origin.</returns>
    private static SqlResult Bind(string sql)
    {
        var table = new SqlTable(Declaration);
        return CatalogQuery.Execute(sql, new(_ => table, 0), CancellationToken.None);
    }
}
