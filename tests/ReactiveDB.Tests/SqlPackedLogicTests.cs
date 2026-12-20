// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies scalar packed BIT logical operations in SQL.</summary>
public sealed class SqlPackedLogicTests
{
    /// <summary>Combines equal-length values without exposing packed padding.</summary>
    /// <param name="left">Left logical bit sequence.</param>
    /// <param name="right">Right logical bit sequence.</param>
    /// <param name="and">Expected intersection.</param>
    /// <param name="or">Expected union.</param>
    /// <param name="xor">Expected exclusive union.</param>
    /// <param name="inverted">Expected complement of the left operand.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("", "", "", "", "", "")]
    [Arguments("1", "0", "0", "1", "1", "0")]
    [Arguments("101010101", "110011001", "100010001", "111011101", "011001100", "010101010")]
    [Arguments("11111111", "00000000", "00000000", "11111111", "11111111", "00000000")]
    public async Task LogicalOperationsPreserveBits(string left, string right, string and, string or, string xor, string inverted)
    {
        var sql = $"SELECT a & b AS i, a | b AS u, XOR(a, b) AS x, ~a AS n FROM (SELECT CAST('{left}' AS BIT) AS a, CAST('{right}' AS BIT) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(BitString.Parse(and));
        await Assert.That(row["u"]).IsEqualTo(BitString.Parse(or));
        await Assert.That(row["x"]).IsEqualTo(BitString.Parse(xor));
        await Assert.That(row["n"]).IsEqualTo(BitString.Parse(inverted));
    }

    /// <summary>Propagates null on either side and through unary complement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullOperandsPropagate()
    {
        const string sql = "SELECT n & b AS a, b & n AS b, n | b AS c, b | n AS d, XOR(n, b) AS e, XOR(b, n) AS f, ~n AS g FROM (SELECT CAST(NULL AS BIT) AS n, CAST('101' AS BIT) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var column in new[] { "a", "b", "c", "d", "e", "f", "g" })
        {
            await Assert.That(row[column]).IsNull();
        }
    }

    /// <summary>Propagates null before validating the other operand's domain.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullPrecedesOperandValidation()
    {
        const string sql = "SELECT CAST(NULL AS BIT) & 1 AS a, 1 | CAST(NULL AS BIT) AS b, XOR(CAST(NULL AS BIT), TRUE) AS c";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsNull();
        await Assert.That(row["b"]).IsNull();
        await Assert.That(row["c"]).IsNull();
    }

    /// <summary>Rejects unequal lengths and operands outside the BIT domain.</summary>
    /// <param name="expression">Invalid SQL expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("CAST('1' AS BIT) & CAST('10' AS BIT)")]
    [Arguments("CAST('1' AS BIT) | CAST('10' AS BIT)")]
    [Arguments("XOR(CAST('1' AS BIT), CAST('10' AS BIT))")]
    [Arguments("CAST('1' AS BIT) & 1")]
    [Arguments("1 & CAST('1' AS BIT)")]
    [Arguments("CAST('1' AS BIT) | '1'")]
    [Arguments("'1' | CAST('1' AS BIT)")]
    [Arguments("XOR(CAST('1' AS BIT), TRUE)")]
    [Arguments("XOR(TRUE, CAST('1' AS BIT))")]
    public async Task IncompatibleOperandsThrow(string expression)
    {
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Composes nested operations while retaining logical width.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedOperationsCompose()
    {
        const string sql = "SELECT XOR(~(a & b), a | b) AS result FROM (SELECT CAST('101010101' AS BIT) AS a, CAST('110011001' AS BIT) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(BitString.Parse("100110011"));
    }
}

