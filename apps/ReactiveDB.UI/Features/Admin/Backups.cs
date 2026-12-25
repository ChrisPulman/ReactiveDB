// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Writes, checks and restores backups of database files.</summary>
internal static class Backups
{
    /// <summary>Identity of the list of backups.</summary>
    internal const string BackupsReport = "backups";

    /// <summary>Field of a path.</summary>
    internal const string FileField = "file";

    /// <summary>Field that opens a new file afterwards.</summary>
    private const string OpenField = "open";

    /// <summary>Field of the compression.</summary>
    private const string PackField = "pack";

    /// <summary>Field that checks a backup afterwards.</summary>
    private const string CheckField = "check";

    /// <summary>Field of a backup to restore.</summary>
    private const string SourceField = "source";

    /// <summary>Creates the list of backups of a ReactiveDB file.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>The list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static AdminReport Report(AppShell shell, NativeSession session) =>
        Report(shell, session, static target => RestoreAsync(target.Shell, target.Row.Text(AdminNames.Path)), CheckAsync);

    /// <summary>Creates the list of backups of a database file.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="restore">Restores the backup in a row.</param>
    /// <param name="check">Checks the backup in a row.</param>
    /// <returns>The list.</returns>
    internal static AdminReport Report(AppShell shell, IDataSession session, Func<AdminTarget, Task> restore, Func<AdminTarget, Task> check) => new(
        BackupsReport,
        "Backups",
        "Backups of this database in its folder and in the folder of the last backup.",
        (_, _) => Task.FromResult(BackupFiles.Find(session.Location, Path.GetDirectoryName(session.Location), shell.Settings.State.Value.BackupFolder)))
        {
            Empty = "No backups were found. A backup is a complete copy that stays usable when this file is lost.",
            Actions =
            [
                new("Back up…", "Write a new backup", BackUpAsync) { NeedsRow = false },
                new("Restore…", "Write this backup to a new database file and open it", restore) { IsDefault = true },
                new("Check", "Read every part of this backup", check),
                new("Delete…", "Delete this backup file", DeleteAsync),
            ],
        };

    /// <summary>Selects the folder of a new backup.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="database">Database file, or null for one in memory.</param>
    /// <returns>The folder of the last backup, or that of the database.</returns>
    internal static string FolderFor(AppShell shell, string? database) => shell.Settings.State.Value.BackupFolder is { } last && Directory.Exists(last) ? last : Folder(database);

    /// <summary>Remembers where a backup was written.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="path">Backup.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Remember(AppShell shell, string path) => shell.Settings.Update(settings => settings with { BackupFolder = Folder(path) });

    /// <summary>Writes the message about a finished backup.</summary>
    /// <param name="path">Backup.</param>
    /// <param name="isChecked">Whether it was read again.</param>
    /// <returns>The message.</returns>
    internal static string Outcome(string path, bool isChecked) => $"Backed up to {path}{(isChecked ? ". The copy has no errors." : string.Empty)}";

    /// <summary>Asks for a destination and writes a consistent copy.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Database in a file or in memory.</param>
    /// <returns>Whether a backup was written.</returns>
    internal static async Task<bool> WriteAsync(AppShell shell, NativeSession session)
    {
        var folder = FolderFor(shell, session.Store.Path);
        var name = BackupFiles.Suggest(session.Store.Path ?? session.Name, TimeProvider.System.GetLocalNow());
        var packs = new List<FormChoice>
        {
            new("None", string.Empty, "A database file that can be opened directly."),
            new("gzip", NativeMaintenance.GzipExtension, "Smaller, and every system can unpack it."),
        };
        if (NativeMaintenance.HasZstandard)
        {
            packs.Add(new("Zstandard", NativeMaintenance.ZstandardExtension, "Smaller than gzip, and faster to write and to read."));
        }

        var check = CheckOption(await MemoryQuestion.MeasureAsync(session.Store.Path));
        var spec = new FormSpec(
            $"Back up {session.Name}",
            "Back up",
            [
                FormField.Choice(PackField, "Compression", [.. packs]),
                FormField.SaveFile(FileField, "File") with
                {
                    IsRequired = true,
                    Suggest = values => Path.Combine(folder, $"{name}{SourceFactory.DatabaseExtension}{values.Text(PackField)}"),
                    Validate = static values => ProblemOf(Complete(PathOf(values), values.Text(PackField))),
                },
                check,
            ]) { Text = "The copy contains everything that is committed now. The database can be used while it is written.", Reserves = session };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return false;
        }

        var path = Complete(PathOf(values), values.Text(PackField));
        var isChecked = values.Flag(CheckField);
        var written = await AdminWork.RunAsync(shell, new($"Backing up {session.Name}", session), Outcome(path, isChecked), async (progress, token) =>
        {
            await NativeMaintenance.BackUpAsync(session.Store, path, progress, token).ConfigureAwait(false);
            if (isChecked)
            {
                _ = await VerifyAsync(path, progress, token).ConfigureAwait(false);
            }
        });
        if (written)
        {
            Remember(shell, path);
        }

        return written;
    }

    /// <summary>Describes the check of a finished backup, which is only suggested while the memory suffices.</summary>
    /// <param name="estimate">Memory for reading the file, or null when it is unknown.</param>
    /// <returns>The field.</returns>
    internal static FormField CheckOption(OpenEstimate? estimate) => FormField.Check(CheckField, "Check the backup afterwards", estimate is not { IsRisky: true }) with
    {
        Help = $"Reads the finished file again, so that you know that it can be restored.{(estimate is { IsRisky: true } ? $" {MemoryQuestion.Describe(estimate)}" : string.Empty)}",
    };

    /// <summary>Asks for a backup and a new file, restores the backup and opens it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="backup">Selected backup, or an empty string to ask for it.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task RestoreAsync(AppShell shell, string backup)
    {
        string[] extensions = [SourceFactory.DatabaseExtension, NativeMaintenance.GzipExtension, .. NativeMaintenance.HasZstandard ? [NativeMaintenance.ZstandardExtension] : Array.Empty<string>()];
        var form = NewFile("Restore a backup", "Restore", string.Empty);
        var spec = form with
        {
            Text = "The backup is checked and written to a new file. No existing database is replaced.",
            Start = backup.Length == 0 ? SourceField : FileField,
            Fields =
            [
                FormField.OpenFile(SourceField, "Backup", ("ReactiveDB backups", extensions)) with
                {
                    Default = backup,
                    IsRequired = true,
                    Validate = static values => File.Exists(values.Text(SourceField)) ? null : "This file does not exist.",
                },
                form.Fields[0] with { Suggest = static values => SuggestRestored(values.Text(SourceField)) },
                form.Fields[1],
            ],
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return;
        }

        var (source, path) = (values.Text(SourceField), PathOf(values));
        if (await MemoryQuestion.AcceptsAsync(shell, source) && await AdminWork.RunAsync(
            shell,
            new($"Restoring {Path.GetFileName(source)}"),
            $"{Path.GetFileName(source)} was restored to {path}",
            (progress, token) => NativeMaintenance.RestoreAsync(source, path, progress, token)))
        {
            await OpenAsync(shell, values, path);
        }
    }

    /// <summary>Creates a form that asks for a new database file and whether to open it.</summary>
    /// <param name="title">Title.</param>
    /// <param name="action">Button text.</param>
    /// <param name="path">Suggested path, or an empty string. A number is added when it is in use.</param>
    /// <param name="extension">Extension for a name that has none.</param>
    /// <returns>The form.</returns>
    internal static FormSpec NewFile(string title, string action, string path, string extension = SourceFactory.DatabaseExtension) => new(
        title,
        action,
        [
            FormField.SaveFile(FileField, "New database file", ("ReactiveDB database", [SourceFactory.DatabaseExtension])) with
            {
                Default = path.Length == 0 ? path : BackupFiles.FreeName(path),
                IsRequired = true,
                Validate = values => ProblemOf(PathOf(values, extension)),
            },
            FormField.Check(OpenField, "Open it afterwards", true),
        ]);

    /// <summary>Gets the path of the new file from a form.</summary>
    /// <param name="values">Values of a form with <see cref="FileField"/>.</param>
    /// <param name="extension">Extension for a name that has none.</param>
    /// <returns>The complete path, or an empty string.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string PathOf(FormValues values, string extension = SourceFactory.DatabaseExtension) => BackupFiles.FullPath(values.Text(FileField), extension);

    /// <summary>Opens a new file when the user asked for it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="values">Values of <see cref="NewFile"/>.</param>
    /// <param name="path">Written file.</param>
    /// <returns>Completion of opening.</returns>
    internal static Task OpenAsync(AppShell shell, FormValues values, string path) => values.Flag(OpenField) ? shell.Sources.OpenPathAsync(path) : Task.CompletedTask;

    /// <summary>Checks a database file or a compressed backup.</summary>
    /// <param name="path">File that is not open.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>What was read.</returns>
    internal static async Task<VerifyReport> VerifyAsync(string path, IProgress<string> progress, CancellationToken cancellationToken)
    {
        if (!BackupFiles.IsCompressed(path))
        {
            return await NativeMaintenance.VerifyAsync(path, progress, cancellationToken).ConfigureAwait(false);
        }

        using var copy = new TemporaryCopy();
        await NativeMaintenance.RestoreAsync(path, copy.Path, progress, cancellationToken).ConfigureAwait(false);
        var report = await NativeMaintenance.VerifyAsync(copy.Path, progress, cancellationToken).ConfigureAwait(false);
        return report with { Path = path, FileBytes = new FileInfo(path).Length };
    }

    /// <summary>Checks a file and shows what was found.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="request">Description and reserved source.</param>
    /// <param name="check">Check on a worker.</param>
    /// <returns>Completion of the report.</returns>
    internal static async Task CheckAsync(AppShell shell, WorkRequest request, Func<IProgress<string>, CancellationToken, Task<VerifyReport>> check)
    {
        var (succeeded, report) = await shell.Work.RunAsync(request, (progress, token) => check(new TextProgress(progress), token));
        if (!succeeded)
        {
            return;
        }

        shell.Work.Report(report!.Summary);
        await shell.Dialogs.MessageAsync("No errors found", CheckText.Write(report));
    }

    /// <summary>Adds the extension of the compression.</summary>
    /// <param name="path">Path from the user, or an empty string.</param>
    /// <param name="pack">Extension of the compression, or an empty string.</param>
    /// <returns>The complete path.</returns>
    private static string Complete(string path, string pack)
    {
        if (path.Length == 0 || (pack.Length != 0 && path.EndsWith(pack, StringComparison.OrdinalIgnoreCase)))
        {
            return path;
        }

        return BackupFiles.IsCompressed(path) ? $"{Path.Combine(Folder(path), Path.GetFileNameWithoutExtension(path))}{pack}" : $"{path}{pack}";
    }

    /// <summary>Explains why a new file cannot be written.</summary>
    /// <param name="path">Path.</param>
    /// <returns>The problem, or null.</returns>
    private static string? ProblemOf(string path)
    {
        if (BackupFiles.IsUsed(path))
        {
            return "This file already exists. Choose another name, because an existing file is never replaced.";
        }

        return path.Length != 0 && !Directory.Exists(Folder(path)) ? "This folder does not exist." : null;
    }

    /// <summary>Gets the folder of a file.</summary>
    /// <param name="path">File, or null.</param>
    /// <returns>The folder, or <see cref="BackupFiles.DefaultFolder"/>.</returns>
    private static string Folder(string? path) => path is null
        ? BackupFiles.DefaultFolder
        : Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;

    /// <summary>Suggests a name for a restored backup.</summary>
    /// <param name="source">Backup.</param>
    /// <returns>A path beside the backup, or an empty string.</returns>
    private static string SuggestRestored(string source) => source.Length == 0 ? source : BackupFiles.SuggestRestored(source);

    /// <summary>Writes a backup and refreshes the list.</summary>
    /// <param name="target">List.</param>
    /// <returns>Completion of the backup.</returns>
    private static async Task BackUpAsync(AdminTarget target)
    {
        await target.Shell.Commands.RunAsync(CommandNames.BackUp, new(target.Shell, target.Context.Session));
        target.Refresh();
    }

    /// <summary>Checks a backup.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the report.</returns>
    private static async Task CheckAsync(AdminTarget target)
    {
        var path = target.Row.Text(AdminNames.Path);
        if (await MemoryQuestion.AcceptsAsync(target.Shell, path))
        {
            await CheckAsync(target.Shell, new($"Checking {Path.GetFileName(path)}"), (progress, token) => VerifyAsync(path, progress, token));
        }
    }

    /// <summary>Deletes a backup after asking.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="InvalidOperationException">The backup is open.</exception>
    private static async Task DeleteAsync(AdminTarget target)
    {
        var path = target.Row.Text(AdminNames.Path);
        var name = Path.GetFileName(path);
        if (target.Shell.Sources.Find(path) is not null)
        {
            throw new InvalidOperationException($"{name} is open. Close it before you delete it.");
        }

        var text = $"{path}{Environment.NewLine}{Environment.NewLine}The file is deleted from the disk and cannot be brought back.";
        if (!await target.Shell.Dialogs.ConfirmAsync($"Delete backup {name}?", text, "Delete backup", true))
        {
            return;
        }

        await Task.Run(() =>
        {
            DatabaseFiles.CheckReplaceable(path);
            File.Delete(path);
            DatabaseFiles.DeleteStaleLock(path);
        });
        target.Shell.Work.Report($"{name} was deleted.");
        target.Refresh();
    }
}
