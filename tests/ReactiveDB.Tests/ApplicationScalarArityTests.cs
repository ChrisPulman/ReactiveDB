// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed application scalars of different arities through SQL.</summary>
public sealed class ApplicationScalarArityTests
{
    /// <summary>Version of the test extension.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Result of the zero-argument function.</summary>
    private const int Answer = 42;

    /// <summary>Result of the mixed ternary function.</summary>
    private const double Combined = 2.5D;

    /// <summary>Invokes zero-, two- and three-argument functions with exact mixed types.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypedArities_ReturnValuesThroughSql()
    {
        var database = await CreateAsync();
        const string sql = "SELECT app_answer() AS zero_value, app_pair(7, 'fox') AS pair_value, "
            + "app_combine(2, CAST(0.5 AS DOUBLE), TRUE) AS triple_value";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["zero_value"]).IsEqualTo(Answer);
        await Assert.That(row["pair_value"]).IsEqualTo("fox:7");
        await Assert.That(row["triple_value"]).IsEqualTo(Combined);
    }

    /// <summary>Each null argument suppresses invocation for strict binary and ternary functions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullArguments_SkipCallbacks()
    {
        var calls = 0;
        var database = new Database([new("strictarity", BundleVersion, [
            ApplicationScalarFunction.Create<int, string, string>("app_pair", (number, text) =>
            {
                calls++;
                return text;
            }),
            ApplicationScalarFunction.Create<int, double, bool, double>("app_combine", (number, fraction, enabled) =>
            {
                calls++;
                return fraction;
            }),
        ])]);
        _ = await database.ExecuteSqlAsync("LOAD strictarity", CancellationToken.None);
        const string sql = "SELECT app_pair(NULL, 'fox') AS a, app_pair(7, NULL) AS b, "
            + "app_combine(NULL, CAST(0.5 AS DOUBLE), TRUE) AS c, app_combine(2, NULL, TRUE) AS d, "
            + "app_combine(2, CAST(0.5 AS DOUBLE), NULL) AS e";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var name in new[] { "a", "b", "c", "d", "e" })
        {
            await Assert.That(row[name]).IsNull();
        }

        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Rejects calls with too few or too many SQL arguments.</summary>
    /// <param name="sql">Call with an invalid argument count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT app_answer(1)")]
    [Arguments("SELECT app_pair()")]
    [Arguments("SELECT app_pair(1)")]
    [Arguments("SELECT app_pair(1, 'x', 2)")]
    [Arguments("SELECT app_combine(1, CAST(2 AS DOUBLE))")]
    [Arguments("SELECT app_combine(1, CAST(2 AS DOUBLE), TRUE, 4)")]
    public async Task InvalidArity_ThrowsFormatException(string sql)
    {
        var database = await CreateAsync();
        await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates a loaded extension with typed scalars for each supported arity.</summary>
    /// <returns>The configured database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database([new("arities", BundleVersion, [
            ApplicationScalarFunction.Create("app_answer", static () => Answer),
            ApplicationScalarFunction.Create<int, string, string>("app_pair", static (number, text) => $"{text}:{number}"),
            ApplicationScalarFunction.Create<int, double, bool, double>("app_combine", static (number, fraction, enabled) => enabled ? number + fraction : fraction),
        ])]);
        _ = await database.ExecuteSqlAsync("LOAD arities", CancellationToken.None);
        return database;
    }
}
