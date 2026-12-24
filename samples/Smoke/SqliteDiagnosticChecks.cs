// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks diagnostic SQL binding through the existing provider-free Native AOT fixture.</summary>
internal static class SqliteDiagnosticChecks
{
    /// <summary>Checks eager validation and the parameterless EXPLAIN scan command path.</summary>
    /// <returns>Whether invalid diagnostics remain unopened and a valid explain command reaches the provider.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        const int fixtureRows = 2;
        const string expected = "EXPLAIN QUERY PLAN SELECT \"main\".\"items\".\"id\" FROM \"main\".\"items\" ORDER BY \"main\".\"items\".\"id\" ASC";
        var opened = 0;
        var connection = new SqliteLiveProjectionChecks.ProjectionConnection();
        var database = new RelationalDatabase(() =>
        {
            _ = Interlocked.Increment(ref opened);
            return connection;
        });
        if (!ValidArguments(database) || Volatile.Read(ref opened) != 0)
        {
            return false;
        }

        var options = new RelationalScan { Columns = ["id"], OrderBy = [new("id", false)] };
        var rows = await SqliteLive.ExplainScanAsync(database, "items", "main", options, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return Volatile.Read(ref opened) == 1 && rows.Length == fixtureRows && connection.LastCommand == expected;
    }

    /// <summary>Checks validation synchronously without creating or enumerating provider commands.</summary>
    /// <param name="database">Recording database.</param>
    /// <returns>Whether each diagnostic rejects invalid arguments eagerly.</returns>
    private static bool ValidArguments(RelationalDatabase database) =>
        Rejects<ArgumentOutOfRangeException>(() => _ = SqliteLive.IntegrityCheckAsync(database, "main", 0, CancellationToken.None))
        && Rejects<ArgumentOutOfRangeException>(() => _ = SqliteLive.QuickCheckAsync(database, "main", 0, CancellationToken.None))
        && Rejects<ArgumentException>(() => _ = SqliteLive.StorageAsync(database, "bad\0schema", CancellationToken.None))
        && Rejects<ArgumentNullException>(static () => _ = SqliteLive.ExplainScanAsync(null!, "items", "main", new(), CancellationToken.None));

    /// <summary>Checks the exception from an eager API call.</summary>
    /// <typeparam name="TException">Expected argument validation error.</typeparam>
    /// <param name="call">API invocation without enumeration.</param>
    /// <returns>Whether the required exception is thrown immediately.</returns>
    private static bool Rejects<TException>(Action call)
        where TException : ArgumentException
    {
        try
        {
            call();
        }
        catch (TException)
        {
            return true;
        }

        return false;
    }
}
#endif
