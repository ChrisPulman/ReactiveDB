// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list casts, element conversions and declared type metadata.</summary>
public sealed class ListCastTests
{
    /// <summary>Expected integer value for the examples.</summary>
    private const int Two = 2;

    /// <summary>Converts list elements with both cast syntaxes before indexing.</summary>
    /// <param name="expression">List cast and extraction expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST(['1','2'] AS INTEGER[])[2]")]
    [Arguments("(['2']::INTEGER[])[1]")]
    public async Task CastsListElements(string expression)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(Two);
    }

    /// <summary>Converts nested lists while preserving null elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CastsNestedListsAndPreservesNulls()
    {
        const string sql = "SELECT (CAST([['1', NULL], ['2']] AS INTEGER[][]))[1][2] AS missing, "
            + "(CAST([['1', NULL], ['2']] AS INTEGER[][]))[2][1] AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["value"]).IsEqualTo(Two);
    }

    /// <summary>Strict list conversion fails if an element cannot be converted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StrictCastRejectsInvalidElement()
    {
        const string sql = "SELECT CAST([['1'], ['2', 'bad']] AS INTEGER[][]) AS result";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert list element at $[2][2].");
    }

    /// <summary>Tolerant list conversion nulls the entire result when a child fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCastRejectsInvalidElement()
    {
        const string sql = "SELECT TRY_CAST([['2'], ['bad', NULL]] AS INTEGER[][]) AS invalid, "
            + "(TRY_CAST(['2', NULL] AS INTEGER[]))[1] AS valid, "
            + "(TRY_CAST(['2', NULL] AS INTEGER[]))[2] AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["valid"]).IsEqualTo(Two);
        await Assert.That(row["invalid"]).IsNull();
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Reports canonical names for declared list column types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesListColumnTypes()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE list_types (numbers INTEGER[], prices DECIMAL(8,2)[])", token);
        var fields = await db.Current.QuerySql("DESCRIBE list_types", token).ToArrayAsync(token);
        await Assert.That(fields[0]["column_name"]).IsEqualTo("numbers");
        await Assert.That(fields[0]["column_type"]).IsEqualTo("INTEGER[]");
        await Assert.That(fields[1]["column_name"]).IsEqualTo("prices");
        await Assert.That(fields[1]["column_type"]).IsEqualTo("DECIMAL(8,2)[]");
    }
}
