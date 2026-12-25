// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Identities of the commands that look after a source.</summary>
internal static class CommandNames
{
    /// <summary>Folds the change log into the database file.</summary>
    internal const string MergeLog = NativeHealth.MergeCommand;

    /// <summary>Writes an in-memory database to a file.</summary>
    internal const string SaveMemory = NativeHealth.SaveCommand;

    /// <summary>Writes a consistent copy.</summary>
    internal const string BackUp = Shell.CommandIds.BackUp;

    /// <summary>Restores a backup into a new file.</summary>
    internal const string Restore = "restore-backup";

    /// <summary>Checks an open database for damage.</summary>
    internal const string Check = "check-source";

    /// <summary>Checks a closed database for damage.</summary>
    internal const string CheckFile = "verify";

    /// <summary>Rewrites a database in another file format.</summary>
    internal const string ConvertFormat = "convert-format";

    /// <summary>Updates the statistics of every table.</summary>
    internal const string UpdateStatistics = "update-statistics";

    /// <summary>Calculates the rows of a materialized view again.</summary>
    internal const string RefreshView = "refresh-view";

    /// <summary>Runs maintenance on a table or database.</summary>
    internal const string Maintain = "maintain";

    /// <summary>Shows the command line of the backup tool of a server.</summary>
    internal const string BackupCommand = "backup-command";

    /// <summary>Copies a description of a source as Markdown.</summary>
    internal const string CopyReport = "copy-report";
}
