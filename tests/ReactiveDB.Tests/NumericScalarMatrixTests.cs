// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the MATH-07 through MATH-13 scalar acceptance vectors and declarations.</summary>
public sealed class NumericScalarMatrixTests
{
    /// <summary>Value Column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Expected seven.</summary>
    private const int Seven = 7;

    /// <summary>Expected four.</summary>
    private const int Four = 4;

    /// <summary>Expected two.</summary>
    private const int Two = 2;

    /// <summary>Expected samples.</summary>
    private const int Samples = 32;

    /// <summary>Big Type.</summary>
    private const string BigType = "BIGINT";

    /// <summary>Expected coalesce.</summary>
    private const string Coalesce = "coalesce(n,n)";

    /// <summary>Expected greatest.</summary>
    private const string Greatest = "greatest(n,n)";

    /// <summary>Expected conditional.</summary>
    private const string Conditional = "if(NULL,n,n)";

    /// <summary>Case Expression.</summary>
    private const string CaseExpression = "CASE WHEN TRUE THEN n ELSE n END";

    /// <summary>Checks the exact Boolean, conditional and inspection acceptance vectors.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExactAcceptanceVectors()
    {
        await GroupingAssertions.CheckAsync("SELECT FALSE AND NULL, TRUE OR NULL, NOT NULL, NULL IS NOT DISTINCT FROM NULL", [[false, true, null, true]]);
        await GroupingAssertions.CheckAsync("SELECT coalesce(NULL,7), nullif(7,7), greatest(NULL,4,2), if(NULL,1,2)", [[Seven, null, Four, Two]]);
        await GroupingAssertions.CheckAsync("SELECT CASE WHEN TRUE THEN 1 ELSE error('unselected') END", [[1]]);
        await GroupingAssertions.CheckAsync("SELECT typeof(NULL::DECIMAL(18,4)), can_cast_implicitly(1::INTEGER,1::BIGINT)", [["DECIMAL(18,4)", true]]);
        await GroupingAssertions.CheckAsync("SELECT md5(''), sha256('')", [["d41d8cd98f00b204e9800998ecf8427e", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"]]);
    }

    /// <summary>Retains each numeric domain in null, empty and populated conditional projections.</summary>
    /// <param name="type">Numeric input and result declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("TINYINT")]
    [Arguments("SMALLINT")]
    [Arguments("INTEGER")]
    [Arguments(BigType)]
    [Arguments("UTINYINT")]
    [Arguments("USMALLINT")]
    [Arguments("UINTEGER")]
    [Arguments("UBIGINT")]
    [Arguments("HUGEINT")]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    [Arguments("REAL")]
    [Arguments("DOUBLE")]
    [Arguments("DECIMAL(18,4)")]
    public async Task ConditionalInputTypes(string type)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE scalar_source(n {type})", CancellationToken.None);
        foreach (var expression in new[] { Coalesce, "nullif(n,n)", Conditional, CaseExpression, Greatest })
        {
            await CheckDeclaration(database, expression, type);
            var empty = await database.Current.QuerySql($"SELECT {expression} AS value FROM scalar_source", CancellationToken.None).ToArrayAsync();
            await Assert.That(empty).IsEmpty();
        }

        _ = await database.ExecuteSqlAsync("INSERT INTO scalar_source VALUES (NULL)", CancellationToken.None);
        foreach (var expression in new[] { Coalesce, "nullif(n,n)", Conditional, CaseExpression, Greatest })
        {
            await CheckDeclaration(database, expression, type);
            var row = await database.Current.QuerySql($"SELECT {expression} AS value FROM scalar_source", CancellationToken.None).SingleAsync();
            await Assert.That(row[ValueColumn]).IsNull();
        }

        _ = await database.ExecuteSqlAsync("DELETE FROM scalar_source", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO scalar_source VALUES (1)", CancellationToken.None);
        foreach (var expression in new[] { Coalesce, Conditional, CaseExpression, Greatest })
        {
            await CheckDeclaration(database, expression, type);
            var row = await database.Current.QuerySql($"SELECT {expression} = n AS equal_value FROM scalar_source", CancellationToken.None).SingleAsync();
            await Assert.That((bool)row["equal_value"]!).IsTrue();
        }
    }

    /// <summary>Preserves extrema promotion even when the wider operand is null.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypedNullExtremaPromotion() => GroupingAssertions.CheckAsync(
        "SELECT typeof(greatest(1::INTEGER,NULL::BIGINT)), typeof(greatest(NULL::BIGINT,1::INTEGER)), typeof(greatest(NULL::BIGINT,NULL::INTEGER))",
        [[BigType, BigType, BigType]]);

    /// <summary>Projection types must not force conversion of previously valid lazy text fallbacks.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LazyTextFallbacks()
    {
        const string text = "ok";
        await GroupingAssertions.CheckAsync(
            "SELECT if(false,sign(1),'ok'), if(false,1 // 0,'ok'), if(false,bit_count(1),'ok'), if(false,round(2.5),'ok'), if(false,1!,'ok'), if(false,greatest(1,2),'ok')",
            [[text, text, text, text, text, text]]);
        await GroupingAssertions.CheckAsync("SELECT typeof(NULL::INTEGER % 1), typeof(1::INTEGER / 2), typeof(sign(NULL::INTEGER))", [["INTEGER", "DOUBLE", "TINYINT"]]);
    }

    /// <summary>Retains value inference for lists of expressions without a fixed element declaration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DynamicNumericList()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE result AS SELECT list(~n) AS items FROM (VALUES (0)) t(n)", token);
        var row = await database.Current.QuerySql("SELECT items[1] AS v FROM result", token).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(-1);
    }

    /// <summary>Checks mixed extrema with an untyped null alongside both integral domains.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedExtrema()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(NULL,1::BIGINT,1), least(NULL,1::HUGEINT,1), least(NULL,1,1::HUGEINT), greatest(NULL,1::BIGNUM,1), greatest(NULL,1,1::BIGNUM)",
            [[1L, (Int128)1, (Int128)1, System.Numerics.BigInteger.One, System.Numerics.BigInteger.One]]);
        await GroupingAssertions.CheckAsync("SELECT typeof(abs(NULL::DECIMAL(8,2))), abs(1::TINYINT), ceil(1::REAL)", [["DECIMAL(8,2)", 1D, 1F]]);
    }

    /// <summary>Does not execute overflowing unselected conditional branches.</summary>
    /// <param name="expression">Lazy expression with an overflowing conversion.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("CASE WHEN TRUE THEN 1::TINYINT ELSE 128::TINYINT END")]
    [Arguments("if(NULL,128::TINYINT,1::TINYINT)")]
    [Arguments("coalesce(1::TINYINT,128::TINYINT)")]
    public async Task LazyOverflow(string expression)
    {
        await GroupingAssertions.CheckAsync($"SELECT {expression} = 1", [[true]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT 128::TINYINT", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks null and empty hash inputs in both supported input domains.</summary>
    /// <param name="type">Hash input declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("VARCHAR")]
    [Arguments("BLOB")]
    public async Task HashInputTypes(string type)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE scalar_source(n {type})", CancellationToken.None);
        foreach (var function in new[] { "md5", "sha256" })
        {
            await CheckDeclaration(database, $"{function}(n)", "VARCHAR");
            var empty = await database.Current.QuerySql($"SELECT {function}(n) FROM scalar_source", CancellationToken.None).ToArrayAsync();
            await Assert.That(empty).IsEmpty();
        }

        await GroupingAssertions.CheckAsync($"SELECT md5(NULL::{type}), sha256(NULL::{type})", [[null, null]]);
        await GroupingAssertions.CheckAsync($"SELECT md5(''::{type}), sha256(''::{type})", [["d41d8cd98f00b204e9800998ecf8427e", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"]]);
    }

    /// <summary>Checks UUID versions and bounds the generated timestamp at millisecond precision.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task GeneratedUuidInterval()
    {
        await GroupingAssertions.CheckAsync("SELECT uuid_extract_version(uuidv4()), uuid_extract_version(uuidv7())", [[Four, Seven]]);
        var before = TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds();
        var row = await new Database().Current.QuerySql("SELECT uuid_extract_timestamp(uuidv7()) AS value", CancellationToken.None).SingleAsync();
        var after = TimeProvider.System.GetUtcNow().ToUnixTimeMilliseconds();
        var timestamp = ((DateTimeOffset)row[ValueColumn]!).ToUnixTimeMilliseconds();
        await Assert.That(timestamp >= before && timestamp <= after).IsTrue();
    }

    /// <summary>Declares nonnumeric scalar results without reading input rows.</summary>
    /// <param name="expression">Scalar expression.</param>
    /// <param name="type">Expected declaration.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("FALSE AND NULL", "BOOLEAN")]
    [Arguments("TRUE OR NULL", "BOOLEAN")]
    [Arguments("NOT NULL::BOOLEAN", "BOOLEAN")]
    [Arguments("NULL IS NOT DISTINCT FROM NULL", "BOOLEAN")]
    [Arguments("uuidv4()", "UUID")]
    [Arguments("uuidv7()", "UUID")]
    [Arguments("uuid_extract_version(NULL::UUID)", "INTEGER")]
    [Arguments("uuid_extract_timestamp(NULL::UUID)", "TIMESTAMP WITH TIME ZONE")]
    [Arguments("typeof(NULL::DECIMAL(18,4))", "VARCHAR")]
    [Arguments("can_cast_implicitly(NULL::INTEGER,NULL::BIGINT)", "BOOLEAN")]
    [Arguments("random()", "DOUBLE")]
    public async Task EmptyScalarDeclarations(string expression, string type)
    {
        var database = new Database();
        var declaration = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS value WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(declaration["column_type"]).IsEqualTo(type);
        var rows = await database.Current.QuerySql($"SELECT {expression} AS value WHERE FALSE", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows).IsEmpty();
    }

    /// <summary>Rejects malformed scalar calls paired with the valid acceptance vectors.</summary>
    /// <param name="expression">Invalid scalar expression.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("coalesce()")]
    [Arguments("greatest()")]
    [Arguments("if(NULL,1)")]
    [Arguments("CASE WHEN TRUE THEN error('selected') ELSE 1 END")]
    [Arguments("md5()")]
    [Arguments("sha256(42)")]
    [Arguments("uuidv4(NULL)")]
    [Arguments("uuidv7(NULL)")]
    [Arguments("typeof()")]
    [Arguments("can_cast_implicitly(1::INTEGER)")]
    [Arguments("random(NULL)")]
    public async Task InvalidScalarCalls(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Repeats an ordered random query on the same connection without coupling its peer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OrderedSeedReplay()
    {
        var database = new Database();
        var peer = new Database();
        const string seed = "SELECT setseed(0.42)";
        const string draw = "SELECT random() AS value FROM range(32) r(i) ORDER BY i";
        _ = await database.Current.QuerySql(seed, CancellationToken.None).ToArrayAsync();
        _ = await peer.Current.QuerySql(seed, CancellationToken.None).ToArrayAsync();
        var first = await database.Current.QuerySql(draw, CancellationToken.None).ToArrayAsync();
        _ = await database.Current.QuerySql(seed, CancellationToken.None).ToArrayAsync();
        var repeated = await database.Current.QuerySql(draw, CancellationToken.None).ToArrayAsync();
        var independent = await peer.Current.QuerySql(draw, CancellationToken.None).ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(Samples);
        await Assert.That(repeated.Length).IsEqualTo(first.Length);
        await Assert.That(independent.Length).IsEqualTo(first.Length);
        for (var index = 0; index < first.Length; index++)
        {
            var sample = (double)first[index][ValueColumn]!;
            await Assert.That(sample >= 0 && sample < 1).IsTrue();
            await Assert.That(repeated[index][ValueColumn]).IsEqualTo(sample);
            await Assert.That(independent[index][ValueColumn]).IsEqualTo(sample);
        }
    }

    /// <summary>Reads the result declaration without supplying a sample row.</summary>
    /// <param name="database">Fixture connection.</param>
    /// <param name="expression">Scalar projection.</param>
    /// <param name="expected">Expected SQL declaration.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckDeclaration(Database database, string expression, string expected)
    {
        var row = await database.Current.QuerySql($"DESCRIBE SELECT {expression} AS value FROM scalar_source", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(expected);
    }
}
