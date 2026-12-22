// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mathematical result declarations without non-null samples.</summary>
public sealed class NumericEmptySchemaTests
{
    /// <summary>The dynamic wide integer operand.</summary>
    private static readonly Int128 Two = 2;

    /// <summary>Checks scalar and grouped mathematical declarations on empty and all-null wide inputs.</summary>
    /// <param name="inputType">Declared wide input type.</param>
    /// <param name="expression">Mathematical projection.</param>
    /// <param name="expected">Expected result declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("HUGEINT", "abs(n)", "HUGEINT")]
    [Arguments("BIGINT", "abs(n)", "BIGINT")]
    [Arguments("FLOAT", "fdiv(n,2)", "REAL")]
    [Arguments("REAL", "fmod(2,n)", "REAL")]
    [Arguments("INTEGER", "fdiv(n,1::DOUBLE)", "DOUBLE")]
    [Arguments("INTEGER", "gcd(n,2::HUGEINT)", "HUGEINT")]
    [Arguments("UHUGEINT", "abs(n)", "UHUGEINT")]
    [Arguments("BIGNUM", "abs(n)", "BIGNUM")]
    [Arguments("HUGEINT", "sqrt(n)", "DOUBLE")]
    [Arguments("UINT128", "abs(n)", "UHUGEINT")]
    [Arguments("FLOAT4", "fdiv(n,1::FLOAT8)", "DOUBLE")]
    [Arguments("INTEGER", "fmod(n,2::DECIMAL(5,1))", "DOUBLE")]
    [Arguments("HUGEINT", "sin(n)", "DOUBLE")]
    [Arguments("HUGEINT", "exp(n)", "DOUBLE")]
    [Arguments("HUGEINT", "ln(n)", "DOUBLE")]
    [Arguments("HUGEINT", "power(n,2)", "DOUBLE")]
    [Arguments("HUGEINT", "factorial(n)", "HUGEINT")]
    [Arguments("BIGNUM", "factorial(n)", "BIGNUM")]
    [Arguments("HUGEINT", "gcd(n,CAST(2 AS HUGEINT))", "HUGEINT")]
    [Arguments("UHUGEINT", "gcd(n,CAST(2 AS UHUGEINT))", "UHUGEINT")]
    [Arguments("BIGNUM", "lcm(n,CAST(2 AS BIGNUM))", "BIGNUM")]
    [Arguments("INTEGER", "gcd(n,2)", "BIGINT")]
    [Arguments("INTEGER", "factorial(n)", "HUGEINT")]
    [Arguments("UHUGEINT", "factorial(n)", "BIGNUM")]
    [Arguments("INTEGER", "binom(n,2)", "HUGEINT")]
    [Arguments("UHUGEINT", "binom(n,CAST(2 AS UHUGEINT))", "BIGNUM")]
    [Arguments("HUGEINT", "gcd(n,CAST(2 AS UHUGEINT))", "BIGNUM")]
    public async Task MathematicalDeclarations(string inputType, string expression, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE source (g INTEGER, n {inputType})", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE scalar_empty AS SELECT {expression} AS value FROM source", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE grouped_empty AS SELECT MAX({expression}) AS value FROM source GROUP BY g", token);
        await CheckTypeAsync(db, "scalar_empty", expected);
        await CheckTypeAsync(db, "grouped_empty", expected);
        var empty = await db.Current.QuerySql("SELECT value FROM grouped_empty", token).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (1,NULL)", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE scalar_null AS SELECT {expression} AS value FROM source", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE grouped_null AS SELECT MAX({expression}) AS value FROM source GROUP BY g", token);
        await CheckTypeAsync(db, "scalar_null", expected);
        await CheckTypeAsync(db, "grouped_null", expected);
        var scalar = await db.Current.QuerySql("SELECT value FROM scalar_null", token).SingleAsync();
        var grouped = await db.Current.QuerySql("SELECT value FROM grouped_null", token).SingleAsync();
        await Assert.That(scalar["value"]).IsNull();
        await Assert.That(grouped["value"]).IsNull();
    }

    /// <summary>Unknown operand readers retain runtime dispatch without an invented integer width.</summary>
    /// <param name="name">Integer mathematical function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FACTORIAL")]
    [Arguments("GCD")]
    [Arguments("BINOM")]
    public async Task DynamicOperandsRetainFallback(string name)
    {
        List<Func<object, object?>> operands = [static _ => Two];
        if (name != "FACTORIAL")
        {
            operands.Add(static _ => Two);
        }

        var read = SqlIntegerMath.Bind(name, operands)!;
        await Assert.That(SqlTypeInspection.Declaration(read)).IsNull();
        var result = read(new());
        await Assert.That(result).IsNotNull();
    }

    /// <summary>Numeric metadata feeds inspection, implicit casts and remapping without reading arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredOperations()
    {
        const string sql = "SELECT get_type(sin(0)), can_cast_implicitly(abs(1),2), can_cast_implicitly(1,abs(2)), remap_struct(1, ABS(1), NULL, NULL)";
        await GroupingAssertions.CheckAsync(sql, [[SqlLogicalType.Parse("DOUBLE"), true, true, 1]]);
    }

    /// <summary>Retains runtime list inference when a projection has no declared type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RuntimeList()
    {
        var database = new Database();
        const string sql = "CREATE TABLE computed AS SELECT list(abs(n)) AS results FROM (VALUES (1.5)) AS t(n)";
        _ = await database.ExecuteSqlAsync(sql, CancellationToken.None);
        const decimal expected = 1.5M;
        var row = await database.Current.QuerySql("SELECT results[1] AS first_item FROM computed", CancellationToken.None).SingleAsync();
        await Assert.That(row["first_item"]).IsEqualTo(expected);
    }

    /// <summary>Checks a single projected CTAS column declaration.</summary>
    /// <param name="db">Fixture database.</param>
    /// <param name="table">Created result table.</param>
    /// <param name="expected">Expected SQL declaration.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckTypeAsync(Database db, string table, string expected)
    {
        var described = await db.Current.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
        await Assert.That(described["column_type"]).IsEqualTo(expected);
    }
}
