// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks persisted schema and data after reopening a paged checkpoint.</summary>
internal static class RecoveredCatalogChecks
{
    /// <summary>Verifies metadata, mutations, views and row counts against the original input.</summary>
    /// <param name="recovered">Reopened file.</param>
    /// <param name="directory">Working directory for portable storage checks.</param>
    /// <param name="lag">Number of original input rows.</param>
    /// <returns>Whether all recovery checks passed.</returns>
    internal static async Task<bool> VerifyAsync(DatabaseFile recovered, string directory, int lag)
    {
        await TupleUnionChecks.VerifyAsync(recovered).ConfigureAwait(false);
        const string metadata = "SELECT data_type FROM information_schema.columns WHERE table_name = 'details' AND column_name = 'quantity'";
        var field = await recovered.Current.QuerySql(metadata, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (field["data_type"] is not "INTEGER")
        {
            return false;
        }

        _ = await recovered.ExecuteSqlAsync("INSERT INTO details (code) VALUES (1)", CancellationToken.None).ConfigureAwait(false);
        _ = await recovered.ExecuteSqlAsync("UPDATE details SET quantity = DEFAULT WHERE code = 1", CancellationToken.None).ConfigureAwait(false);
        var matches = await recovered.Current.QuerySql("SELECT code FROM units WHERE code = 1", CancellationToken.None).CountAsync().ConfigureAwait(false);
        _ = await recovered.ExecuteSqlAsync("DROP INDEX copied_id", CancellationToken.None).ConfigureAwait(false);
        var restoredCount = await recovered.Current.QuerySql("SELECT id FROM numbers", CancellationToken.None).CountAsync().ConfigureAwait(false);
        await recovered.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
        var imported = await recovered.Current.QuerySql("SELECT id FROM amounts WHERE amount = 2", CancellationToken.None).CountAsync().ConfigureAwait(false);

        var ignored = await recovered.ExecuteSqlAsync("INSERT INTO amounts (id, code) VALUES (5, 1) ON CONFLICT(code) DO NOTHING", CancellationToken.None).ConfigureAwait(false);
        const int expectedDetails = 2;
        return await PortableChecks.VerifyAsync(directory).ConfigureAwait(false)
            && await DurableChecks.VerifyWritesAsync(recovered, expectedDetails).ConfigureAwait(false)
            && matches == expectedDetails
            && restoredCount == lag + 1
            && imported == lag
            && ignored == 0;
    }
}
