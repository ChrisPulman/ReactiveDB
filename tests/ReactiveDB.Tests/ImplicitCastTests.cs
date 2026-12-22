// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declaration-based implicit conversion queries.</summary>
public sealed class ImplicitCastTests
{
    /// <summary>Shared SQL test declaration.</summary>
    private const string IntegerName = "INTEGER";

    /// <summary>Shared SQL test declaration.</summary>
    private const string IntegerList = "INTEGER[]";

    /// <summary>Shared SQL test declaration.</summary>
    private const string IntegerStruct = "STRUCT(a INTEGER)";

    /// <summary>Shared SQL test declaration.</summary>
    private const string IntegerArray = "INTEGER[2]";

    /// <summary>Shared SQL test declaration.</summary>
    private const string TextName = "VARCHAR";

    /// <summary>Shared SQL test declaration.</summary>
    private const string BigintList = "BIGINT[]";

    /// <summary>Checks public SQL binding, null types and unevaluated expressions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Queries()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT can_cast_implicitly(1::INTEGER, NULL::BIGINT), "
            + "can_cast_implicitly(NULL::BIGINT, 1::INTEGER), can_cast_implicitly(NULL, 1), can_cast_implicitly(1, NULL), "
            + "can_cast_implicitly('3', 3), can_cast_implicitly(CAST('bad' AS INTEGER), NULL::BIGINT)",
            [[true, false, true, false, false, true]]);
        await GroupingAssertions.CheckAsync(
            "SELECT can_cast_implicitly(a,b), can_cast_implicitly(b,a) FROM (SELECT NULL::INTEGER AS a, NULL::BIGINT AS b) t",
            [[true, false]]);
        await GroupingAssertions.CheckAsync(
            "SELECT can_cast_implicitly(CASE WHEN true THEN 1::SMALLINT ELSE 2::INTEGER END, NULL::BIGINT), "
            + "can_cast_implicitly([1::INTEGER], [2::BIGINT]), can_cast_implicitly(can_cast_implicitly(1, 2), true)",
            [[true, true, true]]);
    }

    /// <summary>Checks the complete numeric conversion matrix independently of values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NumericMatrix()
    {
        string[] types = ["TINYINT", "SMALLINT", IntegerName, "BIGINT", "HUGEINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", "REAL", "DOUBLE", "DECIMAL(18,3)"];
        string[] allowed =
        [
            "TINYINT SMALLINT INTEGER BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "SMALLINT INTEGER BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "INTEGER BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "UTINYINT USMALLINT UINTEGER UBIGINT SMALLINT INTEGER BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "USMALLINT UINTEGER UBIGINT INTEGER BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "UINTEGER UBIGINT BIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "UBIGINT HUGEINT REAL DOUBLE DECIMAL(18,3)",
            "REAL DOUBLE",
            "DOUBLE",
            "DECIMAL(18,3) REAL DOUBLE",
        ];
        for (var source = 0; source < types.Length; source++)
        {
            foreach (var target in types)
            {
                await Assert.That(SqlImplicitCast.Allows(types[source], target)).IsEqualTo(allowed[source].Split(' ').Contains(target, StringComparer.Ordinal));
            }
        }
    }

    /// <summary>Checks recursive types and scalar exclusions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedTypes()
    {
        (string Source, string Target, bool Expected)[] cases =
        [
            ("NULL", "NULL", true), ("INT", IntegerName, true),
            ("DECIMAL(18,3)", "DECIMAL(4,1)", true), ("DECIMAL(4,1)", IntegerName, false),
            ("DATE", "TIMESTAMP", true), ("DATE", "TIME", false), ("TIMESTAMP", "DATE", false),
            ("BOOLEAN", IntegerName, false), (IntegerName, TextName, false), (TextName, IntegerName, false),
            ("BLOB", TextName, false), ("UUID", TextName, false),
            (IntegerList, BigintList, true), (BigintList, IntegerList, false),
            (IntegerArray, BigintList, true), (IntegerList, "BIGINT[2]", true),
            (IntegerArray, "BIGINT[2]", true), (IntegerArray, "BIGINT[3]", false),
            ("INTEGER[][]", "BIGINT[][]", true), (IntegerList, IntegerName, false), (IntegerName, IntegerList, false),
            ("STRUCT(a INTEGER,b VARCHAR)", "STRUCT(B TEXT,A BIGINT)", true),
            (IntegerStruct, "STRUCT(a INTEGER,b INTEGER)", false),
            (IntegerStruct, "STRUCT(b INTEGER)", false),
            ("STRUCT(a BIGINT)", IntegerStruct, false),
            (IntegerStruct, IntegerName, false), (IntegerName, IntegerStruct, false),
            ("STRUCT(a INTEGER)[]", "STRUCT(a BIGINT)[]", true),
        ];
        foreach (var item in cases)
        {
            await Assert.That(SqlImplicitCast.Allows(item.Source, item.Target)).IsEqualTo(item.Expected);
        }
    }

    /// <summary>Rejects invalid signatures and missing declarations at bind time.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        string[] queries = ["SELECT can_cast_implicitly()", "SELECT can_cast_implicitly(1)", "SELECT can_cast_implicitly(1,2,3)",
            "SELECT can_cast_implicitly(abs(1.5),2)", "SELECT can_cast_implicitly(1,abs(2.5))"];
        foreach (var sql in queries)
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
