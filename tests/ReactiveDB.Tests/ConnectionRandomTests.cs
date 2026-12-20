// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection-owned random stream lifetime.</summary>
public sealed class ConnectionRandomTests
{
    /// <summary>Output column.</summary>
    private const string Value = "value";

    /// <summary>Scalar draw statement.</summary>
    private const string Draw = "SELECT random() AS value";

    /// <summary>Repeats sequences across statements without coupling databases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentStreams()
    {
        var first = new Database();
        var second = new Database();
        await Run(first, "SELECT setseed(0.42)");
        await Run(second, "SELECT setseed(0.42)");
        var one = await Run(first, "SELECT random() AS value FROM range(3)");
        var two = await Run(second, "SELECT random() AS value FROM range(3)");
        var distinct = new HashSet<object?>();
        for (var index = 0; index < one.Length; index++)
        {
            await Assert.That(one[index][Value]).IsEqualTo(two[index][Value]);
            _ = distinct.Add(one[index][Value]);
        }

        await Assert.That(distinct.Count).IsEqualTo(one.Length);
        await Run(first, "SELECT setseed(NULL)");
        var next = await Run(first, Draw);
        var expected = await Run(second, Draw);
        await Assert.That(next[0][Value]).IsEqualTo(expected[0][Value]);
        await first.ExecuteSqlAsync("CREATE VIEW draws AS SELECT random() AS value", CancellationToken.None);
        next = await Run(first, "SELECT * FROM draws");
        expected = await Run(second, Draw);
        await Assert.That(next[0][Value]).IsEqualTo(expected[0][Value]);
        await first.WriteAsync(static (_, _) => ValueTask.CompletedTask, CancellationToken.None);
        next = await Run(first, Draw);
        expected = await Run(second, Draw);
        await Assert.That(next[0][Value]).IsEqualTo(expected[0][Value]);
    }

    /// <summary>Rejects invalid seeds and arities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidSeeds()
    {
        foreach (var seed in new[] { "2", "-2", "CAST('NaN' AS DOUBLE)", "CAST('Infinity' AS DOUBLE)" })
        {
            await Assert.That(async () => await Run(new(), $"SELECT setseed({seed})")).Throws<ArgumentOutOfRangeException>();
        }

        await Assert.That(static async () => await Run(new(), "SELECT setseed()")).Throws<FormatException>();
        await Run(new(), "SELECT setseed(-1), setseed(1), setseed(0)");
    }

    /// <summary>Rejects fabricated private bindings without executing accessors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AuthenticatesOwner()
    {
        const string function = "RANDOM";
        var columns = new Dictionary<string, Func<int, object?>>();
        await Assert.That(SqlConnectionRandom.Bind(function, [], columns)).IsNull();
        columns[SqlConnectionRandom.Key] = static _ => throw new InvalidOperationException();
        await Assert.That(SqlConnectionRandom.Bind(function, [], columns)).IsNull();
        var state = new SqlConnectionRandom();
        columns[SqlConnectionRandom.Key] = state.Read;
        await Assert.That(columns[SqlConnectionRandom.Key](0)).IsSameReferenceAs(state);
        await Assert.That(SqlConnectionRandom.Bind("UNKNOWN", [], columns)).IsNull();
        await Assert.That(SqlConnectionRandom.Bind("GETVARIABLE", [], columns)).IsNull();
        await Assert.That(SqlConnectionRandom.Bind("SETSEED", [], columns)).IsNull();
        await Assert.That(SqlConnectionRandom.Bind(function, [static _ => 0], columns)).IsNull();
        await Assert.That(SqlConnectionRandom.Bind("UNKNOWN", [static _ => 0], columns)).IsNull();
        await Assert.That(() => state.Seed(double.NegativeInfinity)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(SqlRandom.Bind<int>(1)).IsNull();
        await Assert.That(SqlRandom.Bind<int>(0)!(0) is double).IsTrue();
    }

    /// <summary>Materializes a statement.</summary>
    /// <param name="database">Connection.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ValueTask<IReadOnlyDictionary<string, object?>[]> Run(Database database, string sql) =>
        database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
}
