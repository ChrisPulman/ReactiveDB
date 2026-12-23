// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal built-in signatures and execution through SQL.</summary>
public sealed class SignatureTemporalTests
{
    /// <summary>Catalog signatures advertise executable temporal functions and parameter types.</summary>
    /// <param name="name">Catalog function name.</param>
    /// <param name="resultType">Advertised result type.</param>
    /// <param name="parameterTypes">Comma-separated argument types.</param>
    /// <param name="expression">Representative invocation.</param>
    /// <param name="expected">Expected textual invocation result.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("monthname", "VARCHAR", "ANY", "monthname(DATE '2024-01-02')", "January")]
    [Arguments("days_in_month", "INTEGER", "ANY", "days_in_month(DATE '2024-02-01')", "29")]
    [Arguments("datediff", "BIGINT", "VARCHAR,ANY,ANY", "datediff('day',DATE '2024-01-01',DATE '2024-01-04')", "3")]
    [Arguments("julian", "DOUBLE", "ANY", "julian(DATE '1970-01-01')", "2440588")]
    public async Task CatalogMatchesExecution(string name, string resultType, string parameterTypes, string expression, string expected)
    {
        var database = new Database();
        var query = $"SELECT return_type, parameter_types, function_type FROM reactivedb_functions() WHERE function_name = '{name}'";
        var metadata = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(metadata["return_type"]).IsEqualTo(resultType);
        await Assert.That(metadata["function_type"]).IsEqualTo("scalar");
        await Assert.That(string.Join(',', (IReadOnlyList<string>)metadata["parameter_types"]!)).IsEqualTo(parameterTypes);
        var row = await database.Current.QuerySql($"SELECT CAST({expression} AS VARCHAR) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Optional constructor arities have distinct catalog rows and both execute.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DateConstructorArities()
    {
        var database = new Database();
        const string query = "SELECT parameter_types, return_type FROM reactivedb_functions() WHERE function_name = 'make_date'";
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        const int expectedOverloads = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedOverloads);
        var arities = new HashSet<int>();
        foreach (var row in rows)
        {
            await Assert.That(row["return_type"]).IsEqualTo("DATE");
            _ = arities.Add(((IReadOnlyList<string>)row["parameter_types"]!).Count);
        }

        const int parts = 3;
        await Assert.That(arities.SetEquals([1, parts])).IsTrue();
        await GroupingAssertions.CheckAsync("SELECT make_date(0)::VARCHAR, make_date(2024,1,2)::VARCHAR", [["1970-01-01", "2024-01-02"]]);
    }
}
