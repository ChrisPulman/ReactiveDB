// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises logical type construction through SQL.</summary>
public sealed class SqlMakeTypeTests
{
    /// <summary>Expected ValueName literal.</summary>
    private const string ValueName = "value";

    /// <summary>Validates canonical constructor results.</summary>
    /// <param name="expression">Constructor expression.</param>
    /// <param name="expected">Canonical declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("make_type('int')", "INTEGER")]
    [Arguments("make_type('decimal',10,2)", "DECIMAL(10,2)")]
    [Arguments("make_type('list',make_type('int'))", "INTEGER[]")]
    [Arguments("make_type('map',make_type('int'),make_type('varchar'))", "MAP(INTEGER,VARCHAR)")]
    [Arguments("make_type('array',make_type('int'),4)", "INTEGER[4]")]
    [Arguments("make_type('struct',x := make_type('int'))", "STRUCT(\"x\" INTEGER)")]
    [Arguments("make_type(' numeric ',38,38)", "DECIMAL(38,38)")]
    [Arguments("make_type('array',make_type('int'),1)", "INTEGER[1]")]
    [Arguments("make_type('union',x := make_type('int'),y := make_type('varchar'))", "UNION(\"x\" INTEGER,\"y\" VARCHAR)")]
    [Arguments("make_type('struct',\"a\"\"b\" := make_type('int'))", "STRUCT(\"a\"\"b\" INTEGER)")]
    public async Task Constructs(string expression, string expected)
    {
        await foreach (var row in new Database().Current.QuerySql($"SELECT {expression} AS value", CancellationToken.None))
        {
            await Assert.That(((SqlLogicalType)row[ValueName]!).Name.Replace(" ", string.Empty, StringComparison.Ordinal)).IsEqualTo(expected.Replace(" ", string.Empty, StringComparison.Ordinal));
        }
    }

    /// <summary>Materializes TYPE results without losing their declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Materializes()
    {
        const long expectedRows = 3;
        var database = new Database();
        await Assert.That(await database.ExecuteSqlAsync("CREATE TABLE types AS SELECT make_type('DECIMAL',10,2) AS value FROM range(3)", CancellationToken.None)).IsEqualTo(expectedRows);
        await foreach (var row in database.Current.QuerySql("SELECT value FROM types", CancellationToken.None))
        {
            await Assert.That(((SqlLogicalType)row[ValueName]!).Name).IsEqualTo("DECIMAL(10,2)");
        }

        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO types VALUES (1)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects malformed parameters.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("make_type(NULL)")]
    [Arguments("make_type('int',x := make_type('int'))")]
    [Arguments("make_type('struct',x := make_type('int'),x := make_type('int'))")]
    [Arguments("make_type('int',1)")]
    [Arguments("make_type('list','int')")]
    [Arguments("make_type('decimal',1.5,0)")]
    [Arguments("make_type('decimal',10,NULL)")]
    [Arguments("make_type('struct',x := make_type('int'),X := make_type('int'))")]
    [Arguments("make_type('struct',x := 'int')")]
    [Arguments("make_type('map',make_type('int'),'int')")]
    public async Task Rejects(string expression) =>
        await Assert.That(async () =>
        {
            await foreach (var row in new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None))
            {
                _ = row;
            }
        }).Throws<ArgumentException>();

    /// <summary>Validates precision, scale, array length and type names before returning a descriptor.</summary>
    /// <param name="expression">Invalid declaration constructor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("make_type('decimal',0,0)")]
    [Arguments("make_type('decimal',39,0)")]
    [Arguments("make_type('decimal',10,11)")]
    [Arguments("make_type('decimal',10,-1)")]
    [Arguments("make_type('array',make_type('int'),0)")]
    [Arguments("make_type('array',make_type('int'),-1)")]
    [Arguments("make_type('unknown')")]
    public async Task RejectsInvalidDeclarations(string expression)
    {
        var database = new Database();
        await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        var row = await database.Current.QuerySql("SELECT make_type('int') AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row[ValueName]).IsEqualTo(SqlLogicalType.Parse("INTEGER"));
    }
}
