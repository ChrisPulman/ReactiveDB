// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks built-in function signatures through the Native AOT package consumer.</summary>
internal static class SignatureChecks
{
    /// <summary>Checks scalar and table catalog visibility alongside actual SQL invocation.</summary>
    /// <returns>Completion of signature verification.</returns>
    /// <exception cref="InvalidOperationException">A built-in is absent from discovery or returns an unexpected value.</exception>
    internal static async Task VerifyAsync()
    {
        const double expectedRoot = 3D;
        const long expectedRows = 3L;
        var database = new Database();
        var token = CancellationToken.None;
        var signatures = await database.Current.QuerySql(
            "SELECT function_name, function_type, internal FROM reactivedb_functions() WHERE function_name IN ('sqrt', 'range')",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (!Array.Exists(signatures, static row => row["function_name"] is "sqrt" && row["function_type"] is "scalar" && row["internal"] is true)
            || !Array.Exists(signatures, static row => row["function_name"] is "range" && row["function_type"] is "table" && row["internal"] is true))
        {
            throw new InvalidOperationException("Built-in signature visibility smoke failed.");
        }

        var scalar = await database.Current.QuerySql("SELECT sqrt(9) AS root", token).SingleAsync(token).ConfigureAwait(false);
        var table = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM range(3)", token).SingleAsync(token).ConfigureAwait(false);
        if (scalar["root"] is not expectedRoot || table["n"] is not expectedRows)
        {
            throw new InvalidOperationException("Discovered built-in invocation smoke failed.");
        }
    }
}
