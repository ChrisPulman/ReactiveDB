// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Smoke;

/// <summary>Runs the SQLite checks available for the installed package set.</summary>
internal static class SqliteChecks
{
    /// <summary>Checks optional live projections and core snapshot paths.</summary>
    /// <returns>Whether index and WAL checks passed.</returns>
    internal static async Task<bool> VerifyAsync()
    {
#if !CORE_ONLY
        await SqliteLiveProjectionChecks.VerifyAsync().ConfigureAwait(false);
#endif
#if FULL_RELEASE
        if (!await LiveScanChecks.VerifyAsync().ConfigureAwait(false)
            || !await RelationalScalarChecks.VerifyAsync().ConfigureAwait(false)
            || !await RelationalResultsChecks.VerifyAsync().ConfigureAwait(false))
        {
            return false;
        }
#endif
        return await SqliteIndexChecks.VerifyAsync().ConfigureAwait(false)
            && await SqliteIndexChecks.VerifyConstraintAsync().ConfigureAwait(false)
            && await SqliteWalChecks.VerifyAsync().ConfigureAwait(false);
    }
}
