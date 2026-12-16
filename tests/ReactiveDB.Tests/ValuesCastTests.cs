// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal and cast evaluation in VALUES rows.</summary>
public sealed class ValuesCastTests
{
    /// <summary>Expected integer value three.</summary>
    private const int Three = 3;

    /// <summary>Expected integer value four.</summary>
    private const int Four = 4;

    /// <summary>Expected long value two.</summary>
    private const long TwoLong = 2L;

    /// <summary>Expected long value four.</summary>
    private const long FourLong = 4L;

    /// <summary>Expected decimal value.</summary>
    private const decimal Fraction = 1.25M;

    /// <summary>Optional result column.</summary>
    private const string Optional = "optional";

    /// <summary>Retains literal values and quoted SQL punctuation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Literals() =>
        GroupingAssertions.CheckAsync("VALUES (1, 'it''s (text), :: CAST(NULL AS INT)', NULL, TRUE)", [[1, "it's (text), :: CAST(NULL AS INT)", null, true]]);

    /// <summary>Evaluates both cast forms and nested casts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Casts() =>
        GroupingAssertions.CheckAsync(
            "VALUES (1::HUGEINT, CAST('2' AS BIGINT), CAST(CAST('3' AS INTEGER) AS HUGEINT), CAST('a),''b' AS VARCHAR))",
            [[(Int128)1, TwoLong, (Int128)Three, "a),'b"]]);

    /// <summary>Returns null for failed tolerant casts and typed nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TolerantCasts() =>
        GroupingAssertions.CheckAsync("VALUES (TRY_CAST('bad' AS INTEGER), CAST(NULL AS HUGEINT), NULL::BIGINT, TRY_CAST('4' AS INTEGER))", [[null, null, null, Four]]);

    /// <summary>Handles precision commas and casts nested in compound literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompoundLiterals() =>
        GroupingAssertions.CheckAsync(
            "SELECT a[1], b['x'], c[2], d FROM (VALUES ([1::HUGEINT], struct_pack(x := CAST('2' AS BIGINT)), [3,4]::BIGINT[], CAST('1.25' AS DECIMAL(8,2)))) t(a,b,c,d)",
            [[(Int128)1, TwoLong, FourLong, Fraction]]);

    /// <summary>Rejects invalid conversions and unsupported constant expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[] { "VALUES (CAST('bad' AS INTEGER))", "VALUES ('bad'::HUGEINT)", "VALUES (1 + 2)", "VALUES (CAST(1 AS INT)" })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Preserves ordinary insert literal parsing and stored values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertLiterals()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE seq", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE entries (id INTEGER, label VARCHAR, optional INTEGER DEFAULT 5)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO entries VALUES (1, 'it''s (text), ::', NULL)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO entries VALUES (CAST('2' AS INTEGER), 'cast', DEFAULT), (NEXTVAL('seq'), 'sequence', TRY_CAST('bad' AS INTEGER))", token);
        var rows = await db.Current.QuerySql("SELECT id, label, optional FROM entries ORDER BY label", token).ToArrayAsync(token);
        const int two = 2;
        const int defaultValue = 5;
        await Assert.That(rows[0]["id"]).IsEqualTo(two);
        await Assert.That(rows[0][Optional]).IsEqualTo(defaultValue);
        await Assert.That(rows[1]["id"]).IsEqualTo(1);
        await Assert.That(rows[1]["label"]).IsEqualTo("it's (text), ::");
        await Assert.That(rows[1][Optional]).IsNull();
        await Assert.That(rows[2]["id"]).IsEqualTo(1);
        await Assert.That(rows[2][Optional]).IsNull();
    }
}
