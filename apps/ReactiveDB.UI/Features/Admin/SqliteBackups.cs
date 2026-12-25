// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Writes, checks and restores copies of SQLite files.</summary>
internal static class SqliteBackups
{
    /// <summary>Field that checks a backup afterwards.</summary>
    private const string CheckField = "check";

    /// <summary>Creates the list of backups.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">SQLite file.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static AdminReport Report(AppShell shell, ProviderSession session) => Backups.Report(shell, session, RestoreAsync, CheckAsync);

    /// <summary>Asks for a destination and writes a consistent copy.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">SQLite file.</param>
    /// <returns>Whether a backup was written.</returns>
    internal static async Task<bool> WriteAsync(AppShell shell, ProviderSession session)
    {
        var name = $"{BackupFiles.Suggest(session.Location, TimeProvider.System.GetLocalNow())}{Path.GetExtension(session.Location)}";
        var extension = Path.GetExtension(name);
        var form = Backups.NewFile($"Back up {session.Name}", "Back up", Path.Combine(Backups.FolderFor(shell, session.Location), name), extension);
        var spec = form with
        {
            Reserves = session,
            Text = "The copy contains everything that is committed now and no unused space. The file can be used while it is written.",
            Fields =
            [
                form.Fields[0] with { Label = "File", FileTypes = [] },
                FormField.Check(CheckField, "Check the backup afterwards", true) with { Help = "Reads the finished copy again, so that you know that it can be used." },
            ],
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return false;
        }

        var path = Backups.PathOf(values, extension);
        var isChecked = values.Flag(CheckField);
        var request = new WorkRequest($"Backing up {session.Name}", session) { Loss = WorkRequest.Repeat };
        var (succeeded, references) = await shell.Work.RunAsync(request, (progress, token) => SqliteReports.BackUpAsync(session, path, isChecked, new TextProgress(progress), token));
        if (!succeeded)
        {
            return false;
        }

        Backups.Remember(shell, path);
        shell.Work.Report(references!.Count == 0
            ? Backups.Outcome(path, isChecked)
            : $"Backed up to {path}. The copy is complete. Like the original, it has {string.Join("; ", references)}.");
        return true;
    }

    /// <summary>Checks an open file and shows what was found.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="request">Description and reserved source.</param>
    /// <param name="open">Opens the file to check, or returns the open source.</param>
    /// <returns>Completion of the report.</returns>
    internal static async Task ShowCheckAsync(AppShell shell, WorkRequest request, Func<IProgress<string>, CancellationToken, Task<List<string>>> open)
    {
        var (succeeded, problems) = await shell.Work.RunAsync(request, (progress, token) => open(new TextProgress(progress), token));
        if (!succeeded)
        {
            return;
        }

        if (problems!.Count == 0)
        {
            shell.Work.Report("No errors were found.");
            await shell.Dialogs.MessageAsync("No errors found", "The pages of the file, its indexes and its foreign keys are in order.");
            return;
        }

        var title = $"{StatusText.Count(problems.Count, "problem")} found";
        shell.Work.Report($"{title}.");
        const string advice = "Rows without a matching row can be corrected with SQL. Rebuild indexes repairs damaged indexes. For other damage, keep the file as it is and restore a backup.";
        var lines = string.Join($"{Environment.NewLine}- ", problems);
        await shell.Dialogs.MessageAsync(title, $"- {lines}{Environment.NewLine}{Environment.NewLine}{advice}");
    }

    /// <summary>Checks a backup.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the report.</returns>
    private static Task CheckAsync(AdminTarget target)
    {
        var path = target.Row.Text(AdminNames.Path);
        return ShowCheckAsync(target.Shell, new($"Checking {Path.GetFileName(path)}"), async (progress, token) =>
        {
            await using var session = (ProviderSession)await SourceFactory.OpenSqliteAsync(path, false, true, token).ConfigureAwait(false);
            return await SqliteReports.CheckAsync(session, progress, token).ConfigureAwait(false);
        });
    }

    /// <summary>Asks for a new file, copies a backup to it and opens it.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task RestoreAsync(AdminTarget target)
    {
        var backup = target.Row.Text(AdminNames.Path);
        var extension = Path.GetExtension(backup);
        var form = Backups.NewFile($"Restore {Path.GetFileName(backup)}", "Restore", BackupFiles.SuggestRestored(backup), extension);
        var spec = form with
        {
            Text = "The backup is copied to a new file. No existing database is replaced.",
            Fields = [form.Fields[0] with { FileTypes = [] }, form.Fields[1]],
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return;
        }

        var path = Backups.PathOf(values, extension);
        if (await AdminWork.RunAsync(target.Shell, new($"Restoring {Path.GetFileName(backup)}"), $"{Path.GetFileName(backup)} was restored to {path}", (_, token) => CopyAsync(backup, path, token)))
        {
            await Backups.OpenAsync(target.Shell, values, path);
        }
    }

    /// <summary>Copies a file completely or not at all.</summary>
    /// <param name="source">Existing file.</param>
    /// <param name="path">New file.</param>
    /// <param name="cancellationToken">Stops the copy.</param>
    /// <returns>Completion of the copy.</returns>
    private static async Task CopyAsync(string source, string path, CancellationToken cancellationToken)
    {
        var partial = BackupFiles.PartialOf(path);
        try
        {
            await using (var input = File.OpenRead(source))
            {
                await using var output = AtomicFile.CreateLike(partial, source);
                await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            }

            File.Move(partial, path);
        }
        finally
        {
            File.Delete(partial);
        }
    }
}
