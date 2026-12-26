// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares SQL catalog metadata with the binders that own public names.</summary>
public sealed class SqlFunctionCatalogTests
{
    /// <summary>Parameter declarations.</summary>
    private const string ParameterTypes = "parameter_types";

    /// <summary>Return Column.</summary>
    private const string ReturnColumn = "return_type";

    /// <summary>Checks numeric catalog entries against bound null operands.</summary>
    /// <param name="function">Scalar function.</param>
    /// <param name="type">Input declaration.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("abs", "UBIGINT", "UBIGINT")]
    [Arguments("ceil", "INTEGER", "DOUBLE")]
    [Arguments("ceiling", "SMALLINT", "DOUBLE")]
    [Arguments("floor", "FLOAT", "FLOAT")]
    [Arguments("signbit", "BIGNUM", "BOOLEAN")]
    [Arguments("isfinite", "UHUGEINT", "BOOLEAN")]
    [Arguments("bit_count", "HUGEINT", "SMALLINT")]
    public async Task NumericOverloads(string function, string type, string expected)
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        var rows = await snapshot.QuerySql($"SELECT parameter_types, return_type FROM reactivedb_functions() WHERE function_name = '{function}'", token).ToArrayAsync();
        var found = false;
        foreach (var row in rows)
        {
            if (((IReadOnlyList<string>)row[ParameterTypes]!)[0] != type)
            {
                continue;
            }

            await Assert.That(found).IsFalse();
            await Assert.That(row[ReturnColumn]).IsEqualTo(expected);
            found = true;
        }

        await Assert.That(found).IsTrue();
        var result = await snapshot.QuerySql($"SELECT typeof({function}(NULL::{type})) AS kind", token).SingleAsync();
        await Assert.That(result["kind"]).IsEqualTo(expected);
        await Assert.That(async () => await snapshot.QuerySql($"SELECT {function}()", token).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks each live dispatch entry and every published built-in signature.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinderNamesHaveCatalogSignatures()
    {
        const string scalar = "scalar";
        const string aggregate = "aggregate";
        const string table = "table";
        var token = CancellationToken.None;
        var catalog = new Database().Current.QuerySql(
            "SELECT function_name, function_type, return_type, parameters, parameter_types, stability, varargs, has_side_effects FROM reactivedb_functions() WHERE internal",
            token);
        var registered = new HashSet<(string Name, string Kind)>();
        await foreach (var row in catalog.WithCancellation(token))
        {
            var name = (string)row["function_name"]!;
            var kind = (string)row["function_type"]!;
            _ = registered.Add((name, kind));
            await CheckSignature(row, name);
            if (kind == scalar && SqlSpatialDeclaration.Functions.TryGetValue(name.ToUpperInvariant(), out var spatialType))
            {
                await Assert.That(row[ReturnColumn]).IsEqualTo(spatialType).Because(name);
            }
        }

        var missing = new SortedSet<string>(StringComparer.Ordinal);
        FindMissing(registered, missing, scalar, SqlUnaryFunctions.Unary.Keys);
        FindMissing(registered, missing, scalar, SqlList.PrimitiveFunctionNames);
        FindMissing(registered, missing, scalar, SqlListAggregate.FunctionNames);
        FindMissing(registered, missing, scalar, SqlLambda.FunctionNames);
        FindMissing(registered, missing, scalar, SqlSpatialDeclaration.Functions.Keys);
        FindMissing(registered, missing, aggregate, SqlGrammar.Reductions);
        FindMissing(registered, missing, "window", SqlWindowOperations.FunctionNames);
        FindMissing(registered, missing, table, SqlInformation.EngineFunctionNames);
        FindMissing(registered, missing, table, SqlFileCalls.FunctionNames.Split('|'));

        // An aggregate may claim a name that also occurs in the date field vocabulary.
        foreach (var dateField in SqlDateParts.FunctionNames)
        {
            var kind = SqlGrammar.Reductions.Contains(dateField) ? aggregate : scalar;
            if (!registered.Contains((dateField.ToLowerInvariant(), kind)))
            {
                _ = missing.Add($"{kind} {dateField}");
            }
        }

        await Assert.That(missing).IsEmpty();
    }

    /// <summary>Checks exact metadata alongside a successful call and an invalid arity.</summary>
    /// <param name="name">Catalog name.</param>
    /// <param name="arity">Required argument count.</param>
    /// <param name="type">SQL return type.</param>
    /// <param name="stability">SQL volatility label.</param>
    /// <param name="sql">A valid call.</param>
    /// <param name="expected">Expected result.</param>
    /// <param name="invalid">A call with invalid arity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("typeof", 1, "VARCHAR", "IMMUTABLE", "SELECT typeof(1::BIGINT) AS v", "BIGINT", "SELECT typeof()")]
    [Arguments("row_number", 0, "BIGINT", "IMMUTABLE", "SELECT row_number() OVER () AS v FROM range(1)", 1L, "SELECT row_number(1) OVER () FROM range(1)")]
    [Arguments("concat", 1, "VARCHAR", "IMMUTABLE", "SELECT concat('a', 'b') AS v", "ab", "SELECT concat()")]
    [Arguments("current_schema", 0, "VARCHAR", "STABLE", "SELECT current_schema() AS v", "main", "SELECT current_schema(1)")]
    [Arguments("replace", 3, "VARCHAR", "IMMUTABLE", "SELECT replace('aaaa','aa','b') AS v", "bb", "SELECT replace('a','b')")]
    [Arguments("position", 2, "INTEGER", "IMMUTABLE", "SELECT position('😀x','x') AS v", 2, "SELECT position('x')")]
    [Arguments("position", 2, "INTEGER", "IMMUTABLE", "SELECT position('x' IN '😀x') AS v", 2, "SELECT position('x' IN)")]
    [Arguments("mean", 1, "DECIMAL", "IMMUTABLE", "SELECT CAST(mean(v) AS VARCHAR) AS v FROM (VALUES (1),(3)) t(v)", "2", "SELECT mean(1,2)")]
    [Arguments("mean", 1, "DOUBLE", "IMMUTABLE", "SELECT CAST(mean(v) AS VARCHAR) AS v FROM (VALUES (1::DOUBLE),(3::DOUBLE)) t(v)", "2", "SELECT mean(1,2)")]
    [Arguments("uuidv4", 0, "UUID", "VOLATILE", "SELECT typeof(uuidv4()) AS v", "UUID", "SELECT uuidv4(1)")]
    public async Task CatalogMetadataMatchesCalls(string name, int arity, string type, string stability, string sql, object expected, string invalid)
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        var signature = await snapshot.QuerySql(
            $"SELECT parameters, stability FROM reactivedb_functions() WHERE function_name = '{name}' AND return_type = '{type}'",
            token).SingleAsync(token);
        await Assert.That(((IReadOnlyList<string>)signature["parameters"]!).Count).IsEqualTo(arity);
        await Assert.That(signature["stability"]).IsEqualTo(stability);
        var result = await snapshot.QuerySql(sql, token).SingleAsync(token);
        await Assert.That(result["v"]).IsEqualTo(expected);
        await Assert.That(async () => await snapshot.QuerySql(invalid, token).ToArrayAsync(token)).Throws<FormatException>();
    }

    /// <summary>Checks null propagation, literal replacement and an empty search string.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacePreservesEmptySearchAndPropagatesNulls() =>
        GroupingAssertions.CheckAsync(
            "SELECT replace('text','','x'), replace(NULL,'a','b'), replace('a',NULL,'b'), replace('a','a',NULL)",
            [["text", null, null, null]]);

    /// <summary>Checks the scalar and table version APIs report the same identity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VersionUsesTheCatalogBuildIdentity()
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        var versions = await snapshot.QuerySql(
            "SELECT version() AS scalar_version, library_version FROM reactivedb_version()",
            token).SingleAsync(token);
        await Assert.That(versions["scalar_version"]).IsEqualTo(versions["library_version"]);
        await Assert.That(async () => await snapshot.QuerySql("SELECT version(1)", token).ToArrayAsync(token)).Throws<FormatException>();
    }

    /// <summary>Maintenance names advertise only their zero and one argument call signatures.</summary>
    /// <param name="name">Procedure name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("checkpoint")]
    [Arguments("force_checkpoint")]
    public async Task CheckpointSignatures(string name)
    {
        const int overloads = 2;
        var rows = await new Database().Current.QuerySql(
            $"SELECT parameter_types FROM reactivedb_functions() WHERE function_name = '{name}' AND function_type = 'call' AND return_type = 'VOID' AND stability = 'VOLATILE' AND has_side_effects",
            default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(overloads);
        await Assert.That((IReadOnlyList<string>)rows[0][ParameterTypes]!).IsEmpty();
        await Assert.That(((IReadOnlyList<string>)rows[1][ParameterTypes]!)[0]).IsEqualTo("VARCHAR");
    }

    /// <summary>Checks that an unavailable SQL name neither binds nor advertises a signature.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnavailableFunctionHasNoSignature()
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        var rows = await snapshot.QuerySql(
            "SELECT function_name FROM reactivedb_functions() WHERE function_name = 'getenv'",
            token).ToArrayAsync(token);
        await Assert.That(rows).IsEmpty();
        await Assert.That(async () => await snapshot.QuerySql("SELECT force_checkpoint()", token).ToArrayAsync(token)).Throws<FormatException>();
    }

    /// <summary>Checks metadata shared by all callable built-in signatures.</summary>
    /// <param name="row">Catalog record.</param>
    /// <param name="name">Function name for assertion context.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckSignature(IReadOnlyDictionary<string, object?> row, string name)
    {
        var parameters = (IReadOnlyList<string>)row["parameters"]!;
        var types = (IReadOnlyList<string>)row[ParameterTypes]!;
        await Assert.That(types.Count).IsEqualTo(parameters.Count).Because(name);
        foreach (var type in types)
        {
            await Assert.That(string.IsNullOrWhiteSpace(type)).IsFalse().Because(name);
        }

        await Assert.That(string.IsNullOrWhiteSpace(row[ReturnColumn] as string)).IsFalse().Because(name);
        await Assert.That(row["stability"] is "IMMUTABLE" or "STABLE" or "VOLATILE").IsTrue().Because(name);
        await Assert.That(row["varargs"] is null or string { Length: > 0 }).IsTrue().Because(name);
        await Assert.That(row["has_side_effects"] is bool).IsTrue().Because(name);
    }

    /// <summary>Records dispatch names that have no signature in their category.</summary>
    /// <param name="registered">Names and categories returned by SQL.</param>
    /// <param name="missing">Missing signatures to report.</param>
    /// <param name="kind">Function category.</param>
    /// <param name="names">Names from a binder.</param>
    private static void FindMissing(HashSet<(string Name, string Kind)> registered, SortedSet<string> missing, string kind, IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (!registered.Contains((name.ToLowerInvariant(), kind)))
            {
                _ = missing.Add($"{kind} {name}");
            }
        }
    }
}
