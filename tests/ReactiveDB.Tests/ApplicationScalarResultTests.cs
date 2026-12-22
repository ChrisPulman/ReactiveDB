// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact callback result contracts through SQL execution.</summary>
public sealed class ApplicationScalarResultTests
{
    /// <summary>Application extension version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Exact decimal callback value.</summary>
    private const decimal DecimalValue = 123.4500M;

    /// <summary>Shared callback name for result validation.</summary>
    private const string ResultFunction = "app_result";

    /// <summary>Wrong CLR result despite a numerically representable value.</summary>
    private const long WrongResult = 1L;

    /// <summary>Expected callbacks before the second row fails validation.</summary>
    private const int FailedInsertCalls = 2;

    /// <summary>Rejects an incorrect span callback result without numeric coercion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SpanCallback_RejectsWrongDeclaredResult()
    {
        var database = await Loaded(ApplicationScalarFunction.Create(ResultFunction, [typeof(int)], typeof(int), static (_, _) => WrongResult));
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_result(1)", CancellationToken.None).SingleAsync())
            .Throws<InvalidOperationException>().WithMessage("Invalid scalar return type.");
    }

    /// <summary>Permits a null callback result even with a non-null integer input.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SpanCallback_ReturnedNullIsSqlNull()
    {
        var database = await Loaded(ApplicationScalarFunction.Create(ResultFunction, [typeof(int)], typeof(int), static (_, _) => null));
        var row = await database.Current.QuerySql("SELECT app_result(1) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Preserves exact decimal and boolean values and skips strict null inputs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StrictCallbacks_PreserveDecimalAndBooleanResults()
    {
        var decimalCalls = 0;
        var booleanCalls = 0;
        var database = await Loaded(
            ApplicationScalarFunction.Create<decimal, decimal>("app_decimal", value =>
            {
                decimalCalls++;
                return value;
            }),
            ApplicationScalarFunction.Create<bool, bool>("app_boolean", value =>
            {
                booleanCalls++;
                return value;
            }));
        var row = await database.Current.QuerySql("SELECT app_decimal(123.4500) AS d, app_boolean(TRUE) AS b, app_decimal(NULL) AS dn, app_boolean(NULL) AS bn", CancellationToken.None).SingleAsync();
        await Assert.That(row["d"]).IsEqualTo((object)DecimalValue);
        await Assert.That((bool)row["b"]!).IsTrue();
        await Assert.That(row["dn"]).IsNull();
        await Assert.That(row["bn"]).IsNull();
        await Assert.That(decimalCalls).IsEqualTo(1);
        await Assert.That(booleanCalls).IsEqualTo(1);
    }

    /// <summary>A late invalid result prevents publication of earlier inserted rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InsertSelect_InvalidResultDoesNotPublishRows()
    {
        var calls = 0;
        var database = await Loaded(ApplicationScalarFunction.Create(ResultFunction, [typeof(int)], typeof(int), (values, _) =>
        {
            calls++;
            return (int)values[0]! == 1 ? (object)1 : WrongResult;
        }));
        _ = await database.ExecuteSqlAsync("CREATE TABLE target (v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO target VALUES (9)", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO target SELECT app_result(v) FROM (VALUES (1), (2)) t(v)", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(calls).IsEqualTo(FailedInsertCalls);
        var rows = await database.Current.QuerySql("SELECT v FROM target", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        const int originalValue = 9;
        await Assert.That(rows[0]["v"]).IsEqualTo((object)originalValue);
    }

    /// <summary>Creates and activates the test extension.</summary>
    /// <param name="functions">Application functions to register.</param>
    /// <returns>Database with active callbacks.</returns>
    private static async Task<Database> Loaded(params ApplicationScalarFunction[] functions)
    {
        var database = new Database([new("results", Version, functions)]);
        _ = await database.ExecuteSqlAsync("LOAD results", CancellationToken.None);
        return database;
    }
}
