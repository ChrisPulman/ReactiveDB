// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks host-rooted CSV dialect options and rejection callbacks under Native AOT.</summary>
internal static class FileDialectChecks
{
    /// <summary>Checks custom quoting, null markers, skipped preambles and tolerated conversion errors.</summary>
    /// <returns>Completion of file dialect verification.</returns>
    /// <exception cref="InvalidOperationException">The dialect results or rejection metadata are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int maximumBytes = 1_024;
        const string filename = "dialect.csv";
        const string sql = "SELECT id, name FROM read_csv('dialect.csv', header=true, quote='|', nullstr='NA', skip=1, "
            + "columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true) ORDER BY id";
        var root = Directory.CreateTempSubdirectory("reactivedb-file-dialect-");
        var token = CancellationToken.None;
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(root.FullName, filename),
                "preamble\nid,name\n1,|alpha,beta|\nbad,discard\n2,NA\n",
                token).ConfigureAwait(false);
            var rejects = new List<(string Path, CsvReject Reject)>();
            var options = new FileQueryOptions(maximumBytes) { CsvRejected = (relativePath, reject) => rejects.Add((relativePath, reject)) };
            var database = new Database { FileTransferRoot = root.FullName };
            var rows = await database.QueryFilesSqlAsync(sql, options, token).ToArrayAsync(token).ConfigureAwait(false);
            if (!ValidRows(rows))
            {
                throw new InvalidOperationException("File CSV dialect smoke returned incorrect rows.");
            }

            if (rejects.Count != 1 || rejects[0].Path != filename
                || rejects[0].Reject.FieldNumber != 1 || rejects[0].Reject.Reason != CsvRejectReason.Conversion)
            {
                throw new InvalidOperationException("File CSV rejection callback smoke failed.");
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Checks typed identifiers, custom-quoted text and the configured null marker.</summary>
    /// <param name="rows">Rows ordered by identifier.</param>
    /// <returns>Whether both accepted rows match the source.</returns>
    private static bool ValidRows(IReadOnlyDictionary<string, object?>[] rows)
    {
        const int expectedRows = 2;
        const int finalId = 2;
        return rows.Length == expectedRows && rows[0]["id"] is 1 && rows[0]["name"] is "alpha,beta"
            && rows[1]["id"] is finalId && rows[1]["name"] is null;
    }
}
