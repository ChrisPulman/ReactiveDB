// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks result types, null handling and catalog names that the specification fixes.</summary>
public sealed class FunctionContractTests
{
    /// <summary>Catalog kind of scalar functions.</summary>
    private const string Scalar = "scalar";

    /// <summary>Splits return null for a null delimiter, positions are BIGINT and binary decoding returns a blob.</summary>
    /// <param name="sql">Collated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT string_split('a', NULL), split('a', NULL), string_to_array('a', NULL), string_split(NULL, 'a'), string_split('a', '')", "NULL, NULL, NULL, NULL, [a]")]
    [Arguments("SELECT string_split_regex('a', NULL), regexp_split_to_array('a', NULL), string_split_regex(NULL, 'a'), string_split_regex('a', 'x', NULL)", "NULL, NULL, NULL, NULL")]
    [Arguments("SELECT typeof(instr('a', 'a')), typeof(strpos('a', 'a')), typeof(position('a', 'a')), typeof(position('a' IN 'a'))", "BIGINT, BIGINT, BIGINT, BIGINT")]
    [Arguments("SELECT typeof(unbin('01')), typeof(from_binary('01')), typeof(unhex('01')), unbin('01') = unhex('01'), from_binary(NULL)", "BLOB, BLOB, BLOB, True, NULL")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResultsFollowSpecification(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>Positions and decoded values use the CLR types of BIGINT and BLOB, also for stored rows and views.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ResultValuesUseDeclaredTypes()
    {
        var database = new Database();
        const long position = 2;
        foreach (var sql in new[]
        {
            "CREATE TABLE t(v VARCHAR)",
            "INSERT INTO t VALUES ('01')",
            "CREATE VIEW w AS SELECT instr(v, '1') AS i, strpos(v, '1') AS s, position('1' IN v) AS p, unbin(v) AS b, unhex(v) AS h FROM t",
        })
        {
            await database.ExecuteSqlAsync(sql, CancellationToken.None);
        }

        var row = (await database.Current.QuerySql("SELECT * FROM w", CancellationToken.None).ToArrayAsync())[0];
        await Assert.That(row["i"]).IsEqualTo(position);
        await Assert.That(row["s"]).IsEqualTo(position);
        await Assert.That(row["p"]).IsEqualTo(position);
        await Assert.That(row["b"]).IsEqualTo(row["h"]);
        await Assert.That(row["b"]).IsTypeOf<Blob>();
    }

    /// <summary>An alias names a function of the same kind that is not itself an alias.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AliasesNameCanonicalFunctions()
    {
        const string catalog = "SELECT DISTINCT function_name AS name, alias_of AS canonical, function_type AS kind FROM reactivedb_functions()";
        var rows = await new Database().Current.QuerySql(catalog, CancellationToken.None).ToArrayAsync();
        var functions = new Dictionary<(string Kind, string Name), string?>();
        foreach (var row in rows)
        {
            functions.Add(((string)row["kind"]!, (string)row["name"]!), (string?)row["canonical"]);
        }

        var aliases = 0;
        foreach (var ((kind, name), canonical) in functions)
        {
            if (canonical is null)
            {
                continue;
            }

            aliases++;
            await Assert.That(functions.ContainsKey((kind, canonical))).IsTrue().Because(name);
            await Assert.That(functions[(kind, canonical)]).IsNull().Because(name);
        }

        await Assert.That(aliases).IsEqualTo(SqlFunctionAliases.Count);
        await Assert.That(functions[(Scalar, "strpos")]).IsEqualTo("instr");
        await Assert.That(functions[(Scalar, "from_binary")]).IsEqualTo("unbin");
        await Assert.That(functions[(Scalar, "split")]).IsEqualTo("string_split");
        await Assert.That(functions[(Scalar, "min")]).IsEqualTo("minute");
        await Assert.That(functions[("aggregate", "min")]).IsNull();
        await Assert.That(functions[("aggregate", "array_agg")]).IsEqualTo("list");
        await Assert.That(functions[("window", "rank_dense")]).IsEqualTo("dense_rank");
        await Assert.That(functions[("table", "parquet_scan")]).IsEqualTo("read_parquet");
        await Assert.That(functions[(Scalar, "instr")]).IsNull();
    }
}
