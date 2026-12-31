// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the implemented portion of the type and function conformance inventory.</summary>
public sealed class TypeFunctionConformanceTests
{
    /// <summary>Checks an inventory case with a single scalar result.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query returning one value.</param>
    /// <param name="expected">Expected value and CLR type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-ARITHMETIC", "SELECT add(2147483648, 2)", 2_147_483_650L)]
    [Arguments("R15-ARITHMETIC", "SELECT subtract(6, 9)", -3)]
    [Arguments("R15-ARITHMETIC", "SELECT multiply(6, 9)", 54)]
    [Arguments("R15-ARITHMETIC", "SELECT multiply(NULL, 9)", null)]
    [Arguments("R15-BITWISE", "SELECT CAST(XOR('101'::BIT, '110'::BIT) AS VARCHAR)", "011")]
    [Arguments("R15-BITWISE", "SELECT BIT_LENGTH('000011111'::BIT << 4)", 9L)]
    [Arguments("R15-BITWISE", "SELECT CAST(LIST_BIT_AND(['101'::BIT, '110'::BIT]) AS VARCHAR)", "100")]
    [Arguments("R15-BITWISE", "SELECT BIT_OR(v)::VARCHAR FROM (VALUES ('101'::BIT), (NULL), ('110'::BIT)) t(v)", "111")]
    [Arguments("R15-BITWISE", "SELECT BIT_XOR('101'::BIT) FROM range(0) t(i)", null)]
    [Arguments("R15-SEM", "SELECT sem(i) FROM range(1,4) t(i)", 0.5773502691896258)]
    [Arguments("R15-SEM", "SELECT sem(v) FROM (VALUES (1), (2), (3), (NULL)) t(v)", 0.5773502691896258)]
    [Arguments("R15-SEM", "SELECT sem(i) FROM range(0) t(i)", null)]
    [Arguments("R15-SEM", "SELECT sem(i) FROM range(1) t(i)", null)]
    [Arguments("R15-SEM", "SELECT sem(v) FROM (VALUES (NULL)) t(v)", null)]
    [Arguments("R15-SEM", "SELECT s FROM (SELECT sem(v) OVER () AS s FROM (VALUES (1), (3), (NULL)) t(v)) q LIMIT 1", 1.0)]
    [Arguments("R15-SEM", "SELECT list_aggregate([1,3], 'sem')", 1.0)]
    [Arguments("R15-SUM", "SELECT sum_no_overflow(i)::BIGINT FROM range(4) t(i)", 6L)]
    [Arguments("R15-SUM", "SELECT sum_no_overflow(i) FROM range(0) t(i)", null)]
    [Arguments("R15-SUM", "SELECT (sum_no_overflow(DISTINCT i) FILTER (WHERE i > 0))::BIGINT FROM (VALUES (1),(1),(2),(NULL)) t(i)", 3L)]
    [Arguments("R15-SUM", "SELECT s::BIGINT FROM (SELECT sum_no_overflow(i) OVER () AS s FROM (VALUES (1),(2)) t(i)) q LIMIT 1", 3L)]
    [Arguments("R15-SUM", "SELECT list_aggregate([1,2], 'sum_no_overflow')::BIGINT", 3L)]
    [Arguments("R15-BYTE-SIZE", "SELECT formatReadableDecimalSize(999)", "999 bytes")]
    [Arguments("R15-BYTE-SIZE", "SELECT formatReadableDecimalSize(1000)", "1.0 kB")]
    [Arguments("R15-BYTE-SIZE", "SELECT formatReadableDecimalSize(-999999)", "-999.9 kB")]
    [Arguments("R15-BYTE-SIZE", "SELECT formatReadableDecimalSize(-9223372036854775808)", "-9.2 EB")]
    [Arguments("R15-BYTE-SIZE", "SELECT formatReadableDecimalSize(NULL)", null)]
    [Arguments("R15-BYTE-SIZE", "SELECT pg_size_pretty(1024)", "1.0 KiB")]
    [Arguments("R15-CONVERSION", "SELECT CAST('-128' AS TINYINT)", (sbyte)-128)]
    [Arguments("R15-CONVERSION", "SELECT CAST(-2.5 AS INTEGER)", -3)]
    [Arguments("R15-CONVERSION", "SELECT CAST('abc' AS VARCHAR(1))", "abc")]
    [Arguments("R15-OVERFLOW", "SELECT TRY_CAST('128' AS TINYINT)", null)]
    [Arguments("R15-OVERFLOW", "SELECT TRY_CAST('-1' AS UTINYINT)", null)]
    [Arguments("R15-OVERFLOW", "SELECT TRY_CAST('9.995' AS DECIMAL(3,2))", null)]
    [Arguments("R15-NULLS", "SELECT NULL = NULL", null)]
    [Arguments("R15-NULLS", "SELECT NULL IS NOT DISTINCT FROM NULL", true)]
    [Arguments("R15-NULLS", "SELECT TRY_CAST(['1','bad'] AS INTEGER[])", null)]
    [Arguments("R15-TEMPORAL", "SELECT epoch_us(TIMESTAMP '1969-12-31 23:59:59.999999')", -1L)]
    [Arguments("R15-TEMPORAL", "SELECT TIMESTAMPTZ '2024-01-01 00:00:00+00' = TIMESTAMPTZ '2024-01-01 01:00:00+01'", true)]
    [Arguments("R15-LIST", "SELECT len(array_append([1], NULL))", 2L)]
    [Arguments("R15-LIST", "SELECT array_prepend(2, [1])[1]", 2)]
    [Arguments("R15-LIST", "SELECT array_reverse([1, 2])[1]", 2)]
    [Arguments("R15-LIST", "SELECT array_indexof([1, 2], 2)", 2)]
    [Arguments("R15-LIST", "SELECT list_indexof([1, 2], 3)", null)]
    public async Task Scalar(string id, string sql, object? expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1).Because(id);
        using var values = row.Values.GetEnumerator();
        await Assert.That(values.MoveNext()).IsTrue().Because(id);
        var actual = values.Current;
        await Assert.That(actual?.GetType()).IsEqualTo(expected?.GetType()).Because(id);
        await Assert.That(actual).IsEqualTo(expected).Because(id);
    }

    /// <summary>Checks scalar and aggregate VARIANT inventory cases.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query returning one value.</param>
    /// <param name="expected">Expected value and CLR type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-VARIANT", "SELECT CAST(variant_extract(CAST([1,2] AS VARIANT),-1) AS INTEGER)", 2)]
    [Arguments("R15-VARIANT", "SELECT typeof(variant_extract(42::VARIANT,'missing'))", "VARIANT")]
    [Arguments("R15-VARIANT", "SELECT variant_exists(CAST([1,NULL] AS VARIANT),'$[1]')", true)]
    [Arguments("R15-VARIANT", "SELECT variant_type(CAST([1,NULL] AS VARIANT),'$[2]')", null)]
    [Arguments("R15-VARIANT", "SELECT CAST(variant_extract(variant_normalize(CAST([1,2] AS VARIANT)),2) AS INTEGER)", 2)]
    [Arguments("R15-VARIANT", "SELECT variant_normalize(NULL)", null)]
    [Arguments("R15-VARIANT", "SELECT typeof(variant_comparator(CAST(1 AS VARIANT)))", "BLOB")]
    [Arguments("R15-VARIANT", "SELECT variant_comparator(CAST(1 AS VARIANT)) = variant_comparator(CAST(1 AS VARIANT))", true)]
    [Arguments("R15-VARIANT", "SELECT variant_comparator(NULL)", null)]
    [Arguments("R15-VARIANT-AGGREGATES", "SELECT variant_array_length(v) FROM (SELECT variant_group_array(i) AS v FROM range(3) t(i)) q", 3L)]
    [Arguments("R15-VARIANT-AGGREGATES", "SELECT CAST(variant_extract(v,'a') AS INTEGER) FROM (SELECT variant_group_object(k,i) AS v FROM (VALUES ('a',1),('b',2)) t(k,i)) q", 1)]
    [Arguments("R15-VARIANT-AGGREGATES", "SELECT variant_group_array(i) FROM range(0) t(i)", null)]
    [Arguments("R15-VARIANT-AGGREGATES", "SELECT variant_group_object('key',i) FROM range(0) t(i)", null)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VariantScalar(string id, string sql, object? expected) => Scalar(id, sql, expected);

    /// <summary>Formats, parses, subtracts, buckets and generates dates and timestamps outside the CLR range and below tick precision.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query returning one value.</param>
    /// <param name="expected">Expected value and CLR type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strftime(DATE '0044-03-15 BC', '%Y-%m-%d %G-W%V %y %e')", "-0043-03-15 -0043-W11 57 15")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strftime(TIMESTAMP '12000-01-01 10:11:12', '%c %A %j %U %W %-U %-W')", "12000-01-01 10:11:12 Saturday 001 00 00 0 0")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strftime('2024-01-01 10:11:12.123456789'::TIMESTAMP_NS, '%n %f %g%t%N')", "123456789 123456 123\t\n")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strftime(TIMESTAMP '-infinity', '%Y')", "-infinity")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strptime('12000-01-01 10:00:00', '%Y-%m-%d %H:%M:%S')::VARCHAR", "12000-01-01 10:00:00")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strptime('-0043-03-15', '%Y-%m-%d')::VARCHAR", "0044-03-15 00:00:00 BC")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT strptime('20240229123456.123456789', '%Y%m%d%H%M%S.%n')::VARCHAR", "2024-02-29 12:34:56.123456789")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT typeof(strptime('2024-01-01 00:00:00.000000001', '%Y-%m-%d %H:%M:%S.%n'))", "TIMESTAMP_NS")]
    [Arguments("R15-TEMPORAL-FORMAT", "SELECT try_strptime('12000-02-30', '%Y-%m-%d')", null)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT date_diff('day', DATE '0001-12-31 BC', DATE '0001-01-01')", 1L)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT date_diff('year', DATE '2000-01-01', DATE '12000-01-01')", 10_000L)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT date_sub('month', TIMESTAMP '12000-02-29 00:00:00', TIMESTAMP '9999-01-31 00:00:00')", -24_013L)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT date_diff('nanosecond', '2024-01-01 00:00:00.000000001'::TIMESTAMP_NS, '2024-01-01 00:00:00.000000003'::TIMESTAMP_NS)", 2L)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT date_diff('day', DATE 'infinity', DATE '2000-01-01')", null)]
    [Arguments("R15-TEMPORAL-DIFF", "SELECT age(TIMESTAMP '12000-01-01 00:00:00', TIMESTAMP '2000-01-02 00:00:00')::VARCHAR", "119999 months 30 days 0 microseconds")]
    [Arguments("R15-TEMPORAL-BUCKET", "SELECT time_bucket(INTERVAL '1 day', TIMESTAMP '12000-01-01 10:00:00')::VARCHAR", "12000-01-01 00:00:00")]
    [Arguments("R15-TEMPORAL-BUCKET", "SELECT time_bucket(INTERVAL '1 month', DATE '0001-06-15 BC')::VARCHAR", "0001-06-01 BC")]
    [Arguments("R15-TEMPORAL-BUCKET", "SELECT time_bucket(INTERVAL '1 day', TIMESTAMP 'infinity')::VARCHAR", "infinity")]
    [Arguments("R15-TEMPORAL-BUCKET", "SELECT time_bucket(INTERVAL '1 microsecond', '2024-01-01 00:00:00.000001234'::TIMESTAMP_NS)::VARCHAR", "2024-01-01 00:00:00.000001")]
    [Arguments("R15-TEMPORAL-SERIES", "SELECT max(v)::VARCHAR FROM generate_series(TIMESTAMP '9999-12-31 00:00:00', TIMESTAMP '10000-01-02 00:00:00', INTERVAL '1 day') t(v)", "10000-01-02 00:00:00")]
    [Arguments("R15-TEMPORAL-SERIES", "SELECT count(*) FROM range(DATE '0001-12-30 BC', DATE '0001-01-02', INTERVAL '1 day') t(v)", 3L)]
    [Arguments("R15-TEMPORAL-SERIES", "SELECT len(generate_series(TIMESTAMP '9999-12-31 00:00:00', TIMESTAMP '10000-01-01 00:00:00', INTERVAL '1 day'))", 2L)]
    [Arguments("R15-TEMPORAL-SERIES", "SELECT count(*) FROM generate_series('2024-01-01 00:00:00.000000001'::TIMESTAMP_NS, '2024-01-01 00:00:00.000002'::TIMESTAMP_NS, INTERVAL 1 MICROSECOND)", 2L)]
    public async Task ExtendedTemporal(string id, string sql, object? expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1).Because(id);
        foreach (var actual in row.Values)
        {
            await Assert.That(actual?.GetType()).IsEqualTo(expected?.GetType()).Because(id);
            await Assert.That(actual).IsEqualTo(expected).Because(id);
        }
    }

    /// <summary>Pinned named-zone conversions and utility function contracts inside a write transaction.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query returning one value.</param>
    /// <param name="expected">Expected value and CLR type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-ZONE", "SELECT timezone('America/Denver', TIMESTAMP '2001-07-16 20:38:40')::VARCHAR", "2001-07-17 02:38:40+00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('Europe/Paris', TIMESTAMPTZ '1990-09-29 12:00:00+00')::VARCHAR", "1990-09-29 14:00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('Australia/Sydney', TIMESTAMPTZ '2024-01-15 00:00:00+00')::VARCHAR", "2024-01-15 11:00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('Pacific/Auckland', TIMESTAMP '12000-01-01 00:00:00')::VARCHAR", "11999-12-31 11:00:00+00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('America/New_York', TIMESTAMP '2024-11-03 01:30:00')::VARCHAR", "2024-11-03 06:30:00+00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('Europe/London', TIMESTAMP '2024-03-31 01:30:00')::VARCHAR", "2024-03-31 01:30:00+00:00")]
    [Arguments("R15-ZONE", "SELECT try_strptime('2024-03-10 02:30 America/New_York', '%Y-%m-%d %H:%M %Z')", null)]
    [Arguments("R15-ZONE", "SELECT timezone('Europe/London', TIMESTAMPTZ '1970-01-15 12:00:00+00')::VARCHAR", "1970-01-15 13:00:00")]
    [Arguments("R15-ZONE", "SELECT timezone('Australia/Lord_Howe', TIMESTAMP '2024-10-06 02:15:00')::VARCHAR", "2024-10-05 15:45:00+00:00")]
    [Arguments("R15-UTILITY", "SELECT hex(icu_sort_key('Abc', 'nocase'))", "01616263")]
    [Arguments("R15-UTILITY", "SELECT icu_sort_key(NULL, 'nocase')", null)]
    [Arguments("R15-UTILITY", "SELECT sleep_ms(1)", null)]
    [Arguments("R15-UTILITY", "SELECT get_block_size('reactivedb')", null)]
    [Arguments("R15-UTILITY", "SELECT typeof(stats(1))", "STRUCT(type VARCHAR, min VARCHAR, max VARCHAR, has_null BOOLEAN, has_no_null BOOLEAN)")]
    public async Task ZonesAndUtilities(string id, string sql, object? expected) =>
        _ = await new Database().WriteAsync(
            async (transaction, token) =>
            {
                var row = await transaction.QuerySql(sql, token).SingleAsync(token);
                await Assert.That(row.Count).IsEqualTo(1).Because(id);
                using var values = row.Values.GetEnumerator();
                await Assert.That(values.MoveNext()).IsTrue().Because(id);
                var actual = values.Current;
                await Assert.That(actual?.GetType()).IsEqualTo(expected?.GetType()).Because(id);
                await Assert.That(actual).IsEqualTo(expected).Because(id);
            },
            CancellationToken.None);

    /// <summary>Named arithmetic retains overflow checking and validates its arity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArithmeticErrors()
    {
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QuerySql("SELECT add(1)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(async () => await snapshot.QuerySql("SELECT multiply(2147483647, 2)", CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }

    /// <summary>Checks declarations without relying on observed scalar or nested values.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query with no non-null result from which to infer the type.</param>
    /// <param name="expected">Expected declared type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-SCHEMA", "SELECT CAST(NULL AS DECIMAL(38,12)) AS v WHERE FALSE", "DECIMAL(38,12)")]
    [Arguments("R15-SCHEMA", "SELECT list(CAST(NULL AS DECIMAL(10,2))) AS v FROM range(0)", "DECIMAL(10,2)[]")]
    [Arguments("R15-SCHEMA", "SELECT struct_pack(a := array_agg(CAST(NULL AS BIGINT[]))) AS v FROM range(2)", "STRUCT(a BIGINT[][])")]
    [Arguments("R15-LIST", "SELECT array_pop_front(CAST([1] AS BIGINT[1])) AS v", "BIGINT[]")]
    [Arguments("R15-LIST", "SELECT array_pop_back(CAST(NULL AS VARCHAR[])) AS v", "VARCHAR[]")]
    [Arguments("R15-LIST", "SELECT array_pop_back(NULL) AS v", "INTEGER")]
    [Arguments("R15-SEM", "SELECT sem(i) AS v FROM range(0) t(i)", "DOUBLE")]
    [Arguments("R15-SEM", "SELECT sem(i) OVER () AS v FROM range(0) t(i)", "DOUBLE")]
    public async Task DeclaredType(string id, string sql, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE fixture AS {sql}", CancellationToken.None);
        var schema = await db.Current.QuerySql("SELECT type FROM pragma_table_info('fixture')", CancellationToken.None).SingleAsync();
        await Assert.That(schema["type"]).IsEqualTo(expected).Because(id);
    }

    /// <summary>Checks that sorting, grouping, and duplicate elimination agree with predicate collation.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query returning ordered output values joined by the test.</param>
    /// <param name="expected">Expected values in order, preserving spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-COLLATION", "SELECT v FROM (VALUES ('a'),('B'),('A'),(NULL)) t(v) ORDER BY v COLLATE NOCASE DESC NULLS FIRST", "<null>,B,a,A")]
    [Arguments("R15-COLLATION", "SELECT v COLLATE NOCASE AS k FROM (VALUES ('B'),('a'),('A')) t(v) ORDER BY 1 FETCH FIRST 1 ROW WITH TIES", "a,A")]
    [Arguments("R15-COLLATION", "SELECT v COLLATE NOCASE AS k, count(*) AS n FROM (VALUES ('B'),('a'),('A'),(NULL),(NULL)) t(v) GROUP BY k ORDER BY k", "a,2,B,1,<null>,2")]
    [Arguments("R15-COLLATION", "SELECT v COLLATE NOCASE AS k, count(*) AS n FROM (VALUES ('B'),('a'),('A')) t(v) GROUP BY GROUPING SETS ((k),()) ORDER BY k", "a,2,B,1,<null>,3")]
    [Arguments("R15-COLLATION", "SELECT DISTINCT v COLLATE NOCASE AS k FROM (VALUES ('B'),('a'),('A'),(NULL),(NULL)) t(v) ORDER BY k", "a,B,<null>")]
    [Arguments("R15-COLLATION", "SELECT DISTINCT v COLLATE NOCASE AS k FROM (VALUES ('B'),('a'),('A'),(NULL),(NULL)) t(v)", "B,a,<null>")]
    [Arguments("R15-COLLATION", "SELECT DISTINCT ON (v COLLATE NOACCENT) v FROM (VALUES ('é'),('e'),('x')) t(v)", "é,x")]
    [Arguments("R15-COLLATION", "SELECT DISTINCT v COLLATE NOCASE AS k, count(*) OVER () AS n FROM (VALUES ('B'),('a'),('A')) t(v) ORDER BY k", "a,3,B,3")]
    [Arguments("R15-COLLATION", "SELECT DISTINCT v COLLATE NOCASE AS k, count(*) AS n FROM (VALUES ('B'),('a'),('A')) t(v) GROUP BY v ORDER BY k", "a,1,B,1")]
    [Arguments("R15-COLLATION", "SELECT rank() OVER (ORDER BY v COLLATE NOCASE) AS n FROM (VALUES ('B'),('a'),('A')) t(v) ORDER BY n", "1,1,3")]
    [Arguments("R15-COLLATION", "SELECT count(*) OVER (PARTITION BY v COLLATE NOCASE) AS n FROM (VALUES ('B'),('a'),('A')) t(v) ORDER BY n", "1,2,2")]
    [Arguments("R15-COLLATION", "SELECT string_agg(v, ',' ORDER BY v COLLATE NOCASE) AS k FROM (VALUES ('B'),('a'),('A')) t(v)", "a,A,B")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT count(DISTINCT v COLLATE NOCASE) AS n FROM (VALUES ('a'),('A'),('b')) t(v)", "2")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT string_agg(DISTINCT v COLLATE NOCASE, ',') AS k FROM (VALUES ('a'),('A'),('b')) t(v)", "a,b")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT string_agg(DISTINCT v COLLATE NOCASE, ',' ORDER BY v COLLATE NOCASE DESC) AS k FROM (VALUES ('a'),('A'),('b')) t(v)", "b,a")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT len(list(DISTINCT v COLLATE NOCASE)) AS n FROM (VALUES ('a'),('A'),('b')) t(v)", "2")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT len(array_agg(DISTINCT v COLLATE NOACCENT)) AS n FROM (VALUES ('é'),('e'),('x')) t(v)", "2")]
    [Arguments("R15-COLLATION-DISTINCT", "SELECT v, count(DISTINCT v COLLATE NOCASE) OVER () AS n FROM (VALUES ('a'),('A'),('b')) t(v) ORDER BY v", "A,2,a,2,b,2")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT count(*) AS n FROM (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) q WHERE k = 'a'", "2")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT DISTINCT k FROM (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) q ORDER BY k", "a,b")]
    [Arguments("R15-COLLATION-DERIVED", "WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) SELECT k, count(*) AS n FROM c GROUP BY k ORDER BY k", "a,2,b,1")]
    [Arguments("R15-COLLATION-DERIVED", "WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('b'),('A'),('a')) t(v)) SELECT k FROM c ORDER BY k DESC", "b,A,a")]
    [Arguments("R15-COLLATION-DERIVED", "WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) SELECT count(*) OVER (PARTITION BY k) AS n FROM c ORDER BY n", "1,2,2")]
    [Arguments("R15-COLLATION-DERIVED", "WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('B'),('a'),('A')) t(v)) SELECT rank() OVER (ORDER BY k) AS n FROM c ORDER BY n", "1,1,3")]
    [Arguments("R15-COLLATION-DERIVED", "WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) SELECT string_agg(DISTINCT k, '' ORDER BY k DESC) AS s FROM c", "ba")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT k FROM (SELECT DISTINCT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) q WHERE k = 'B'", "b")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT k FROM (SELECT v COLLATE NOCASE AS k, count(*) AS n FROM (VALUES ('a'),('A'),('b')) t(v) GROUP BY k) q WHERE k = 'A'", "a")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT k FROM (SELECT v COLLATE NOCASE AS k, count(*) OVER () AS n FROM (VALUES ('a'),('A'),('b')) t(v)) q WHERE k = 'B'", "b")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT count(*) AS n FROM (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) q WHERE k COLLATE NOCASE = 'a'", "2")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT count(*) AS n FROM (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)) q WHERE k COLLATE BINARY = 'a'", "1")]
    public async Task Collations(string id, string sql, string expected) =>
        await Assert.That(await JoinAsync(new Database().Current, sql)).IsEqualTo(expected).Because(id);

    /// <summary>Rejects conflicting policies and non-text sort operands.</summary>
    /// <param name="sql">Invalid collation usage.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('B')) t(v) ORDER BY k COLLATE NFC")]
    [Arguments("SELECT v FROM (VALUES ('a'),('B')) t(v) ORDER BY v COLLATE INVALID")]
    [Arguments("SELECT v FROM (VALUES (1),(2)) t(v) ORDER BY v COLLATE NOCASE")]
    [Arguments("SELECT v FROM (VALUES ('a'),('B')) t(v) ORDER BY ALL COLLATE NOCASE")]
    [Arguments("WITH c AS (SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('B')) t(v)) SELECT k FROM c ORDER BY k COLLATE NFC")]
    public async Task InvalidCollations(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks that a view keeps its output collation, including after checkpoint and reopen.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="sql">Query over the collated view.</param>
    /// <param name="expected">Expected values in order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-COLLATION-DERIVED", "SELECT k, count(*) AS n FROM folded GROUP BY k ORDER BY k", "a,2,b,1")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT count(*) AS n FROM folded WHERE k = 'A'", "2")]
    [Arguments("R15-COLLATION-DERIVED", "SELECT string_agg(DISTINCT k, '' ORDER BY k DESC) AS s FROM folded", "ba")]
    public async Task CollatedView(string id, string sql, string expected)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "view.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE VIEW folded AS SELECT v COLLATE NOCASE AS k FROM (VALUES ('a'),('A'),('b')) t(v)", token);
                await Assert.That(await JoinAsync(file.Current, sql)).IsEqualTo(expected).Because(id);
                await file.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(await JoinAsync(reopened.Current, sql)).IsEqualTo(expected).Because(id);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks equality and matching hashes without depending on dictionary collision behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollatedKeyEquality()
    {
        var collation = SqlCollation.Parse("nocase");
        var keys = SqlKeyComparer.WithCollations([collation, null]);
        object?[] first = ["a", 1];
        object?[] equivalent = ["A", 1L];
        await Assert.That(keys.Equals(first, equivalent)).IsTrue();
        await Assert.That(keys.GetHashCode(first)).IsEqualTo(keys.GetHashCode(equivalent));
        const int different = 2;
        await Assert.That(keys.Equals(first, ["A", different])).IsFalse();
        await Assert.That(keys.Equals(first, [null, 1])).IsFalse();
        await Assert.That(keys.Equals([null, 1], equivalent)).IsFalse();
        var order = new SqlOrder("k", false, false, new(collation));
        await Assert.That(() => order.Compare(1, "a")).Throws<FormatException>();
        await Assert.That(() => order.Compare("a", 1)).Throws<FormatException>();
    }

    /// <summary>Checks logical declarations and values independently through journal and checkpoint recovery.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="declaration">Canonical durable SQL type.</param>
    /// <param name="value">Input expression in the type's domain.</param>
    /// <param name="predicate">Assertion against the recovered value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-RECOVERY-NUMERIC", "BOOLEAN", "true", "v IS TRUE")]
    [Arguments("R15-RECOVERY-NUMERIC", "TINYINT", "-128", "v = -128")]
    [Arguments("R15-RECOVERY-NUMERIC", "SMALLINT", "-32768", "v = -32768")]
    [Arguments("R15-RECOVERY-NUMERIC", "INTEGER", "-2147483648", "v = -2147483648")]
    [Arguments("R15-RECOVERY-NUMERIC", "BIGINT", "'-9223372036854775808'::BIGINT", "v = '-9223372036854775808'::BIGINT")]
    [Arguments("R15-RECOVERY-NUMERIC", "HUGEINT", "'170141183460469231731687303715884105727'::HUGEINT", "v = '170141183460469231731687303715884105727'::HUGEINT")]
    [Arguments("R15-RECOVERY-NUMERIC", "UTINYINT", "255", "v = 255")]
    [Arguments("R15-RECOVERY-NUMERIC", "USMALLINT", "65535", "v = 65535")]
    [Arguments("R15-RECOVERY-NUMERIC", "UINTEGER", "4294967295", "v = 4294967295")]
    [Arguments("R15-RECOVERY-NUMERIC", "UBIGINT", "'18446744073709551615'::UBIGINT", "v = '18446744073709551615'::UBIGINT")]
    [Arguments("R15-RECOVERY-NUMERIC", "REAL", "'-0'::REAL", "1.0 / v = '-Infinity'::DOUBLE")]
    [Arguments("R15-RECOVERY-NUMERIC", "DOUBLE", "'NaN'::DOUBLE", "v = 'NaN'::DOUBLE")]
    [Arguments("R15-RECOVERY-NUMERIC", "DECIMAL(18,6)", "123456789012.340000", "v = 123456789012.34")]
    [Arguments("R15-RECOVERY-NUMERIC", "DECIMAL(38,0)", "'99999999999999999999999999999999999999'::DECIMAL(38,0)", "v::VARCHAR = '99999999999999999999999999999999999999'")]
    [Arguments("R15-RECOVERY-SCALAR", "VARCHAR", "'aé'", "v = 'aé'")]
    [Arguments("R15-RECOVERY-SCALAR", "VARCHAR(1)", "'abc'", "v = 'abc'")]
    [Arguments("R15-RECOVERY-SCALAR", "BLOB", "''::BLOB", "octet_length(v) = 0")]
    [Arguments("R15-RECOVERY-SCALAR", "UUID", "'00000000-0000-0000-0000-000000000001'::UUID", "v::VARCHAR = '00000000-0000-0000-0000-000000000001'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "DATE", "DATE '2000-02-29'", "v = DATE '2000-02-29'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "DATE", "DATE '0001-12-31 BC'", "v::VARCHAR = '0001-12-31 BC'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "TIME", "TIME '12:34:56.123456'", "v = TIME '12:34:56.123456'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "TIME WITH TIME ZONE", "TIMETZ '24:00:00+01:02:03'", "v::VARCHAR = '24:00:00.000000+01:02:03'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "TIMESTAMP", "TIMESTAMP '2000-02-29 12:34:56.123456'", "v = TIMESTAMP '2000-02-29 12:34:56.123456'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "TIMESTAMP_NS", "'1969-12-31 23:59:59.999999999'::TIMESTAMP_NS", "epoch_ns(v) = -1")]
    [Arguments("R15-RECOVERY-TEMPORAL", "TIMESTAMP WITH TIME ZONE", "TIMESTAMPTZ '2000-02-29 00:00:00+01:00'", "v = TIMESTAMPTZ '2000-02-28 23:00:00+00:00'")]
    [Arguments("R15-RECOVERY-TEMPORAL", "INTERVAL", "INTERVAL '1 month -2 days 3 microseconds'", "v = INTERVAL '1 month -2 days 3 microseconds'")]
    [Arguments("R15-RECOVERY-NESTED", "BIGINT[]", "[1,NULL]", "len(v) = 2 AND v[1] = 1 AND v[2] IS NULL")]
    [Arguments("R15-RECOVERY-NESTED", "BIGINT[]", "[]", "len(v) = 0")]
    [Arguments("R15-RECOVERY-NESTED", "INTEGER[2]", "[1,NULL]", "len(v) = 2 AND v[1] = 1 AND v[2] IS NULL")]
    [Arguments("R15-RECOVERY-NESTED", "STRUCT(a BIGINT[])", "struct_pack(a := [1,NULL])", "len(v.a) = 2 AND v.a[1] = 1 AND v.a[2] IS NULL")]
    [Arguments("R15-RECOVERY-NESTED", "MAP(INTEGER, VARCHAR)", "map([2,1],['x',NULL])", "map_contains_entry(v,2,'x') AND map_contains_entry(v,1,NULL)")]
    [Arguments("R15-RECOVERY-NESTED", "JSON", "'{\"n\":null}'::JSON", "v::VARCHAR = '{\"n\":null}'")]
    [Arguments("R15-RECOVERY-NESTED", "TYPE", "'MAP(INTEGER,VARCHAR[])'::TYPE", "v::VARCHAR = 'MAP(INTEGER, VARCHAR[])'")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Persisted(string id, string declaration, string value, string predicate) =>
        PersistAsync(id, declaration, value, predicate, static (file, token) => file.CheckpointAsync(token));

    /// <summary>Checks extended temporal results through journal and format-3 checkpoint recovery.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="declaration">Canonical durable SQL type.</param>
    /// <param name="value">Input expression in the type's domain.</param>
    /// <param name="predicate">Assertion against the recovered value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("R15-TEMPORAL-FORMAT", "TIMESTAMP", "strptime('12000-01-01 10:00:00', '%Y-%m-%d %H:%M:%S')", "strftime(v, '%c') = '12000-01-01 10:00:00'")]
    [Arguments("R15-TEMPORAL-FORMAT", "TIMESTAMP_NS", "strptime('1969-12-31 23:59:59.999999999', '%Y-%m-%d %H:%M:%S.%n')", "epoch_ns(v) = -1")]
    [Arguments("R15-TEMPORAL-BUCKET", "DATE", "time_bucket(INTERVAL '1 month', DATE '0044-03-15 BC')", "v::VARCHAR = '0044-03-01 BC'")]
    [Arguments("R15-TEMPORAL-SERIES", "TIMESTAMP[]", "generate_series(TIMESTAMP '9999-12-31 00:00', TIMESTAMP '10000-01-01 00:00', INTERVAL 1 DAY)", "len(v) = 2 AND strftime(v[2], '%Y') = '10000'")]
    [Arguments("R15-ZONE", "TIMESTAMP WITH TIME ZONE", "timezone('Asia/Kolkata', TIMESTAMP '12000-01-01 05:30:00')", "v::VARCHAR = '12000-01-01 00:00:00+00:00'")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PersistedExtended(string id, string declaration, string value, string predicate) =>
        PersistAsync(id, declaration, value, predicate, static (file, token) => file.CheckpointFormat3Async(token));

    /// <summary>Runs a query and joins every output cell in row order.</summary>
    /// <param name="snapshot">Database contents.</param>
    /// <param name="sql">Query text.</param>
    /// <returns>Comma-separated values, with nulls spelled out.</returns>
    private static async Task<string> JoinAsync(DatabaseSnapshot snapshot, string sql)
    {
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var actual = new List<string?>();
        foreach (var row in rows)
        {
            foreach (var value in row.Values)
            {
                actual.Add(value is null ? "<null>" : SqlMath.Text(value));
            }
        }

        return string.Join(',', actual);
    }

    /// <summary>Stores a value, then checks it after journal replay and after the given checkpoint.</summary>
    /// <param name="id">Inventory identifier used in the test result.</param>
    /// <param name="declaration">Canonical durable SQL type.</param>
    /// <param name="value">Input expression in the type's domain.</param>
    /// <param name="predicate">Assertion against the recovered value.</param>
    /// <param name="checkpoint">Checkpoint applied after replay.</param>
    /// <returns>Test completion.</returns>
    private static async Task PersistAsync(string id, string declaration, string value, string predicate, Func<DatabaseFile, CancellationToken, ValueTask> checkpoint)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "typed.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync($"CREATE TABLE fixture (id INTEGER PRIMARY KEY, v {declaration})", token);
                _ = await file.ExecuteSqlAsync($"INSERT INTO fixture VALUES (1, {value}), (2, NULL)", token);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckRecoveredAsync(replayed.Current, id, declaration, predicate);
                await checkpoint(replayed, token);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckRecoveredAsync(recovered.Current, id, declaration, predicate);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the declaration and both null and non-null rows after reopening.</summary>
    /// <param name="snapshot">Recovered database contents.</param>
    /// <param name="id">Inventory identifier.</param>
    /// <param name="declaration">Expected catalog type.</param>
    /// <param name="predicate">SQL predicate identifying the expected value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRecoveredAsync(DatabaseSnapshot snapshot, string id, string declaration, string predicate)
    {
        var token = CancellationToken.None;
        var schema = await snapshot.QuerySql("SELECT type FROM pragma_table_info('fixture') WHERE cid = 1", token).SingleAsync();
        await Assert.That(schema["type"]).IsEqualTo(declaration).Because(id);
        var rows = await snapshot.QuerySql($"SELECT {predicate} AS ok FROM fixture WHERE id = 1", token).SingleAsync();
        await Assert.That((bool)rows["ok"]!).IsTrue().Because(id);
        var missing = await snapshot.QuerySql("SELECT v FROM fixture WHERE id = 2", token).SingleAsync();
        await Assert.That(missing["v"]).IsNull().Because(id);
    }
}
