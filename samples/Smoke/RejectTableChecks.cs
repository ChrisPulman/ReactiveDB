// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks the CSV reject tables under Native AOT.</summary>
internal static class RejectTableChecks
{
    /// <summary>Stores, reads and clears the rejects of one file.</summary>
    /// <returns>Completion of the reject table checks.</returns>
    /// <exception cref="InvalidOperationException">A stored value is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const string sql = "SELECT * FROM read_csv('rejects.csv', columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true, store_rejects=true)";
        const long record = 3;
        var token = CancellationToken.None;
        var root = Directory.CreateTempSubdirectory("reactivedb-rejects-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "rejects.csv"), "id,name\n1,Ada\nbad,Lin\n").ConfigureAwait(false);
            var database = new Database { FileTransferRoot = root.FullName };
            var accepted = await database.QueryFilesSqlAsync(sql, token).CountAsync().ConfigureAwait(false);
            var reject = await database.Current.QuerySql("SELECT * FROM reactivedb_rejects()", token).SingleAsync().ConfigureAwait(false);
            var scan = await database.Current.QuerySql("SELECT * FROM reactivedb_reject_scans()", token).SingleAsync().ConfigureAwait(false);
            _ = await database.ExecuteSqlAsync("RESET REJECTS", token).ConfigureAwait(false);
            var remaining = await database.Current.QuerySql("SELECT * FROM reactivedb_rejects()", token).CountAsync().ConfigureAwait(false);
            if (accepted != 1 || remaining != 0 || reject["file"] is not "rejects.csv" || reject["record_number"] is not record || reject["field_number"] is not 1
                || reject["column_name"] is not "id" || reject["error_code"] is not "CSV_CONVERSION" || scan["stored_rejects"] is not 1)
            {
                throw new InvalidOperationException("Reject table smoke returned incorrect values.");
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
