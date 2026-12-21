// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Runs the SQL binding and execution checks against one database.</summary>
internal static class SqlExecutionChecks
{
    /// <summary>Checks macro scopes, windows, extended math and typed batch operators.</summary>
    /// <param name="database">Database shared by smoke checks.</param>
    /// <returns>Whether each operator produced the expected output.</returns>
    internal static async Task<bool> VerifyAsync(Database database) =>
        await MacroScopeChecks.VerifyAsync(database).ConfigureAwait(false)
        && await ExtendedMathChecks.VerifyAsync(database).ConfigureAwait(false)
        && await WindowOrdinalChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedGroupChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedComputedChecks.VerifyAsync(database).ConfigureAwait(false)
        && await VectorizedSortChecks.VerifyAsync(database).ConfigureAwait(false);
}
