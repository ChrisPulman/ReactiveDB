// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks CSV column options, comments, date layouts and detection under Native AOT.</summary>
internal static class CsvOptionChecks
{
    /// <summary>Reads one detected file and one file with explicit options.</summary>
    /// <returns>Completion of the option checks.</returns>
    /// <exception cref="InvalidOperationException">A value or type is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const string sql = "SELECT * FROM read_csv('options.csv', auto_detect=true, comment='#', dateformat='%d/%m/%Y', "
            + "timestampformat='%d/%m/%Y %H:%M', types={'zip':'VARCHAR'}, force_not_null=['note'])";
        const string renamed = "SELECT a, b FROM read_csv('names.csv', header=false, names=['a','b'])";
        const int day = 3;
        const int month = 2;
        const int hour = 4;
        var root = Directory.CreateTempSubdirectory("reactivedb-csv-options-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "options.csv"), "# export\nzip;day;at;note\n00501;03/02/2026;03/02/2026 04:05;#none\n").ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "names.csv"), "1,x\n").ConfigureAwait(false);
            var database = new Database { FileTransferRoot = root.FullName };
            var row = await database.QueryFilesSqlAsync(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
            var named = await database.QueryFilesSqlAsync(renamed, CancellationToken.None).SingleAsync().ConfigureAwait(false);
            if (row["zip"] is not "00501" || row["day"] is not DateOnly { Day: day, Month: month } || row["at"] is not DateTime { Hour: hour }
                || row["note"] is not "" || named["a"] is not 1L || named["b"] is not "x")
            {
                throw new InvalidOperationException("CSV option smoke returned incorrect values.");
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
