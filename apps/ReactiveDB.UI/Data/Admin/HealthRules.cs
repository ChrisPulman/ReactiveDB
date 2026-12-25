// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Turns the metrics of a source into remarks that a person can act on.</summary>
internal static class HealthRules
{
    /// <summary>List of sessions.</summary>
    internal const string SessionsReport = "sessions";

    /// <summary>List of indexes.</summary>
    internal const string IndexesReport = "indexes";

    /// <summary>Command that runs maintenance.</summary>
    internal const string MaintainCommand = "maintain";

    /// <summary>Share of connections that is worth a warning.</summary>
    private const double ManyConnections = 0.8;

    /// <summary>Share of pages found in memory below which more memory helps.</summary>
    private const double PoorCache = 0.9;

    /// <summary>Requested pages below which the share means nothing.</summary>
    private const double EnoughRequests = 100_000;

    /// <summary>Share of transaction numbers that is worth a warning.</summary>
    private const double ManyTransactions = 0.5;

    /// <summary>Free share of a file that is worth a remark.</summary>
    private const double MuchFree = 0.2;

    /// <summary>Free bytes that are worth a remark.</summary>
    private const double EnoughFree = 8 * 1024 * 1024;

    /// <summary>Share of slow statements that is worth a remark.</summary>
    private const double ManySlow = 0.01;

    /// <summary>Converts a share to percent.</summary>
    private const double Percent = 100;

    /// <summary>Judges every metric.</summary>
    /// <param name="metrics">Rows of a metric, its value and its limit.</param>
    /// <returns>Remarks in the order of the metrics.</returns>
    internal static List<AdminFinding> Judge(AdminTable metrics)
    {
        var findings = new List<AdminFinding>();
        foreach (var row in metrics.Rows)
        {
            var value = AdminText.Number(row[1]) ?? 0;
            var limit = row.Length > 1 + 1 ? AdminText.Number(row[1 + 1]) ?? 0 : 0;
            if (JudgeShare(CellText.Format(row[0]), value, limit) is { } share)
            {
                findings.Add(share);
            }
            else if (value >= 1 && JudgeCount(CellText.Format(row[0]), (long)value) is { } count)
            {
                findings.Add(count);
            }
        }

        return findings;
    }

    /// <summary>Judges a metric that has a limit.</summary>
    /// <param name="metric">Name of the metric.</param>
    /// <param name="value">Present value.</param>
    /// <param name="limit">Largest value.</param>
    /// <returns>A remark, or null.</returns>
    private static AdminFinding? JudgeShare(string metric, double value, double limit)
    {
        if (limit <= 0)
        {
            return null;
        }

        var share = value / limit;
        return metric switch
        {
            HealthMetric.Connections when share >= ManyConnections => new(
                FindingLevel.Warning,
                $"{value:N0} of {limit:N0} connections are used",
                "New connections are refused when none is left. Look for sessions that nobody needs.") { Report = SessionsReport },
            HealthMetric.Cache when limit >= EnoughRequests && share < PoorCache => new(
                FindingLevel.Note,
                $"{share * Percent:N0}% of the data is read from memory",
                "The remaining reads need the disk. More memory for the server or better indexes can help."),
            HealthMetric.Wraparound when share >= ManyTransactions => new(
                FindingLevel.Danger,
                "Transaction numbers are running out",
                $"{share * Percent:N0}% of them are used. The server refuses changes when none is left. Run Vacuum on the whole database.") { Command = MaintainCommand },
            HealthMetric.Free when value >= EnoughFree && share >= MuchFree => new(
                FindingLevel.Note,
                $"{StatusText.Size((long)value)} of the space is unused",
                "Deleted rows left it behind, or the file was made larger. New rows use it first. Compact the database to give it back to the disk.") { Command = MaintainCommand },
            HealthMetric.Slow when share >= ManySlow => new(
                FindingLevel.Note,
                StatusText.Count((long)value, "slow statement"),
                "They took longer than the limit long_query_time of the server."),
            _ => null,
        };
    }

    /// <summary>Counts tables.</summary>
    /// <param name="count">Number.</param>
    /// <returns>The number with its unit.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Tables(long count) => StatusText.Count(count, "table");

    /// <summary>Judges a metric that counts problems.</summary>
    /// <param name="metric">Name of the metric.</param>
    /// <param name="count">Number of problems.</param>
    /// <returns>A remark, or null.</returns>
    private static AdminFinding? JudgeCount(string metric, long count) => metric switch
    {
        HealthMetric.Blocked => new(
            FindingLevel.Warning,
            $"{StatusText.Count(count, "session")} waiting for another session",
            "A lock of another session stops the work. The list shows who holds it.") { Report = SessionsReport },
        HealthMetric.Idle => new(
            FindingLevel.Warning,
            $"{StatusText.Count(count, "unfinished transaction")} without work",
            "A transaction that stays open keeps its locks and prevents cleaning up. End it with COMMIT or ROLLBACK, or end the session.") { Report = SessionsReport },
        HealthMetric.Invalid => new(
            FindingLevel.Warning,
            count == 1 ? "1 index cannot be used" : $"{count:N0} indexes cannot be used",
            "Building the index was interrupted. Remove it or build it again.") { Report = IndexesReport },
        HealthMetric.Dead => new(
            FindingLevel.Note,
            $"{Tables(count)} with many deleted rows",
            "Deleted and replaced rows still need space and slow down reading. Vacuum makes the space usable again.") { Command = MaintainCommand, Report = NativeHealth.TablesReport },
        HealthMetric.Unanalyzed => new(
            FindingLevel.Note,
            $"{Tables(count)} without statistics",
            "Without them, the number of matching rows is a guess. Update the statistics for better query plans.") { Command = "update-statistics" },
        HealthMetric.Keys => new(
            FindingLevel.Note,
            $"{Tables(count)} without a primary key",
            "Rows without a key cannot be told apart, so they are harder to edit, compare and replicate.") { Report = NativeHealth.TablesReport },
        HealthMetric.Engine => new(
            FindingLevel.Note,
            $"{Tables(count)} without transactions",
            "These tables use an old storage engine. A crash can damage them, and foreign keys are ignored.") { Report = NativeHealth.TablesReport },
        _ => null,
    };
}
