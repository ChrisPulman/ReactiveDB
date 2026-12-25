// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Writes the report of a check for people.</summary>
internal static class CheckText
{
    /// <summary>Most tables listed.</summary>
    private const int MaximumTables = 100;

    /// <summary>Writes what a successful check read.</summary>
    /// <param name="report">Result.</param>
    /// <returns>The text.</returns>
    internal static string Write(VerifyReport report)
    {
        var lines = new List<string>
        {
            report.Path,
            string.Empty,
            report.Summary,
            $"File: {StatusText.Size(report.FileBytes)}. Change log: {(report.Segments == 0 ? "empty" : $"{StatusText.Size(report.LogBytes)} in {StatusText.Count(report.Segments, "commit")}")}.",
            $"The check took {StatusText.Duration(report.Elapsed)}.",
        };
        if (report.Tables.Count != 0)
        {
            lines.Add(string.Empty);
        }

        for (var index = 0; index < Math.Min(MaximumTables, report.Tables.Count); index++)
        {
            var table = report.Tables[index];
            lines.Add($"{table.Schema}.{table.Name}: {StatusText.Rows(table.Rows)}");
        }

        if (report.Tables.Count > MaximumTables)
        {
            lines.Add($"and {StatusText.Count(report.Tables.Count - MaximumTables, "more table")}");
        }

        return string.Join(Environment.NewLine, lines);
    }
}
