// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical type inspection without evaluating inspected expressions.</summary>
public sealed class GetTypeTests
{
    /// <summary>Canonical floating point type.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Canonical UUID type.</summary>
    private const string Identifier = "UUID";

    /// <summary>Rows used to verify metadata inspection never invokes mapped accessors.</summary>
    private static readonly int[] InputValues = [1];

    /// <summary>Checks literals, nested metadata, typed nulls, and failed conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Declarations()
    {
        var rows = await new Database().Current.QuerySql(
            "SELECT get_type(1) AS i, get_type(1.23) AS d, get_type(NULL) AS n, "
            + "get_type(CAST('bad' AS SMALLINT)) AS s, get_type(NULL::INT[]) AS l, "
            + "get_type(get_type(1)) AS t, get_type(struct_pack(x := 1)) AS r, typeof(get_type(1)) AS label",
            CancellationToken.None).SingleAsync();
        await Assert.That(rows["label"]).IsEqualTo("TYPE");
        await Assert.That(rows["i"]).IsEqualTo(SqlLogicalType.Parse("INTEGER"));
        await Assert.That(rows["d"]).IsEqualTo(SqlLogicalType.Parse("DECIMAL(3,2)"));
        await Assert.That(rows["n"]).IsEqualTo(SqlLogicalType.Parse("NULL"));
        await Assert.That(rows["s"]).IsEqualTo(SqlLogicalType.Parse("SMALLINT"));
        await Assert.That(rows["l"]).IsEqualTo(SqlLogicalType.Parse("INTEGER[]"));
        await Assert.That(rows["t"]).IsEqualTo(SqlLogicalType.Parse("TYPE"));
        await Assert.That(rows["r"]).IsEqualTo(SqlLogicalType.Parse("STRUCT(x INTEGER)"));
    }

    /// <summary>Checks arithmetic and volatile result metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VolatileAndArithmetic()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT get_type(random()), get_type(uuid()), get_type(uuidv4()), get_type(uuidv7()), "
            + "get_type(gen_random_uuid()), get_type(1+2), get_type(1/0), get_type(1^2), get_type(1**2), get_type(-random()), get_type(-NULL)",
            [[SqlLogicalType.Parse(Double), SqlLogicalType.Parse(Identifier), SqlLogicalType.Parse(Identifier),
            SqlLogicalType.Parse(Identifier), SqlLogicalType.Parse(Identifier), SqlLogicalType.Parse("INTEGER"),
            SqlLogicalType.Parse(Double), SqlLogicalType.Parse(Double), SqlLogicalType.Parse(Double), SqlLogicalType.Parse(Double), SqlLogicalType.Parse("NULL")]]);
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE SEQUENCE counter", CancellationToken.None);
        await GroupingAssertions.CheckAsync("SELECT get_type(error('unexecuted'))", [[SqlLogicalType.Parse("NULL")]]);
        var rows = await database.ExecuteReturningAsync("SELECT get_type(nextval('counter')) AS t, nextval('counter') AS n", CancellationToken.None);
        var row = rows[0];
        await Assert.That(row["t"]).IsEqualTo(SqlLogicalType.Parse("BIGINT"));
        await Assert.That(row["n"]).IsEqualTo(1L);
    }

    /// <summary>Checks decimal operator precision, scale and wide arithmetic boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalArithmetic()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT get_type(1.23 + 4.5), get_type(1.23 - 4.5), get_type(1.23 * 4.5), "
            + "get_type(1.23 % 4.5), get_type(1.23 // 4.5), get_type(1.23 / 4.5), get_type(1.23 + 1), "
            + "get_type(NULL::DECIMAL(18,0) + NULL::DECIMAL(18,0)), "
            + "get_type(NULL::DECIMAL(20,0) * NULL::DECIMAL(20,0)), "
            + "get_type(NULL::DECIMAL(18,9) * NULL::DECIMAL(18,9)), "
            + "get_type(NULL::DECIMAL(18,0) * NULL::DECIMAL(18,0)), "
            + "get_type(NULL::DECIMAL(18,18) + NULL::DECIMAL(18,18))",
            [[SqlLogicalType.Parse("DECIMAL(4,2)"), SqlLogicalType.Parse("DECIMAL(4,2)"),
            SqlLogicalType.Parse("DECIMAL(5,3)"), SqlLogicalType.Parse("DECIMAL(3,2)"),
            SqlLogicalType.Parse(Double), SqlLogicalType.Parse(Double), SqlLogicalType.Parse("DECIMAL(13,2)"),
            SqlLogicalType.Parse("DECIMAL(18,0)"), SqlLogicalType.Parse("DECIMAL(38,0)"),
            SqlLogicalType.Parse("DECIMAL(36,18)"), SqlLogicalType.Parse("DECIMAL(18,0)"),
            SqlLogicalType.Parse("DECIMAL(18,18)")]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT get_type(NULL::DECIMAL(28,28) * NULL::DECIMAL(28,28))",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Checks declared columns remain stable across null and non-null rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Columns()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE typed(i SMALLINT)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO typed VALUES(NULL),(2)", CancellationToken.None);
        var rows = await database.Current.QuerySql("SELECT get_type(i) AS t FROM typed", CancellationToken.None).ToArrayAsync();
        const int expected = 2;
        await Assert.That(rows.Length).IsEqualTo(expected);
        foreach (var row in rows)
        {
            await Assert.That(row["t"]).IsEqualTo(SqlLogicalType.Parse("SMALLINT"));
        }
    }

    /// <summary>Checks concatenation declarations and results for scalar operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Concatenation()
    {
        var text = SqlLogicalType.Parse("VARCHAR");
        await GroupingAssertions.CheckAsync(
            "SELECT get_type('a' || 'b'), 'a' || 'b', get_type(1 || 2), 1 || 2",
            [[text, "ab", text, "12"]]);
    }

    /// <summary>Known text and length results are available even without a value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextAndLengthDeclarations()
    {
        var text = SqlLogicalType.Parse("VARCHAR");
        var size = SqlLogicalType.Parse("BIGINT");
        await GroupingAssertions.CheckAsync(
            "SELECT get_type(upper('x')), get_type(lower(NULL)), get_type(length(NULL)), get_type(bit_length(NULL))",
            [[text, text, size, size]]);
    }

    /// <summary>Rejects invalid arity and absent metadata without reading user expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT get_type()", "SELECT get_type(1,2)", "SELECT get_type(abs(1.5))",
            "SELECT get_type([1] + 1)", "SELECT get_type('a' + 'b')", "SELECT get_type(-'text')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        var read = false;
        object? Read(int value)
        {
            read = true;
            return value;
        }

        var columns = new Dictionary<string, Func<int, object?>> { ["value"] = Read };
        var source = InputValues.ToAsyncEnumerable();
        await Assert.That(async () => await source.QuerySql("SELECT get_type(value + 1) FROM source", columns).SingleAsync()).Throws<FormatException>();
        await Assert.That(async () => await source.QuerySql("SELECT get_type(1 + value) FROM source", columns).SingleAsync()).Throws<FormatException>();
        await Assert.That(async () => await source.QuerySql("SELECT get_type(-value) FROM source", columns).SingleAsync()).Throws<FormatException>();
        await Assert.That(read).IsFalse();
    }
}
