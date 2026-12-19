// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Verifies application-rooted delegates survive packaged Native AOT publishing.</summary>
internal static class ApplicationExtensionChecks
{
    /// <summary>Checks explicit registration, SQL execution and independent activation.</summary>
    /// <returns>Completion of consumer verification.</returns>
    /// <exception cref="InvalidOperationException">The scalar result or activation scope is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        var extension = new ApplicationScalarExtension("business", "1.0.0", [
            ApplicationScalarFunction.Create<int, int>("app_twice", static value => value + value),
            ApplicationScalarFunction.Create<string, string>("app_label", static value => $"order:{value}"),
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

        await RequireUnavailableAsync(second).ConfigureAwait(false);
        await RequireUnavailableAsync(new()).ConfigureAwait(false);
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
