// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application scalar volatility in restricted expression scopes.</summary>
public sealed class ApplicationScalarConstantTests
{
    /// <summary>Version of the test extension.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Expected value of the identity functions.</summary>
    private const int Sample = 7;

    /// <summary>Rejects volatile TRY children and non-immutable constant expressions before invoking callbacks.</summary>
    /// <param name="sql">Statement containing a restricted function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT TRY(app_volatile(7))")]
    [Arguments("SELECT TRY(COALESCE(NULL, APP_VOLATILE(7)))")]
    [Arguments("SELECT TRY(list_transform([7], x -> app_volatile(x)))")]
    [Arguments("SELECT constant_or_null(app_volatile(7), 1)")]
    [Arguments("SELECT constant_or_null(app_stable(7), 1)")]
    [Arguments("SELECT constant_or_null(list_transform([7], x -> app_stable(x)), 1)")]
    [Arguments("SELECT decimal_division(10, 2, app_stable(1))")]
    public async Task RestrictedScope_RejectsNonConstantOrVolatileCallback(string sql)
    {
        var calls = 0;
        int CountCall(int value)
        {
            calls++;
            return value;
        }

        var db = new Database([new("policies", BundleVersion, [
            ApplicationScalarFunction.Create<int, int>("app_volatile", CountCall),
            ApplicationScalarFunction.Create<int, int>("app_stable", CountCall, ScalarVolatility.Stable),
        ])]);
        _ = await db.ExecuteSqlAsync("LOAD policies", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(calls).IsEqualTo(0);
    }

    /// <summary>Allows immutable constants and stable TRY children while retaining ordinary volatile calls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LegalScopes_AllowRegisteredCallbacks()
    {
        var db = new Database([new("policies", BundleVersion, [
            ApplicationScalarFunction.Create<int, int>("app_immutable", static value => value, ScalarVolatility.Immutable),
            ApplicationScalarFunction.Create<int, int>("app_stable", static value => value, ScalarVolatility.Stable),
            ApplicationScalarFunction.Create<int, int>("app_volatile", static value => value),
        ])]);
        _ = await db.ExecuteSqlAsync("LOAD policies", CancellationToken.None);
        const string sql = "SELECT constant_or_null(APP_IMMUTABLE(7), 1) AS constant_value, "
            + "TRY(app_stable(7)) AS stable_value, TRY(app_immutable(7)) AS immutable_value, app_volatile(7) AS ordinary_value";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["constant_value"]).IsEqualTo(Sample);
        await Assert.That(row["stable_value"]).IsEqualTo(Sample);
        await Assert.That(row["immutable_value"]).IsEqualTo(Sample);
        await Assert.That(row["ordinary_value"]).IsEqualTo(Sample);
    }
}
