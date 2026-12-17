// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric set column domains.</summary>
public sealed class SqlSetNumericTests
{
    /// <summary>Checks declaration reconciliation.</summary>
    /// <param name="left">First declaration.</param>
    /// <param name="right">Second declaration.</param>
    /// <param name="expected">Common declaration.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments(null, "INTEGER", null)]
    [Arguments("INTEGER", null, null)]
    [Arguments("NULL", "INTEGER", "INTEGER")]
    [Arguments("INTEGER", "NULL", "INTEGER")]
    [Arguments("VARCHAR", "VARCHAR", "VARCHAR")]
    [Arguments("VARCHAR", "INTEGER", "VARCHAR")]
    [Arguments("INTEGER[]", "INTEGER", null)]
    [Arguments("INTEGER", "INTEGER[]", null)]
    [Arguments("INTEGER[][]", "INTEGER[]", null)]
    [Arguments("INTEGER[3][2]", "BIGINT[4][2]", "BIGINT[4][2]")]
    [Arguments("STRUCT(k INTEGER)", "STRUCT(k INTEGER[])", null)]
    [Arguments("STRUCT(k INTEGER)", "INTEGER", null)]
    [Arguments("INTEGER", "STRUCT(k INTEGER)", null)]
    [Arguments("UUID", "VARCHAR", "UUID")]
    [Arguments("VARCHAR", "BLOB", "BLOB")]
    [Arguments("INT1", "TINYINT", "TINYINT")]
    [Arguments("INT2", "SMALLINT", "SMALLINT")]
    [Arguments("INT4", "INTEGER", "INTEGER")]
    [Arguments("INT8", "BIGINT", "BIGINT")]
    [Arguments("INT128", "HUGEINT", "HUGEINT")]
    [Arguments("UTINYINT", "TINYINT", "SMALLINT")]
    [Arguments("USMALLINT", "SMALLINT", "INTEGER")]
    [Arguments("UINTEGER", "INTEGER", "BIGINT")]
    [Arguments("UBIGINT", "BIGINT", "HUGEINT")]
    [Arguments("INTEGER", "UBIGINT", "HUGEINT")]
    [Arguments("UTINYINT", "BIGINT", "BIGINT")]
    [Arguments("UINT32", "UINTEGER", "UINTEGER")]
    [Arguments("UINT64", "UBIGINT", "UBIGINT")]
    [Arguments("DECIMAL(8,2)", "DECIMAL(9,4)", "DECIMAL(10,4)")]
    [Arguments("DECIMAL(8)", "INTEGER", "DECIMAL(10,0)")]
    [Arguments("DECIMAL", "NUMERIC", "DECIMAL(18,3)")]
    [Arguments("DECIMAL(28,20)", "BIGINT", "DECIMAL(28,20)")]
    [Arguments("UBIGINT", "DECIMAL(10,2)", "DECIMAL(22,2)")]
    [Arguments("INTEGER", "REAL", "REAL")]
    [Arguments("INTEGER", "DOUBLE", "DOUBLE")]
    [Arguments("FLOAT", "REAL", "REAL")]
    [Arguments("REAL", "INTEGER", "REAL")]
    [Arguments("DOUBLE", "BIGINT", "DOUBLE")]
    public async Task CommonDomains(string? left, string? right, string? expected) =>
        await Assert.That(SqlSetType.Common(left, right)).IsEqualTo(expected);
}
