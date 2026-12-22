// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that asynchronous queries retain their own arbitrary precision budget.</summary>
public sealed class BigLimitConcurrencyTests
{
    /// <summary>Create inputs.</summary>
    private const string CreateInputs = "CREATE TABLE inputs (value TEXT)";

    /// <summary>Insert inputs.</summary>
    private const string InsertInputs = "INSERT INTO inputs VALUES ('1234'), ('5678')";

    /// <summary>Pair count.</summary>
    private const int PairCount = 2;

    /// <summary>Result column.</summary>
    private const string ResultColumn = "result";

    /// <summary>Set budget.</summary>
    private const string SetBudget = "SET bignum_max_digits = 3";

    /// <summary>Interleaves independent handles without timing assumptions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndependentHandlesRetainTheirBudgets()
    {
        var small = new Database();
        var large = new Database();
        await small.ExecuteSqlAsync(SetBudget, CancellationToken.None);
        await large.ExecuteSqlAsync("SET bignum_max_digits = 6", CancellationToken.None);
        await small.ExecuteSqlAsync(CreateInputs, CancellationToken.None);
        await large.ExecuteSqlAsync(CreateInputs, CancellationToken.None);
        await small.ExecuteSqlAsync(InsertInputs, CancellationToken.None);
        await large.ExecuteSqlAsync(InsertInputs, CancellationToken.None);
        await using var smallRows = small.Current.QuerySql("SELECT TRY_CAST(value AS BIGNUM)::TEXT AS result FROM inputs", CancellationToken.None).GetAsyncEnumerator();
        await using var largeRows = large.Current.QuerySql("SELECT TRY_CAST(value AS BIGNUM)::TEXT AS result FROM inputs", CancellationToken.None).GetAsyncEnumerator();
        for (var index = 0; index < PairCount; index++)
        {
            await Assert.That(await smallRows.MoveNextAsync()).IsTrue();
            await Assert.That(await largeRows.MoveNextAsync()).IsTrue();
            await Task.Yield();
            await Assert.That(smallRows.Current[ResultColumn]).IsNull();
            await Assert.That(largeRows.Current[ResultColumn]).IsEqualTo(index == 0 ? "1234" : "5678");
        }
    }

    /// <summary>Captures settings when a query is created.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DeferredQueryRetainsOriginalBudget()
    {
        var database = new Database();
        await database.ExecuteSqlAsync(SetBudget, CancellationToken.None);
        var original = database.Current.QuerySql("SELECT TRY_CAST('1234' AS BIGNUM)::TEXT AS result", CancellationToken.None);
        await database.ExecuteSqlAsync("SET bignum_max_digits = 6", CancellationToken.None);
        var originalRow = await original.SingleAsync();
        var currentRow = await database.Current.QuerySql("SELECT TRY_CAST('1234' AS BIGNUM)::TEXT AS result", CancellationToken.None).SingleAsync();
        await Assert.That(originalRow[ResultColumn]).IsNull();
        await Assert.That(currentRow[ResultColumn]).IsEqualTo("1234");
    }

    /// <summary>Disposing an incomplete enumeration restores the surrounding budget.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EarlyDisposeDoesNotLeakBudget()
    {
        var small = new Database();
        await small.ExecuteSqlAsync(SetBudget, CancellationToken.None);
        await small.ExecuteSqlAsync(CreateInputs, CancellationToken.None);
        await small.ExecuteSqlAsync(InsertInputs, CancellationToken.None);
        await using (var rows = small.Current.QuerySql("SELECT TRY_CAST(value AS BIGNUM) AS result FROM inputs", CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(rows.Current[ResultColumn]).IsNull();
        }

        var row = await new Database().Current.QuerySql("SELECT '1234'::BIGNUM::TEXT AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultColumn]).IsEqualTo("1234");
    }

    /// <summary>A failed conversion does not alter another handle's budget.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FailedQueryDoesNotLeakBudget()
    {
        var small = new Database();
        await small.ExecuteSqlAsync(SetBudget, CancellationToken.None);
        await Assert.That(async () => await small.Current.QuerySql("SELECT '1234'::BIGNUM AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        var row = await new Database().Current.QuerySql("SELECT '1234'::BIGNUM::TEXT AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultColumn]).IsEqualTo("1234");
    }
}
