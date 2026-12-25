// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Native;

/// <summary>What a successful check of a database read. A damaged database raises an error instead.</summary>
/// <param name="Path">Checked file.</param>
/// <param name="Version">Latest committed version.</param>
/// <param name="Tables">Tables with their row counts.</param>
/// <param name="FileBytes">Size of the database file.</param>
/// <param name="LogBytes">Size of the change log.</param>
/// <param name="Segments">Number of files in the change log.</param>
/// <param name="Elapsed">Duration of the check.</param>
internal sealed record VerifyReport(string Path, long Version, IReadOnlyList<VerifiedTable> Tables, long FileBytes, long LogBytes, int Segments, TimeSpan Elapsed)
{
    /// <summary>Gets the total number of rows.</summary>
    internal long Rows
    {
        get
        {
            long rows = 0;
            foreach (var table in Tables)
            {
                rows += table.Rows;
            }

            return rows;
        }
    }

    /// <summary>Gets one sentence for the user.</summary>
    internal string Summary =>
        $"No errors found. Version {Version:N0} has {StatusText.Count(Tables.Count, "table")} and {StatusText.Rows(Rows)}.";
}
