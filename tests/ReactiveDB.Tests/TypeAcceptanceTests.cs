// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks specification examples whose exact operands matter to type and function resolution.</summary>
public sealed class TypeAcceptanceTests
{
    /// <summary>Checks the complete result of each expression, including SQL nulls.</summary>
    /// <param name="id">Specification criterion.</param>
    /// <param name="predicate">SQL condition for the required result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MATH-01", "5/2 = 2.5 AND -7//2 = -3 AND -7%2 = -1 AND pow(3,4) = 81 AND typeof(pow(3,4)) = 'DOUBLE'")]
    [Arguments("MATH-02", "TRY(5//0) IS NULL AND TRY(5%0) IS NULL AND NULL+1 IS NULL AND 1.0/0.0 = 'Infinity'::DOUBLE")]
    [Arguments("STRINGS-01", "length('é😀') = 2 AND strlen('é😀') = 6 AND bit_length('é😀') = 48")]
    [Arguments("STRINGS-02", "length('e\u0301') = 2 AND length_grapheme('e\u0301') = 1 AND nfc_normalize('e\u0301') = 'é'")]
    [Arguments("STRINGS-04", "concat('a',NULL,'b') = 'ab' AND concat_ws(',', 'a',NULL,'') = 'a,' AND ('a' || NULL) IS NULL")]
    [Arguments("TIME-03", "date_diff('month', DATE '2024-01-31', DATE '2024-02-01') = 1 AND date_sub('month', DATE '2024-01-31', DATE '2024-02-01') = 0")]
    [Arguments("TIME-04", "isoyear(DATE '2021-01-01') = 2020 AND week(DATE '2021-01-01') = 53 AND isodow(DATE '2021-01-01') = 5")]
    [Arguments("TIME-05", "date_trunc('week', TIMESTAMP '2024-01-07 12:34:56') = TIMESTAMP '2024-01-01 00:00:00'")]
    [Arguments("TIME-07", "strptime('2024-060','%Y-%j') = TIMESTAMP '2024-02-29 00:00:00' AND try_strptime('2023-02-29','%Y-%m-%d') IS NULL")]
    [Arguments("TIME-08", "strftime(TIMESTAMP '2024-02-29 13:04:05.123456','%Y-%m-%d %H:%M:%S.%f') = '2024-02-29 13:04:05.123456'")]
    [Arguments("TIME-09", "time_bucket(INTERVAL '2 days', TIMESTAMP '2000-01-02 12:00:00') = TIMESTAMP '2000-01-01 00:00:00'")]
    [Arguments("TIME-10", "INTERVAL '1 month' = INTERVAL '30 days' AND DATE '2024-02-01' + INTERVAL '1 month' = TIMESTAMP '2024-03-01' "
        + "AND DATE '2024-02-01' + INTERVAL '30 days' = TIMESTAMP '2024-03-02'")]
    [Arguments("TYPES-08", "(NULL = NULL) IS NULL AND NULL IS NOT DISTINCT FROM NULL")]
    [Arguments("TYPES-09", "'NaN'::DOUBLE = 'NaN'::DOUBLE AND 'NaN'::DOUBLE > 'Infinity'::DOUBLE")]
    [Arguments("TYPES-10", "CAST('a' AS VARCHAR(1)) = 'a' AND CAST('abc' AS VARCHAR(1)) = 'abc'")]
    [Arguments("TIME-01", "DATE '2023-01-31' + INTERVAL '1 month' = TIMESTAMP '2023-02-28 00:00:00'")]
    [Arguments("STRINGS-07", "like_escape('a%c','a$%c','$') AND '😀' LIKE '_' AND (NULL NOT LIKE '%') IS NULL")]
    [Arguments("STRINGS-09", "regexp_extract('a1b2','([0-9])',1) = '1' AND regexp_extract_all('a1b2','([0-9])',1) = ['1','2'] AND regexp_extract('abc','([0-9])',1) = ''")]
    [Arguments("STRINGS-10", "regexp_replace('aba','a','x') = 'xba' AND regexp_replace('aba','a','x','g') = 'xbx'")]
    [Arguments("STRINGS-12", "hex(encode('é')) = 'C3A9' AND decode(unhex('6869')) = 'hi' AND decode(unbin('01101000')) = 'h'")]
    [Arguments("STRINGS-15", "format('{}-{}','x',2) = 'x-2' AND printf('%04d',7) = '0007'")]
    [Arguments("NESTED-10", "map_extract(map(['a'],[NULL]),'a') IS NOT DISTINCT FROM [NULL] AND map_extract(map(['a'],[NULL]),'b') = []")]
    [Arguments("NESTED-12", """json_extract('[10,20]','$[0]') = '10'::JSON AND json_extract_string('{"a":"b"}','$.a') = 'b'""")]
    [Arguments("NESTED-17", "array_inner_product(array_value(1,2),array_value(3,4)) = 11 AND array_cross_product(array_value(1,0,0),array_value(0,1,0)) = [0,0,1]")]
    [Arguments("NESTED-01", "[10,20][-1] = 20 AND [10,20][0] IS NULL AND [10,20][3] IS NULL")]
    [Arguments("NESTED-02", "list_slice([1,2,3,4],4,1,-1) = [4,3,2,1]")]
    [Arguments("NESTED-04", "list_resize([1],3,9) = [1,9,9] AND flatten([[1,NULL],NULL,[2]]) IS NOT DISTINCT FROM [1,NULL,2]")]
    [Arguments("NESTED-05", "list_sort(list_distinct([2,NULL,1,2])) = [1,2] AND list_unique([2,NULL,2]) = 1")]
    [Arguments("NESTED-06", "list_transform([2,4],lambda x,i: x+i) = [3,6] AND list_filter([1,2,3],lambda x: x>1) = [2,3]")]
    [Arguments("NESTED-07", "list_reduce([1,2,3],lambda a,x: a+x) = 6 AND list_reduce([],lambda a,x: a+x,10) = 10")]
    [Arguments("NESTED-08", "[x*2 FOR x IN [1,2,3] IF x>1] = [4,6]")]
    public async Task Examples(string id, string predicate)
    {
        var row = await new Database().Current.QuerySql($"SELECT {predicate} AS ok", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["ok"]!).IsTrue().Because(id);
    }

    /// <summary>Checks the corresponding failure paths without tolerant conversions.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT CAST('128' AS TINYINT)")]
    [Arguments("SELECT regexp_replace('aba','a','x','z')")]
    [Arguments("SELECT strptime('2023-02-29','%Y-%m-%d')")]
    [Arguments("SELECT * FROM generate_series(TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-02', INTERVAL '0 seconds')")]
    [Arguments("SELECT list_slice([1,2,3,4],4,1,0)")]
    public async Task InvalidExamples(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks inclusive and exclusive daily timestamp series.</summary>
    /// <param name="function">Series constructor.</param>
    /// <param name="expected">Number of days.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_series", 3L)]
    [Arguments("range", 2L)]
    public async Task DailySeries(string function, long expected)
    {
        var sql = $"SELECT count(*) AS n FROM {function}(TIMESTAMP '2024-01-01', TIMESTAMP '2024-01-03', INTERVAL '1 day')";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }

    /// <summary>Checks that reducing an empty input without a seed is an execution error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyReduction()
    {
        const string sql = "SELECT list_reduce([],lambda a,x: a+x)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Checks catalog types independently of values for failed conversions and typed nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableProjection()
    {
        const string sql = "CREATE TABLE typed AS SELECT CAST('-128' AS TINYINT) AS a, TRY_CAST('128' AS TINYINT) AS b, "
            + "TRY_CAST('-1' AS UTINYINT) AS c, TRY_CAST('9.995' AS DECIMAL(3,2)) AS d, NULL::INTEGER AS e, NULL::VARCHAR AS f";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync(sql, token);
        var row = await database.Current.QuerySql("SELECT * FROM typed", token).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(sbyte.MinValue);
        foreach (var name in new[] { "b", "c", "d", "e", "f" })
        {
            await Assert.That(row[name]).IsNull();
        }

        var schema = await database.Current.QuerySql("SELECT type FROM pragma_table_info('typed') ORDER BY cid", token).ToArrayAsync();
        string[] expected = ["TINYINT", "TINYINT", "UTINYINT", "DECIMAL(3,2)", "INTEGER", "VARCHAR"];
        await Assert.That(schema.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(schema[index]["type"]).IsEqualTo(expected[index]);
        }
    }
}
