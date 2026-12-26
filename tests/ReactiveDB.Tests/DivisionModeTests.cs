// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks MATH-02 for scalar readers, stored expressions and deferred queries.</summary>
public sealed class DivisionModeTests
{
    /// <summary>Use truncating division.</summary>
    private const string IntegerMode = "SET integer_division = true";

    /// <summary>Disable floating zero results.</summary>
    private const string NoIeee = "SET ieee_floating_point_ops = false";

    /// <summary>Enable versioned errors.</summary>
    private const string Strict = "SET arithmetic_profile = 'v1'";

    /// <summary>Only row errors can be tolerated and a failed evaluation leaves the handle usable.</summary>
    /// <param name="setting">Requested mode.</param>
    /// <param name="expression">Zero divisor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(NoIeee, "1.0/0.0")]
    [Arguments(NoIeee, "0/0")]
    [Arguments(NoIeee, "1e0 / -0e0")]
    [Arguments(NoIeee, "1e0 // 0")]
    [Arguments(NoIeee, "1 % 0e0")]
    [Arguments(NoIeee, "mod(1e0,0)")]
    [Arguments(NoIeee, "fdiv(1,0)")]
    [Arguments(NoIeee, "fmod(1,0)")]
    [Arguments(Strict, "5//0")]
    [Arguments(Strict, "5%0")]
    [Arguments(Strict, "divide(1e0,0)")]
    [Arguments(Strict, "mod(5,0)")]
    [Arguments(Strict, "5::BIGNUM // 0::BIGNUM")]
    [Arguments(Strict, "1::DECIMAL(38,2) % 0::DECIMAL(38,2)")]
    public async Task ZeroErrors(string setting, string expression)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(setting, default);
        await Assert.That(async () => await ScalarAsync(database, expression)).Throws<DivideByZeroException>();
        await Assert.That(await ScalarAsync(database, $"TRY({expression})")).IsNull();
        await Assert.That(async () => await ScalarAsync(database, "TRY(divide(1))")).Throws<FormatException>();
        await Assert.That(await ScalarAsync(database, "2 / 2")).IsEqualTo(1D);
    }

    /// <summary>Integer mode rewrites numeric slash before binding and preserves interval scaling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundMode()
    {
        var database = new Database();
        const string sql = "SELECT -7 / 2 AS q, typeof(7 / 2) AS t, 1 / 0 AS z FROM range(1)";
        var ordinary = database.Current.QuerySql(sql, default);
        _ = await database.ExecuteSqlAsync(IntegerMode, default);
        var integer = database.Current.QuerySql(sql, default);
        await Assert.That(await ScalarAsync(database, "INTERVAL '2 days' / 2 = INTERVAL '1 day'") is true).IsTrue();
        const double half = 0.5;
        await Assert.That(await ScalarAsync(database, "1.0 / 2")).IsEqualTo(half);
        _ = await database.ExecuteSqlAsync(Strict, default);
        var failure = database.Current.QuerySql(sql, default);
        _ = await database.ExecuteSqlAsync("RESET integer_division", default);
        _ = await database.ExecuteSqlAsync("RESET arithmetic_profile", default);
        var floating = await ordinary.SingleAsync();
        var truncated = await integer.SingleAsync();
        const int quotient = -3;
        const double ratio = -3.5;
        await Assert.That(floating["q"]).IsEqualTo(ratio);
        await Assert.That(floating["t"]).IsEqualTo("DOUBLE");
        await Assert.That(floating["z"]).IsEqualTo(double.PositiveInfinity);
        await Assert.That(truncated["q"]).IsEqualTo(quotient);
        await Assert.That(truncated["t"]).IsEqualTo("INTEGER");
        await Assert.That(truncated["z"]).IsNull();
        await Assert.That(async () => await failure.SingleAsync()).Throws<DivideByZeroException>();
    }

    /// <summary>SQL nulls propagate before zero checks and the two zero policies remain independent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentPolicies()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(NoIeee, default);
        _ = await database.ExecuteSqlAsync("CREATE TABLE checked_values (i INTEGER CHECK (i / 0 > 0))", default);
        foreach (var expression in new[] { "NULL / 0", "1 / NULL", "5 // 0", "5 % 0", "divide(1,0)", "mod(1,0)" })
        {
            await Assert.That(await ScalarAsync(database, expression)).IsNull();
        }

        _ = await database.ExecuteSqlAsync(Strict, default);
        _ = await database.ExecuteSqlAsync("RESET ieee_floating_point_ops", default);
        _ = await database.ExecuteSqlAsync("CREATE TABLE checked_mod (i INTEGER CHECK (i % 0 IS NULL))", default);
        _ = await database.ExecuteSqlAsync("INSERT INTO checked_mod VALUES (1)", default);
        await Assert.That(await ScalarAsync(database, "-1/0")).IsEqualTo(double.NegativeInfinity);
        await Assert.That(await ScalarAsync(database, "isnan(0/0)") is true).IsTrue();
        await Assert.That(await ScalarAsync(database, "isnan(1e0 % 0)") is true).IsTrue();
        await Assert.That(await ScalarAsync(database, "mod(7,2)")).IsEqualTo(1);
        await Assert.That(await ScalarAsync(database, "5::DECIMAL(38,2) % 2")).IsEqualTo(1M);
    }

    /// <summary>Stored checks use default arithmetic on creation, journal replay and checkpoint reopen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaRecovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "division.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), default))
            {
                await file.CheckpointAsync(default);
                _ = await file.ExecuteSqlAsync(IntegerMode, default);
                _ = await file.ExecuteSqlAsync("CREATE TABLE t (n INTEGER CHECK (n/2 > 1))", default);
                _ = await file.ExecuteSqlAsync("INSERT INTO t VALUES (3)", default);
            }

            await using (var replay = await DatabaseFile.OpenAsync(path, new(), default))
            {
                _ = await replay.ExecuteSqlAsync("INSERT INTO t VALUES (3)", default);
                await replay.CheckpointAsync(default);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), default);
            const int count = 2;
            await Assert.That(await recovered.Current.QuerySql("SELECT n FROM t", default).CountAsync()).IsEqualTo(count);
            await Assert.That(async () => await recovered.ExecuteSqlAsync("INSERT INTO t VALUES (2)", default)).Throws<InvalidOperationException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reads one scalar result.</summary>
    /// <param name="database">Session.</param>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Projected value.</returns>
    private static async Task<object?> ScalarAsync(Database database, string expression) =>
        (await database.Current.QuerySql($"SELECT {expression} AS v", default).SingleAsync())["v"];
}
