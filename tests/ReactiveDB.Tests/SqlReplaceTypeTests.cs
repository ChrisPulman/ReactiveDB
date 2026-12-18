// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies recursive declaration replacement and strict conversions.</summary>
public sealed class SqlReplaceTypeTests
{
    /// <summary>Expected converted integer.</summary>
    private const int Converted = 42;

    /// <summary>Expected unrelated integer.</summary>
    private const int Unchanged = 9;

    /// <summary>Result column label.</summary>
    private const string Result = "result";

    /// <summary>Materializes replaced scalar and nested values.</summary>
    /// <param name="expression">Replacement expression.</param>
    /// <param name="expected">Expected formatted result.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("replace_type('42', NULL::VARCHAR, NULL::INTEGER)", "42")]
    [Arguments("replace_type('42', NULL::TEXT, 'bad'::INTEGER)", "42")]
    [Arguments("replace_type(7::INTEGER, NULL::VARCHAR, NULL::DOUBLE)", "7")]
    [Arguments("replace_type(['42']::VARCHAR[], NULL::VARCHAR[], NULL::INTEGER[])[1]", "42")]
    [Arguments("replace_type(['42', NULL]::VARCHAR[], NULL::VARCHAR, NULL::INTEGER)[1]", "42")]
    [Arguments("replace_type([['42']]::VARCHAR[][], NULL::VARCHAR, NULL::INTEGER)[1][1]", "42")]
    [Arguments("replace_type(['42']::VARCHAR[1], NULL::VARCHAR, NULL::INTEGER)[1]", "42")]
    public async Task Materializes(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT ({expression})::VARCHAR AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsEqualTo(expected);
    }

    /// <summary>Retains field order, nulls and unrelated field declarations.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task NestedStructure()
    {
        const string sql = "SELECT replace_type(struct_pack(a := ['42'], b := 9::INTEGER), NULL::VARCHAR, NULL::INTEGER) AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var result = (IReadOnlyDictionary<string, object?>)row[Result]!;
        await Assert.That(((System.Collections.IList)result["a"]!)[0]).IsEqualTo(Converted);
        await Assert.That(result["b"]).IsEqualTo(Unchanged);
    }

    /// <summary>Retains replaced declarations for nested constructor expressions.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task ConstructorMetadata()
    {
        const string expression = "replace_type([struct_pack(a := '42')], NULL::VARCHAR, NULL::INTEGER)";
        var row = await new Database().Current.QuerySql($"SELECT ({expression})[1] AS result, typeof({expression}) AS kind", CancellationToken.None).SingleAsync();
        var result = (IReadOnlyDictionary<string, object?>)row[Result]!;
        await Assert.That(result["a"]).IsEqualTo(Converted);
        await Assert.That(row["kind"]).IsEqualTo("STRUCT(a INTEGER)[]");
    }

    /// <summary>Preserves null values at every supported depth.</summary>
    /// <param name="expression">Null expression.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("NULL")]
    [Arguments("NULL::VARCHAR")]
    [Arguments("NULL::VARCHAR[]")]
    public async Task Nulls(string expression)
    {
        var row = await new Database().Current.QuerySql($"SELECT replace_type({expression}, NULL::VARCHAR, NULL::INTEGER) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>Preserves null leaves inside a list of structures.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task NestedNullLeaves()
    {
        const string sql = "SELECT replace_type([struct_pack(a := NULL::VARCHAR)], NULL::VARCHAR, NULL::INTEGER) AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var list = (System.Collections.IList)row[Result]!;
        var record = (IReadOnlyDictionary<string, object?>)list[0]!;
        await Assert.That(record["a"]).IsNull();
    }

    /// <summary>Retains a typed null nested structure from a declared column.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task NullStructureColumn()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE records (value STRUCT(a VARCHAR))", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO records VALUES (NULL)", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT replace_type(value, NULL::VARCHAR, NULL::INTEGER) AS result FROM records", CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>Rejects missing metadata, incorrect arity and failed conversions.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("replace_type()")]
    [Arguments("replace_type(1, NULL, NULL::INTEGER)")]
    [Arguments("replace_type(1, NULL::INTEGER, NULL)")]
    [Arguments("replace_type('bad', NULL::VARCHAR, NULL::INTEGER)")]
    [Arguments("replace_type(['bad']::VARCHAR[], NULL::VARCHAR, NULL::INTEGER)")]
    public async Task Invalid(string expression) =>
        await Assert.ThrowsAsync<FormatException>(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync());

    /// <summary>Infers row expressions when declaration metadata is unavailable.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task RuntimeInput()
    {
        Func<int, object?> source = static row => row == 0 ? null : "42";
        var text = new SqlLiteralReader<int>("unused").Read;
        var number = new SqlLiteralReader<int>(1).Read;
        var read = SqlReplaceType.Bind([source, text, number]);
        await Assert.That(read(0)).IsNull();
        await Assert.That(read(1)).IsEqualTo(Converted);
        await Assert.That(static () => SqlReplaceType.Bind<int>(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => SqlReplaceType.Bind([source, null!, number])).Throws<ArgumentNullException>();
        await Assert.That(() => SqlReplaceType.Bind([source, source, number])).Throws<FormatException>();
    }
}
