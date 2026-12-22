// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Verifies application-rooted delegates survive packaged Native AOT publishing.</summary>
internal static class ApplicationExtensionChecks
{
    /// <summary>Result of the zero-argument function.</summary>
    private const int FixedValue = 7;

    /// <summary>Checks explicit registration, SQL execution and independent activation.</summary>
    /// <returns>Completion of consumer verification.</returns>
    /// <exception cref="InvalidOperationException">The scalar result or activation scope is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        var extension = new ApplicationScalarExtension("business", "1.0.0", [
            ApplicationScalarFunction.Create<int, int>("app_twice", static value => value + value),
            ApplicationScalarFunction.Create<string, string>("app_label", static value => $"order:{value}"),
            ApplicationScalarFunction.Create("app_fixed", static () => FixedValue),
            ApplicationScalarFunction.Create<int, int, int>("app_add", static (left, right) => left + right),
            ApplicationScalarFunction.Create<int, int, int, int>("app_sum3", static (first, second, third) => first + second + third),
            ApplicationScalarFunction.Create(
                "app_nullable",
                [typeof(int)],
                typeof(int),
                static (values, _) => values[0] is int value ? value + 1 : -1,
                ScalarNullHandling.CalledOnNull),
        ]);
        var first = new Database([extension]);
        var second = new Database([extension]);
        _ = await first.ExecuteSqlAsync("INSTALL business", CancellationToken.None).ConfigureAwait(false);
        await RequireUnavailableAsync(first).ConfigureAwait(false);
        _ = await first.ExecuteSqlAsync("LOAD business", CancellationToken.None).ConfigureAwait(false);
        var row = await first.Current.QuerySql("SELECT app_twice(21) AS answer, app_label('a') AS label, app_twice(NULL) AS missing", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expected = 42;
        if (row["answer"] is not expected || row["label"] is not "order:a" || row["missing"] is not null)
        {
            throw new InvalidOperationException("Application scalar SQL smoke failed.");
        }

        await VerifyNewFunctionsAsync(first).ConfigureAwait(false);
        await RequireUnavailableAsync(second).ConfigureAwait(false);
        await RequireUnavailableAsync(new()).ConfigureAwait(false);
    }

    /// <summary>Checks typed arities and a span callback with explicit null handling.</summary>
    /// <param name="database">Database with the extension loaded.</param>
    /// <returns>Completion of scalar verification.</returns>
    /// <exception cref="InvalidOperationException">A scalar result is incorrect.</exception>
    private static async Task VerifyNewFunctionsAsync(Database database)
    {
        const string sql = "SELECT app_fixed() AS fixed_value, app_add(2, 3) AS sum, app_sum3(2, 3, 4) AS total, "
            + "app_add(NULL, 3) AS strict_null, app_nullable(4) AS present, app_nullable(NULL) AS missing";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int sum = 5;
        const int total = 9;
        const int missing = -1;
        if (row["fixed_value"] is not FixedValue || row["sum"] is not sum || row["total"] is not total
            || row["strict_null"] is not null || row["present"] is not sum || row["missing"] is not missing)
        {
            throw new InvalidOperationException("Application scalar arity or null handling smoke failed.");
        }
    }

    /// <summary>Requires missing or unactivated application functions to be inaccessible.</summary>
    /// <param name="database">Independent database scope.</param>
    /// <returns>Completion of visibility verification.</returns>
    /// <exception cref="InvalidOperationException">The scalar result or activation scope is incorrect.</exception>
    private static async Task RequireUnavailableAsync(Database database)
    {
        try
        {
            _ = await database.Current.QuerySql("SELECT app_twice(1)", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return;
        }

        throw new InvalidOperationException("Application scalar leaked across activation scopes.");
    }
}
