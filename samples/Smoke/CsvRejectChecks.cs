// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises tolerant CSV imports in the Native AOT consumer.</summary>
internal static class CsvRejectChecks
{
    /// <summary>Checks skipped conversion errors, reject metadata, and null padding.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The CSV result or reject metadata is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        using var reader = new StringReader("id,name\n1,Alice\nbad,Bob\n2\n");
        const string sql = "SELECT * FROM read_csv_auto('input', header=true, columns={'id':'INTEGER','name':'VARCHAR'}, ignore_errors=true, null_padding=true)";
        const int lastId = 2;
        const int expectedRows = 2;
        const long rejectedRecord = 3;
        var rejects = new List<CsvReject>();
        var rows = await reader.QueryCsvWithRejectsAsync(sql, rejects.Add, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != expectedRows || rows[0]["id"] is not 1 || rows[0]["name"] is not "Alice"
            || rows[1]["id"] is not lastId || rows[1]["name"] is not null
            || rejects.Count != 1 || rejects[0].RecordNumber != rejectedRecord || rejects[0].FieldNumber != 1
            || rejects[0].Reason != CsvRejectReason.Conversion)
        {
            throw new InvalidOperationException("Tolerant CSV import returned unexpected rows or reject metadata.");
        }
    }
}
