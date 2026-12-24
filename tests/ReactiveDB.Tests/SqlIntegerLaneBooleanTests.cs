// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct Boolean and mixed integer keys across SQL execution modes.</summary>
public sealed class SqlIntegerLaneBooleanTests
{
    /// <summary>The lowering for a direct distinct projection.</summary>
    private const string DistinctProjection = "scan, distinct, projection";

    /// <summary>Compares nullable Boolean keys and verifies all three values survive distinct elimination.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task DistinctNullableBooleansMatchAllExecutionModes()
    {
        const string Expected = "flag=:;\nflag=Boolean:True;\nflag=Boolean:False;";
        var database = await CreateDatabaseAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT DISTINCT flag FROM t", DistinctProjection);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries)).IsEquivalentTo(Expected.Split('\n'));
    }

    /// <summary>Compares mixed key orderings, null positions, duplicates and integer extrema.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task DistinctMixedKeysMatchAllExecutionModes()
    {
        var database = await CreateDatabaseAsync();
        foreach (var (sql, expected) in MixedKeyCases())
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, DistinctProjection);
            await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                .IsEquivalentTo(expected.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
    }

    /// <summary>Supplies distinct projections with Boolean and integer keys in different positions.</summary>
    /// <returns>The SQL and expected rendered rows for each projection.</returns>
    private static IEnumerable<(string Sql, string Expected)> MixedKeyCases()
    {
        yield return ("SELECT DISTINCT flag, a, b FROM t", """
            flag=:;a=:;b=:;
            flag=Boolean:True;a=Int32:-2147483648;b=Int64:-9223372036854775808;
            flag=Boolean:False;a=Int32:2147483647;b=Int64:9223372036854775807;
            flag=Boolean:True;a=Int32:0;b=Int64:0;
            flag=Boolean:False;a=Int32:0;b=Int64:0;
            flag=:;a=Int32:0;b=Int64:0;
            flag=Boolean:True;a=:;b=Int64:9223372036854775807;
            flag=Boolean:False;a=Int32:-2147483648;b=:;
            """);
        yield return ("SELECT DISTINCT b, flag, a FROM t", """
            b=:;flag=:;a=:;
            b=Int64:-9223372036854775808;flag=Boolean:True;a=Int32:-2147483648;
            b=Int64:9223372036854775807;flag=Boolean:False;a=Int32:2147483647;
            b=Int64:0;flag=Boolean:True;a=Int32:0;
            b=Int64:0;flag=Boolean:False;a=Int32:0;
            b=Int64:0;flag=:;a=Int32:0;
            b=Int64:9223372036854775807;flag=Boolean:True;a=:;
            b=:;flag=Boolean:False;a=Int32:-2147483648;
            """);
    }

    /// <summary>Creates nullable Boolean, integer and bigint values with duplicate keys and boundaries.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateDatabaseAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (flag BOOLEAN, a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL, NULL), (NULL, NULL, NULL), "
            + "(TRUE, -2147483648, -9223372036854775808), (TRUE, -2147483648, -9223372036854775808), "
            + "(FALSE, 2147483647, 9223372036854775807), (TRUE, 0, 0), (FALSE, 0, 0), "
            + "(NULL, 0, 0), (TRUE, NULL, 9223372036854775807), (FALSE, -2147483648, NULL)",
            CancellationToken.None);
        return database;
    }
}
