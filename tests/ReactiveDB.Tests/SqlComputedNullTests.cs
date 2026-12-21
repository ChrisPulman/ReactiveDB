// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable computed projections across vectorized scan batches.</summary>
public sealed class SqlComputedNullTests
{
    /// <summary>Fixture null stride.</summary>
    private const int NullStride = 11;

    /// <summary>Fixture multiplier.</summary>
    private const int Multiplier = 37;

    /// <summary>Fixture modulus.</summary>
    private const int Modulus = 101;

    /// <summary>Fixture center.</summary>
    private const int Center = 50;

    /// <summary>Fixture divisor.</summary>
    private const double Divisor = 2D;

    /// <summary>Fixture shift.</summary>
    private const double Shift = 3D;

    /// <summary>Fixture result column.</summary>
    private const string ResultColumn = "result";

    /// <summary>Fixture repeat column.</summary>
    private const string RepeatColumn = "again";

    /// <summary>Fixture half column.</summary>
    private const string HalfColumn = "half";

    /// <summary>More than two full batches and a partial tail.</summary>
    private const int RecordCount = 4101;

    /// <summary>Projects the same nullable expression twice along with a deeper expression.</summary>
    private const string Query = "SELECT a, a / 2 AS half, a / 2 AS again, ((a / 2) + 3) * 2 AS result, ((n / 2) + 3) * 2 AS missing FROM t";

    /// <summary>Null validity and exact arithmetic values survive batch reuse and duplicate outputs.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NullableExpressionsAcrossBatches()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, Query, "scan, computed projection");
        var rows = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        for (var index = 0; index < rows.Length; index++)
        {
            if (index % NullStride == 0)
            {
                await Assert.That(rows[index]["a"]).IsNull();
                await Assert.That(rows[index][HalfColumn]).IsNull();
                await Assert.That(rows[index][RepeatColumn]).IsNull();
                await Assert.That(rows[index][ResultColumn]).IsNull();
            }
            else
            {
                var value = ((index * Multiplier) % Modulus) - Center;
                await Assert.That(rows[index]["a"]).IsEqualTo(value);
                await Assert.That(rows[index][HalfColumn]).IsEqualTo(value / Divisor);
                await Assert.That(rows[index][RepeatColumn]).IsEqualTo(value / Divisor);
                await Assert.That(rows[index][ResultColumn]).IsEqualTo(((value / Divisor) + Shift) * Divisor);
            }

            await Assert.That(rows[index]["missing"]).IsNull();
        }
    }

    /// <summary>An all-null input stays null through multiple arithmetic levels and repeated references.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task AllNullExpressionsRemainNull()
    {
        const string sql = "SELECT n / 2 AS half_null, n / 2 AS again_null, ((n / 2) + 3) * 2 AS result FROM t WHERE n IS NULL";
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, filter, computed projection");
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        foreach (var row in rows)
        {
            await Assert.That(row["half_null"]).IsNull();
            await Assert.That(row["again_null"]).IsNull();
            await Assert.That(row[ResultColumn]).IsNull();
        }
    }
}
