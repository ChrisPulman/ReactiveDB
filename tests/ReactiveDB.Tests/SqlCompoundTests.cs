// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound SQL queries over a reusable asynchronous source.</summary>
public sealed class SqlCompoundTests
{
    /// <summary>The projected value column.</summary>
    private const string ValueName = "Value";

    /// <summary>Output key alias.</summary>
    private const string KeyName = "k";

    /// <summary>The second value.</summary>
    private const int Two = 2;

    /// <summary>The third value.</summary>
    private const int Three = 3;

    /// <summary>The fourth value.</summary>
    private const int Four = 4;

    /// <summary>Reflection-free column bindings.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        [ValueName] = static value => value,
        ["Text"] = static value => value == Two ? "UNION INTERSECT EXCEPT" : "other",
    };

    /// <summary>Combines rows, preserving or eliminating duplicates as requested.</summary>
    /// <param name="sql">The compound query.</param>
    /// <param name="expected">The expected ordered values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT Value FROM numbers WHERE Value <= 2 UNION SELECT Value FROM numbers WHERE Value >= 2 ORDER BY Value", new[] { 1, Two, Three, Four })]
    [Arguments("SELECT Value FROM numbers WHERE Value <= 2 UNION ALL SELECT Value FROM numbers WHERE Value = 2 ORDER BY Value", new[] { 1, Two, Two, Two, Two })]
    [Arguments("SELECT Value FROM numbers WHERE Value <= 3 INTERSECT SELECT Value FROM numbers WHERE Value >= 2 ORDER BY Value", new[] { Two, Three })]
    [Arguments("SELECT Value FROM numbers WHERE Value <= 3 EXCEPT SELECT Value FROM numbers WHERE Value = 2 ORDER BY Value", new[] { 1, Three })]
    [Arguments("SELECT Value FROM numbers WHERE Value <= 2 UNION SELECT Value FROM numbers WHERE Value = 3 EXCEPT SELECT Value FROM numbers WHERE Value = 1 ORDER BY Value", new[] { Two, Three })]
    public async Task CompoundOperators(string sql, int[] expected)
    {
        var source = Rows();
        var rows = await source.QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ValueName]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Gives INTERSECT higher precedence unless parentheses change the grouping.</summary>
    /// <param name="sql">The compound query.</param>
    /// <param name="expected">The expected ordered values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT Value FROM numbers WHERE Value = 1 UNION SELECT Value FROM numbers WHERE Value = 2 INTERSECT SELECT Value FROM numbers WHERE Value = 2 ORDER BY Value", new[] { 1, Two })]
    [Arguments("(SELECT Value FROM numbers WHERE Value = 1 UNION SELECT Value FROM numbers WHERE Value = 2) INTERSECT SELECT Value FROM numbers WHERE Value = 2 ORDER BY Value", new[] { Two })]
    public async Task CompoundPrecedence(string sql, int[] expected)
    {
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][ValueName]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Applies ordering and pagination to the combined result.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrdersAndPagesCombinedRows()
    {
        const string sql = "SELECT Value FROM numbers WHERE Value <= 2 UNION SELECT Value FROM numbers WHERE Value >= 3 ORDER BY Value DESC LIMIT 2 OFFSET 1";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ValueName]).IsEqualTo(Three);
        await Assert.That(rows[1][ValueName]).IsEqualTo(Two);
    }

    /// <summary>Does not interpret operator words inside string literals as operators.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OperatorWordsInStringLiterals()
    {
        const string sql = "SELECT Value FROM numbers WHERE Text = 'UNION INTERSECT EXCEPT' UNION SELECT Value FROM numbers WHERE Value = 1 ORDER BY Value";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][ValueName]).IsEqualTo(1);
        await Assert.That(rows[1][ValueName]).IsEqualTo(Two);
    }

    /// <summary>Rejects compound operators with missing or invalid operands.</summary>
    /// <param name="sql">The malformed query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT Value FROM numbers UNION")]
    [Arguments("SELECT Value FROM numbers; UNION SELECT Value FROM numbers")]
    [Arguments("SELECT Value FROM numbers) UNION SELECT Value FROM numbers")]
    [Arguments("(SELECT Value FROM numbers) extra")]
    [Arguments("SELECT Value FROM numbers ORDER BY Value UNION SELECT Value FROM numbers")]
    [Arguments("UNION SELECT Value FROM numbers")]
    [Arguments("SELECT Value FROM numbers INTERSECT EXCEPT SELECT Value FROM numbers")]
    [Arguments("SELECT Value FROM numbers UNION ALL")]
    [Arguments("(SELECT Value FROM numbers UNION SELECT Value FROM numbers")]
    public async Task MalformedCompoundQueries(string sql) =>
        await Assert.That(() => Rows().QuerySql(sql, Columns)).Throws<FormatException>();

    /// <summary>Unequal long values with identical hash codes remain distinct.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task HashCollision()
    {
        const long collision = 4_294_967_297L;
        var columns = new Dictionary<string, Func<int, object?>> { [KeyName] = static value => value == 1 ? 0L : collision };
        var rows = await Rows().QuerySql("SELECT k FROM a UNION SELECT k FROM b ORDER BY 1;", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][KeyName]).IsEqualTo(0L);
        await Assert.That(rows[1][KeyName]).IsEqualTo(collision);
    }

    /// <summary>A failed projection propagates through a remapped stream.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RemappedProjectionFails()
    {
        const string query = "SELECT Value FROM a WHERE Value < 0 UNION ALL SELECT Text FROM b WHERE Value = 'error'";
        await Assert.That(static async () => await Rows().QuerySql(query, Columns).CountAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks aliases on grouping keys and aggregate output names across operands.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedByName()
    {
        const string query = "SELECT Value AS k, COUNT(*) AS n FROM a GROUP BY ALL UNION BY NAME SELECT COUNT(*) AS n, Value AS k FROM b GROUP BY Value ORDER BY n DESC";
        var rows = await Rows().QuerySql(query, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Four);
        await Assert.That(rows[0][KeyName]).IsEqualTo(Two);
        await Assert.That(rows[0]["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Stops the remapped left operand before a failing right operand is opened.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StreamingLimit()
    {
        const string sql = "SELECT Value AS k FROM a UNION ALL BY NAME SELECT Text FROM b WHERE Value = 'error' LIMIT 1";
        var row = await Rows().QuerySql(sql, Columns).SingleAsync();
        await Assert.That(row[KeyName]).IsEqualTo(1);
        await Assert.That(row["Text"]).IsNull();
    }

    /// <summary>Combines query and consumer cancellation while remapping a positional input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LinkedCancellation()
    {
        using var queryToken = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT Value AS k FROM a WHERE Value < 1 UNION ALL SELECT Value FROM b";
        var query = Rows().QuerySql(sql, Columns, queryToken.Token);
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Completes a remapped operand with independent live cancellation tokens.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LinkedCompletion()
    {
        using var queryToken = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT Value FROM a UNION SELECT Value AS item FROM b";
        var query = Rows().QuerySql(sql, Columns, queryToken.Token);
        await Assert.That(await query.CountAsync(consumer.Token)).IsEqualTo(Four);
    }

    /// <summary>Rejects excessive recursion before execution.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DepthLimit()
    {
        const int depth = 129;
        var sql = $"{new string('(', depth)}SELECT Value FROM numbers{new string(')', depth)}";
        await Assert.That(() => Rows().QuerySql(sql, Columns)).Throws<FormatException>();
    }

    /// <summary>Supplies a reusable sequence with duplicate values.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Two;
        yield return Two;
        yield return Three;
        yield return Four;
    }
}
