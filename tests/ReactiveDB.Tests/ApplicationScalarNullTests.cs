// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks application scalar null policies through SQL.</summary>
public sealed class ApplicationScalarNullTests
{
    /// <summary>Extension bundle version.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Called-on-null callback result when the first argument is null.</summary>
    private const string MissingValue = "missing";

    /// <summary>Strict functions skip nulls, while called-on-null functions observe them and may return null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullPoliciesControlCallbackInvocation()
    {
        var strictCalls = 0;
        var nullableCalls = 0;
        var strict = ApplicationScalarFunction.Create("app_strict", [typeof(int), typeof(string)], typeof(int), (arguments, _) =>
        {
            strictCalls++;
            return arguments[0];
        });
        var nullable = ApplicationScalarFunction.Create(
            "app_nullable",
            [typeof(int), typeof(string)],
            typeof(string),
            (arguments, _) =>
            {
                nullableCalls++;
                return arguments[0] is null ? MissingValue : arguments[1];
            },
            ScalarNullHandling.CalledOnNull);
        await Assert.That(strict.NullHandling).IsEqualTo(ScalarNullHandling.Strict);
        await Assert.That(nullable.NullHandling).IsEqualTo(ScalarNullHandling.CalledOnNull);
        var database = new Database([new("nulls", BundleVersion, [strict, nullable])]);
        _ = await database.ExecuteSqlAsync("LOAD nulls", CancellationToken.None);
        const string sql = "SELECT app_strict(NULL, 'x') AS first_null, app_strict(5, NULL) AS second_null, "
            + "app_strict(5, 'x') AS present, app_nullable(NULL, 'x') AS handled, app_nullable(5, NULL) AS returned_null";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int presentValue = 5;
        const int expectedNullableCalls = 2;
        await Assert.That(row["first_null"]).IsNull();
        await Assert.That(row["second_null"]).IsNull();
        await Assert.That(row["present"]).IsEqualTo(presentValue);
        await Assert.That(row["handled"]).IsEqualTo(MissingValue);
        await Assert.That(row["returned_null"]).IsNull();
        await Assert.That(strictCalls).IsEqualTo(1);
        await Assert.That(nullableCalls).IsEqualTo(expectedNullableCalls);
    }

    /// <summary>Strict null handling still validates a later non-null argument's exact type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StrictNullDoesNotSkipLaterArgumentValidation()
    {
        var calls = 0;
        var function = ApplicationScalarFunction.Create("app_pair", [typeof(int), typeof(string)], typeof(int), (_, _) => ++calls);
        var database = new Database([new("nulls", BundleVersion, [function])]);
        _ = await database.ExecuteSqlAsync("LOAD nulls", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_pair(NULL, 1)", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        await Assert.That(calls).IsEqualTo(0);
    }
}
