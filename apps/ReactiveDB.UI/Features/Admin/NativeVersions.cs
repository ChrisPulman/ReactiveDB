// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Looks at, compares and restores earlier states of a ReactiveDB database.</summary>
internal static class NativeVersions
{
    /// <summary>List of the versions in the change log.</summary>
    internal const string VersionsReport = "log-versions";

    /// <summary>List of the differences between a version and now.</summary>
    internal const string CompareReport = "compare";

    /// <summary>Title of the comparison.</summary>
    private const string Compare = "Compare with now";

    /// <summary>Field of a snapshot name.</summary>
    private const string NameField = "name";

    /// <summary>Creates the lists.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Lists.</returns>
    internal static AdminReport[] Reports(NativeSession session)
    {
        var compare = new AdminReport(
            CompareReport,
            Compare,
            "Tables and rows that differ between an earlier state and the present one.",
            (choice, token) => CompareAsync(session, (VersionChoice)choice!, token))
        {
            Keys = 1 + 1,
            IsSlow = true,
            Version = () => session.Snapshot.Version,
            ChoiceName = "Earlier state",
            Choices = token => ChoicesAsync(session, token),
            NoChoice = "There is no earlier state to compare with. Take a snapshot before a large change.",
            Empty = "There is no difference.",
            Actions = [TableActions.Open],
        };
        return session.File is null ? [Snapshots(session), compare] : [Versions(session), Snapshots(session), compare];
    }

    /// <summary>Creates the list of snapshots.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The list.</returns>
    private static AdminReport Snapshots(NativeSession session) => new(
        NativeHealth.SnapshotReport,
        "Snapshots",
        "States that you kept in memory, for example before a large change. They are lost when the database is closed.",
        (_, _) => Task.FromResult(NativeReports.Snapshots(session)))
        {
            Empty = "No snapshots. Take one before a large change to compare with it or to go back.",
            Actions =
            [
                new("Take snapshot…", "Keep the present state in memory under a name", TakeAsync) { NeedsRow = false },
                new("Look at it", "Open this state read-only beside the present database", static target => LookAsync(target, Pin(target))) { IsDefault = true },
                new(Compare, "Show what changed since this snapshot", static target => ShowComparison(target, Pin(target))),
                new("Save as…", "Write this state to a new database file", static target => SaveAsync(target, Pin(target))),
                new("Release", "Remove the snapshot from memory. The database stays as it is", ReleaseAsync),
            ],
        };

    /// <summary>Creates the list of versions in the change log.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The list.</returns>
    private static AdminReport Versions(NativeSession session) => new(
        VersionsReport,
        "Versions",
        "Each commit since the last merge of the change log can be looked at and restored. Merging the change log removes them.",
        (_, token) => NativeReports.VersionsAsync(session, token))
        {
            Empty = "No versions yet. The first change writes the file.",
            Actions =
            [
                new("Look at this version", "Open this version read-only beside the present database", static target => LookAsync(target, Log(target))) { IsDefault = true },
                new(Compare, "Show what changed since this version", static target => ShowComparison(target, Log(target))),
                new("Restore to this version…", "Write this version to a new database file and open it", static target => SaveAsync(target, Log(target))),
            ],
        };

    /// <summary>Gets the version in a row of the change log.</summary>
    /// <param name="target">Row.</param>
    /// <returns>The version.</returns>
    private static VersionChoice Log(AdminTarget target) => new(target.Row.Whole(AdminNames.Version) ?? 0, null);

    /// <summary>Gets the snapshot in a row.</summary>
    /// <param name="target">Row.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="InvalidOperationException">The snapshot was released.</exception>
    private static VersionChoice Pin(AdminTarget target)
    {
        var name = target.Row.Text(AdminNames.Name);
        return FindPin((NativeSession)target.Context.Session, name) is { } pin
            ? new(pin.Snapshot.Version, pin)
            : throw new InvalidOperationException($"The snapshot '{name}' was released.");
    }

    /// <summary>Finds a snapshot by its name.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Name.</param>
    /// <returns>The snapshot, or null.</returns>
    private static SnapshotPin? FindPin(NativeSession session, string name)
    {
        foreach (var pin in session.Pins.Items)
        {
            if (pin.Name == name)
            {
                return pin;
            }
        }

        return null;
    }

    /// <summary>Lists every earlier state.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Snapshots followed by the versions of the change log.</returns>
    private static async Task<IReadOnlyList<FormChoice>> ChoicesAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        foreach (var pin in session.Pins.Items)
        {
            choices.Add(new($"Snapshot {pin.Name}", new VersionChoice(pin.Snapshot.Version, pin)));
        }

        var versions = await NativeReports.VersionsAsync(session, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < versions.Rows.Length; index++)
        {
            var row = versions.Row(index);
            if (row.Whole(AdminNames.Version) is { } version && version != session.Snapshot.Version)
            {
                choices.Add(new($"Version {version:N0}, {AdminText.Format(row[AdminNames.Saved], AdminFormat.Time)}", new VersionChoice(version, null)));
            }
        }

        return choices;
    }

    /// <summary>Compares an earlier state with the present one.</summary>
    /// <param name="session">Source.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <param name="cancellationToken">Stops the comparison.</param>
    /// <returns>Tables that differ.</returns>
    /// <exception cref="InputException">The free memory is too small for a second copy.</exception>
    private static async Task<AdminTable> CompareAsync(NativeSession session, VersionChoice earlier, CancellationToken cancellationToken)
    {
        var now = session.Snapshot;
        if (earlier.Snapshot is { } pin)
        {
            return await NativeReports.CompareAsync(pin.Snapshot, now, cancellationToken).ConfigureAwait(false);
        }

        if (await MemoryQuestion.MeasureAsync(session.Store.Path).ConfigureAwait(false) is { IsRisky: true } estimate)
        {
            // This list is read without an action, so it cannot ask as the actions do.
            throw new InputException(
                $"The earlier state is read into memory beside the present one. {MemoryQuestion.Describe(estimate)} "
                + "Close other programs, and refresh this list. To continue anyway, look at the version, and compare its tables.");
        }

        using var copy = new TemporaryCopy();
        await NativeMaintenance.RestoreVersionAsync(session.Store, earlier.Version, copy.Path, null, cancellationToken).ConfigureAwait(false);
        await using var store = await NativeStore.OpenAsync(copy.Path, new() { IsReadOnly = true }, cancellationToken).ConfigureAwait(false);
        return await NativeReports.CompareAsync(store.Current, now, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Shows the comparison with an earlier state.</summary>
    /// <param name="target">Row.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <returns>A finished task.</returns>
    private static Task ShowComparison(AdminTarget target, VersionChoice earlier)
    {
        AdminWork.Show(target, AdminSections.Versions, CompareReport, earlier);
        return Task.CompletedTask;
    }

    /// <summary>Writes an earlier state to a new file.</summary>
    /// <param name="session">Source.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <param name="path">New file.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the file.</returns>
    private static async Task WriteAsync(NativeSession session, VersionChoice earlier, string path, IProgress<string> progress, CancellationToken cancellationToken)
    {
        if (earlier.Snapshot is { } pin)
        {
            progress.Report("Writing the snapshot");
            await DatabaseBackup.WriteAsync(pin.Snapshot, path, session.Store.Schema, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await NativeMaintenance.RestoreVersionAsync(session.Store, earlier.Version, path, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens an earlier state as another source that cannot be changed.</summary>
    /// <param name="target">Row.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <returns>Completion of opening.</returns>
    private static async Task LookAsync(AdminTarget target, VersionChoice earlier)
    {
        var session = (NativeSession)target.Context.Session;
        var name = $"{session.Name} at {(earlier.Snapshot is { } pin ? pin.Name : string.Create(CultureInfo.CurrentCulture, $"version {earlier.Version:N0}"))}";
        foreach (var open in target.Shell.Sources.Items)
        {
            if (open is not NativeSession { Store.Owned: EarlierCopy copy } || !copy.IsOf(session.Store, earlier))
            {
                continue;
            }

            _ = target.Shell.OpenSource(open);
            return;
        }

        if (earlier.Snapshot is null && !await MemoryQuestion.AcceptsAsync(target.Shell, session.Store.Path))
        {
            return;
        }

        var request = new WorkRequest($"Opening {name}", session);
        var (succeeded, opened) = await target.Shell.Work.RunAsync(request, (progress, token) => OpenCopyAsync(session, earlier, name, new(progress), token));
        if (!succeeded)
        {
            return;
        }

        await target.Shell.Sources.AddAsync(opened!, null);
        target.Shell.Work.Report($"{name} is open for reading. The present database is unchanged.");
    }

    /// <summary>Writes an earlier state to a temporary file and opens it. Closing the source removes the file.</summary>
    /// <param name="session">Source.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <param name="name">Display name.</param>
    /// <param name="progress">Receives the present step.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The read-only source.</returns>
    private static async Task<NativeSession> OpenCopyAsync(NativeSession session, VersionChoice earlier, string name, TextProgress progress, CancellationToken cancellationToken)
    {
        var copy = new EarlierCopy(session.Store, earlier);
        try
        {
            await WriteAsync(session, earlier, copy.Path, progress, cancellationToken).ConfigureAwait(false);
            progress.Report("Opening the copy");
            var store = await NativeStore.OpenAsync(copy.Path, new() { IsReadOnly = true, Owned = copy }, cancellationToken).ConfigureAwait(false);
            return new(store, name, copy.Path);
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    /// <summary>Asks for a new file, writes an earlier state to it and opens it.</summary>
    /// <param name="target">Row.</param>
    /// <param name="earlier">Earlier state.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task SaveAsync(AdminTarget target, VersionChoice earlier)
    {
        var session = (NativeSession)target.Context.Session;
        var folder = session.File is null ? BackupFiles.DefaultFolder : Path.GetDirectoryName(session.Location) ?? string.Empty;
        var name = string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(session.Name)}-version-{earlier.Version}{SourceFactory.DatabaseExtension}");
        var (title, action) = earlier.Snapshot is { } pin ? ($"Save snapshot {pin.Name}", "Save") : ($"Restore {session.Name} to version {earlier.Version:N0}", "Restore");
        var spec = Backups.NewFile(title, action, Path.Combine(folder, name)) with
        {
            Reserves = session,
            Text = $"The earlier state is written to a new file. {session.Name} stays as it is, so that you can compare both and decide which one to keep.",
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values || (earlier.Snapshot is null && !await MemoryQuestion.AcceptsAsync(target.Shell, session.Store.Path)))
        {
            return;
        }

        var path = Backups.PathOf(values);
        var request = new WorkRequest($"Writing {Path.GetFileName(path)}", session);
        if (await AdminWork.RunAsync(target.Shell, request, $"The earlier state was written to {path}", (progress, token) => WriteAsync(session, earlier, path, progress, token)))
        {
            await Backups.OpenAsync(target.Shell, values, path);
        }
    }

    /// <summary>Asks for a name and keeps the present state.</summary>
    /// <param name="target">List.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task TakeAsync(AdminTarget target)
    {
        var session = (NativeSession)target.Context.Session;
        var suggested = $"Before {AdminText.Clock(TimeProvider.System)}";
        var spec = new FormSpec("Take a snapshot", "Take snapshot", [FormField.Text(NameField, "Name", suggested) with { IsRequired = true, Help = "For example what you are about to change." }])
        {
            Text = "The present state stays in memory until the database is closed or the snapshot is released.",
            Validate = values => FindPin(session, values.Text(NameField).Trim()) is null ? null : "Another snapshot has this name.",
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return;
        }

        var pin = session.Pins.Add(values.Text(NameField).Trim(), session.Snapshot);
        target.Shell.Work.Report($"Snapshot {pin.Name} was taken at version {pin.Snapshot.Version:N0}.");
        target.Refresh();
    }

    /// <summary>Releases a snapshot after asking.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ReleaseAsync(AdminTarget target)
    {
        var pin = Pin(target).Snapshot!;
        const string text = "The snapshot can no longer be compared or restored. The database itself does not change.";
        if (!await target.Shell.Dialogs.ConfirmAsync($"Release snapshot {pin.Name}?", text, "Release", true))
        {
            return;
        }

        pin.Dispose();
        target.Refresh();
    }
}
